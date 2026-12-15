using System.Collections.Concurrent;

namespace PowerDB.Core;

public enum ScanFase
{
    Zoeken,
    Lezen,
    Opslaan
}

public sealed record ScanProgress(string Bron, ScanFase Fase, int Gevonden, int Klaar, int Totaal, string Huidig);

public sealed class ScanResult
{
    public int Gevonden { get; init; }
    public int Gelezen { get; init; }
    public int Ongewijzigd { get; init; }
    public int Problemen { get; init; }
    public int Verwijderd { get; init; }
    public bool Afgebroken { get; init; }
    public bool NietBereikbaar { get; init; }
    public string? Melding { get; init; }
}

public sealed class LibraryScanner
{
    readonly LibraryDatabase _db;

    public LibraryScanner(LibraryDatabase db) => _db = db;

    public Task<ScanResult> ScanAsync(long sourceId, IProgress<ScanProgress>? progress, CancellationToken ct) =>
        Task.Run(() => Scan(sourceId, progress, ct), ct);

    ScanResult Scan(long sourceId, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var bron = _db.Bron(sourceId) ?? throw new InvalidOperationException("Deze map staat niet meer in de database.");
        var bereikbaar = Paden.MapAanwezig(bron.Path, 20_000);
        if (bereikbaar != true)
        {
            if (bereikbaar == false)
                _db.ZetBeschikbaar(sourceId, false);
            return new ScanResult
            {
                NietBereikbaar = true,
                Melding = bereikbaar is null
                    ? $"{SchijfTekst(bron)} reageert niet. Er is niets gewijzigd."
                    : $"{SchijfTekst(bron)} is niet aangesloten. Er is niets gewijzigd."
            };
        }

        var schijf = Schijven.Van(bron.Path);
        _db.ZetSchijf(sourceId, schijf.Naam, schijf.Wortel);

        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var children = new Dictionary<string, IReadOnlySet<string>>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var teLezen = new List<string>();
        var problemen = new List<ScanIssue>();
        var vingerafdrukken = _db.Vingerafdrukken(sourceId);
        progress?.Report(new ScanProgress(bron.Label, ScanFase.Zoeken, 0, 0, 0, bron.Path));

        try
        {
            Verzamel(bron.Path, sourceId, bron.Label, listed, children, seen, teLezen, vingerafdrukken, problemen, progress, ct);
        }
        catch (OperationCanceledException)
        {
            return new ScanResult { Afgebroken = true, Gevonden = seen.Count, Melding = "Inlezen gestopt." };
        }

        var concepten = new ConcurrentBag<TrackDraft>();
        var verwerkt = 0;
        try
        {
            if (teLezen.Count > 0)
                progress?.Report(new ScanProgress(bron.Label, ScanFase.Lezen, seen.Count, 0, teLezen.Count, teLezen[0]));
            Parallel.ForEach(
                teLezen,
                new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
                pad =>
                {
                    ct.ThrowIfCancellationRequested();
                    var gelezen = MetadataReader.Lees(pad);
                    concepten.Add(gelezen.Draft);
                    if (gelezen.Fout is not null)
                    {
                        lock (problemen)
                        {
                            problemen.Add(new ScanIssue(sourceId, pad, "Kon tags niet lezen: " + gelezen.Fout, DateTime.UtcNow));
                        }
                    }

                    var n = Interlocked.Increment(ref verwerkt);
                    if (n % 10 == 0 || n == teLezen.Count)
                        progress?.Report(new ScanProgress(bron.Label, ScanFase.Lezen, seen.Count, n, teLezen.Count, pad));
                });
        }
        catch (OperationCanceledException)
        {
            var deel = concepten.ToArray();
            if (deel.Length > 0)
            {
                progress?.Report(new ScanProgress(bron.Label, ScanFase.Opslaan, seen.Count, 0, deel.Length, deel[0].FileName));
                _db.UpsertVeel(sourceId, deel, CancellationToken.None, (klaar, naam) =>
                    progress?.Report(new ScanProgress(bron.Label, ScanFase.Opslaan, seen.Count, klaar, deel.Length, naam)));
                _db.RuimHoezen();
            }

            return new ScanResult
            {
                Afgebroken = true,
                Gevonden = seen.Count,
                Gelezen = deel.Length,
                Melding = "Inlezen gestopt. Al verwerkte bestanden zijn in de database bewaard."
            };
        }

        var opTeSlaan = concepten.ToArray();
        try
        {
            if (opTeSlaan.Length > 0)
            {
                progress?.Report(new ScanProgress(bron.Label, ScanFase.Opslaan, seen.Count, 0, opTeSlaan.Length, opTeSlaan[0].FileName));
                _db.UpsertVeel(sourceId, opTeSlaan, ct, (klaar, naam) =>
                    progress?.Report(new ScanProgress(bron.Label, ScanFase.Opslaan, seen.Count, klaar, opTeSlaan.Length, naam)));
                _db.RuimHoezen();
            }
        }
        catch (OperationCanceledException)
        {
            return new ScanResult
            {
                Afgebroken = true,
                Gevonden = seen.Count,
                Gelezen = opTeSlaan.Length,
                Melding = "Opslaan gestopt. Wat al in de database stond, blijft bewaard."
            };
        }

        _db.VervangProblemen(sourceId, problemen);

        var terug = new List<(long Id, bool Missing)>();
        var weg = new List<long>();
        foreach (var plek in _db.Plekken(sourceId))
        {
            var oordeel = Ontbrekend.Beoordeel(bron.Path, plek.FilePath, seen, listed, children);
            if (oordeel == Ontbrekend.Oordeel.Aanwezig)
            {
                if (plek.Missing)
                    terug.Add((plek.Id, false));
                continue;
            }

            if (oordeel == Ontbrekend.Oordeel.Ontbreekt)
                weg.Add(plek.Id);
        }

        _db.ZetOntbreekt(terug);
        var verwijderd = _db.VerwijderTracks(weg);
        _db.ZetLaatsteScan(sourceId, DateTime.UtcNow);
        return new ScanResult
        {
            Gevonden = seen.Count,
            Gelezen = teLezen.Count,
            Ongewijzigd = Math.Max(0, seen.Count - teLezen.Count),
            Problemen = problemen.Count,
            Verwijderd = verwijderd
        };
    }

