using System.Collections.Concurrent;

namespace PowerDB.Core;

public sealed record ScanProgress(string Bron, int Gevonden, int Verwerkt, int TeLezen, string HuidigBestand);

public sealed class ScanResult
{
    public int Gevonden { get; init; }
    public int Gelezen { get; init; }
    public int Ongewijzigd { get; init; }
    public int Problemen { get; init; }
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
        var bron = _db.Bron(sourceId) ?? throw new InvalidOperationException("Deze map staat niet meer in de bibliotheek.");
        var bereikbaar = Paden.MapAanwezig(bron.Path, 20_000);
        if (bereikbaar != true)
        {
            if (bereikbaar == false)
                _db.ZetBeschikbaar(sourceId, false);
            return new ScanResult
            {
                NietBereikbaar = true,
                Melding = bereikbaar is null
                    ? $"{bron.Label} reageert niet. Er is niets gewijzigd."
                    : $"{bron.Label} is niet bereikbaar. Er is niets gewijzigd."
            };
        }

        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var children = new Dictionary<string, IReadOnlySet<string>>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var teLezen = new List<string>();
        var problemen = new List<ScanIssue>();
        var vingerafdrukken = _db.Vingerafdrukken(sourceId);

        try
        {
            Loop(bron.Path, sourceId, bron.Label, listed, children, seen, teLezen, vingerafdrukken, problemen, progress, ct);
        }
        catch (OperationCanceledException)
        {
            return new ScanResult { Afgebroken = true, Gevonden = seen.Count, Melding = "Inlezen gestopt." };
        }

        var concepten = new ConcurrentBag<TrackDraft>();
        var verwerkt = 0;
        try
        {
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
                    if (n % 20 == 0 || n == teLezen.Count)
                    {
                        progress?.Report(new ScanProgress(bron.Label, seen.Count, n, teLezen.Count, Path.GetFileName(pad)));
                    }
                });
        }
        catch (OperationCanceledException)
        {
            _db.UpsertVeel(sourceId, concepten.ToArray());
            return new ScanResult
            {
                Afgebroken = true,
                Gevonden = seen.Count,
                Gelezen = concepten.Count,
                Melding = "Inlezen gestopt. Al verwerkte bestanden zijn bewaard."
            };
        }

        _db.UpsertVeel(sourceId, concepten.ToArray());
        _db.VervangProblemen(sourceId, problemen);

        var wijzigingen = new List<(long Id, bool Missing)>();
        foreach (var plek in _db.Plekken(sourceId))
        {
            var oordeel = Ontbrekend.Beoordeel(bron.Path, plek.FilePath, seen, listed, children);
            var ontbreekt = oordeel switch
            {
                Ontbrekend.Oordeel.Aanwezig => false,
                Ontbrekend.Oordeel.Ontbreekt => true,
                _ => plek.Missing
            };
            if (ontbreekt != plek.Missing)
                wijzigingen.Add((plek.Id, ontbreekt));
        }

        _db.ZetOntbreekt(wijzigingen);
        _db.ZetLaatsteScan(sourceId, DateTime.UtcNow);
        return new ScanResult
        {
            Gevonden = seen.Count,
            Gelezen = teLezen.Count,
            Ongewijzigd = Math.Max(0, seen.Count - teLezen.Count),
            Problemen = problemen.Count
        };
    }

    static void Loop(
        string map,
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
        ct.ThrowIfCancellationRequested();
        var sleutel = Paden.Sleutel(map);
        if (!listed.Add(sleutel))
            return;

        string[] entries;
        try
        {
            entries = Directory.GetFileSystemEntries(map);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            listed.Remove(sleutel);
            problemen.Add(new ScanIssue(sourceId, map, "Map kon niet worden geopend: " + ex.Message, DateTime.UtcNow));
            return;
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

            if (kenmerken.HasFlag(FileAttributes.ReparsePoint))
                continue;

            if (kenmerken.HasFlag(FileAttributes.Directory))
            {
                var naam = Path.GetFileName(entry);
                if (SlaMapOver(naam))
                    continue;
                kinderen.Add(Paden.Sleutel(entry));
                continue;
            }

            if (!AudioFormats.IsAudio(entry))
                continue;

            var bestand = Paden.Sleutel(entry);
            seen.Add(bestand);
            if (seen.Count % 200 == 0)
                progress?.Report(new ScanProgress(label, seen.Count, 0, 0, Path.GetFileName(entry)));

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
        foreach (var kind in kinderen)
            Loop(kind, sourceId, label, listed, children, seen, teLezen, vingerafdrukken, problemen, progress, ct);
    }

    static bool SlaMapOver(string naam) =>
        naam.StartsWith('.')
        || naam.Equals("$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase)
        || naam.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase)
        || naam.Equals("@eaDir", StringComparison.OrdinalIgnoreCase)
        || naam.Equals("#recycle", StringComparison.OrdinalIgnoreCase)
        || naam.Equals("node_modules", StringComparison.OrdinalIgnoreCase);
}