    static void Verzamel(
        string start,
        long sourceId,
        string label,
        HashSet<string> listed,
        Dictionary<string, IReadOnlySet<string>> children,
        HashSet<string> seen,
        List<string> teLezen,
        IReadOnlyDictionary<string, Vingerafdruk> vingerafdrukken,
        List<ScanIssue> problemen,
        IProgress<ScanProgress>? progress,
        CancellationToken ct)
    {
        var wachtrij = new Queue<string>();
        wachtrij.Enqueue(start);
        while (wachtrij.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var map = wachtrij.Dequeue();
            string sleutel;
            try
            {
                sleutel = Paden.Sleutel(map);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or IOException)
            {
                problemen.Add(new ScanIssue(sourceId, map, "Map kon niet worden geopend: " + ex.Message, DateTime.UtcNow));
                continue;
            }

            if (!listed.Add(sleutel))
                continue;

            progress?.Report(new ScanProgress(label, ScanFase.Zoeken, seen.Count, 0, 0, sleutel));

            string[] entries;
            try
            {
                entries = Directory.GetFileSystemEntries(sleutel);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                listed.Remove(sleutel);
                problemen.Add(new ScanIssue(sourceId, sleutel, "Map kon niet worden geopend: " + ex.Message, DateTime.UtcNow));
                continue;
            }

            var kinderen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries)
            {
                ct.ThrowIfCancellationRequested();
                FileAttributes kenmerken;
                try
                {
                    kenmerken = File.GetAttributes(entry);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    problemen.Add(new ScanIssue(sourceId, entry, "Overgeslagen: " + ex.Message, DateTime.UtcNow));
                    continue;
                }

                if (kenmerken.HasFlag(FileAttributes.Directory))
                {
                    var doel = entry;
                    if (kenmerken.HasFlag(FileAttributes.ReparsePoint))
                    {
                        try
                        {
                            var link = Directory.ResolveLinkTarget(entry, returnFinalTarget: true);
                            if (link is null)
                                continue;
                            doel = link.FullName;
                        }
                        catch
                        {
                            continue;
                        }
                    }

                    string kindSleutel;
                    try
                    {
                        kindSleutel = Paden.Sleutel(doel);
                    }
                    catch
                    {
                        continue;
                    }

                    var naam = Path.GetFileName(kindSleutel);
                    if (SlaMapOver(naam) || listed.Contains(kindSleutel))
                        continue;
                    kinderen.Add(kindSleutel);
                    wachtrij.Enqueue(kindSleutel);
                    continue;
                }

                if (kenmerken.HasFlag(FileAttributes.ReparsePoint) || !AudioFormats.IsAudio(entry))
                    continue;

                string bestand;
                try
                {
                    bestand = Paden.Sleutel(entry);
                }
                catch
                {
                    continue;
                }

                if (!seen.Add(bestand))
                    continue;
                try
                {
                    var info = new FileInfo(entry);
                    var stempel = Paden.Stempel(info.LastWriteTimeUtc);
                    if (vingerafdrukken.TryGetValue(bestand, out var oud)
                        && oud.Size == info.Length
                        && oud.ModifiedUtc == stempel
                        && !oud.HadFout)
                        continue;
                    teLezen.Add(bestand);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    problemen.Add(new ScanIssue(sourceId, entry, "Overgeslagen: " + ex.Message, DateTime.UtcNow));
                }
            }

            children[sleutel] = kinderen;
        }
    }

    static string SchijfTekst(SourceFolder bron)
    {
        if (!string.IsNullOrWhiteSpace(bron.DiskName) && !string.IsNullOrWhiteSpace(bron.DiskRoot)
            && !string.Equals(bron.DiskName, bron.DiskRoot, StringComparison.OrdinalIgnoreCase))
            return $"{bron.DiskName} ({bron.DiskRoot})";
        if (!string.IsNullOrWhiteSpace(bron.DiskName))
            return bron.DiskName;
        return bron.Label;
    }

    static bool SlaMapOver(string naam) =>
        naam.Equals("$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase)
        || naam.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase)
        || naam.Equals("@eaDir", StringComparison.OrdinalIgnoreCase)
        || naam.Equals("#recycle", StringComparison.OrdinalIgnoreCase)
        || naam.Equals("node_modules", StringComparison.OrdinalIgnoreCase)
        || naam.Equals(".git", StringComparison.OrdinalIgnoreCase)
        || naam.Equals(".Trash", StringComparison.OrdinalIgnoreCase)
        || naam.Equals(".Trashes", StringComparison.OrdinalIgnoreCase);
}
