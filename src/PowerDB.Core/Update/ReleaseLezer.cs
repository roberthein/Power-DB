using System.IO.Compression;
using System.Text.Json;

namespace PowerDB.Core;

public sealed record ReleaseAanbod(string Versie, string ZipNaam, string DownloadUrl);

public static class ReleaseLezer
{
    public static ReleaseAanbod? Nieuwste(string json, Version huidig)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!root.TryGetProperty("tag_name", out var tagElement))
            return null;
        var versie = LeesVersie(tagElement.GetString());
        if (versie is null || Norm(versie) <= Norm(huidig))
            return null;
        if (!root.TryGetProperty("assets", out var assets))
            return null;

        foreach (var asset in assets.EnumerateArray())
        {
            var naam = asset.TryGetProperty("name", out var naamElement) ? naamElement.GetString() : null;
            var url = asset.TryGetProperty("browser_download_url", out var urlElement) ? urlElement.GetString() : null;
            if (!IsWindowsZip(naam) || !VeiligeUrl(url))
                continue;
            return new ReleaseAanbod(Tekst(versie), naam!, url!);
        }

        return null;
    }

    public static Version? LeesVersie(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return null;
        var tekst = tag.Trim();
        if (tekst.StartsWith('v') || tekst.StartsWith('V'))
            tekst = tekst[1..];
        return Version.TryParse(tekst, out var versie) ? versie : null;
    }

    public static string Tekst(Version versie)
    {
        var norm = Norm(versie);
        return $"{norm.Major}.{norm.Minor}.{norm.Build}";
    }

    static bool IsWindowsZip(string? naam) =>
        naam is not null
        && naam.StartsWith("PowerDB-", StringComparison.OrdinalIgnoreCase)
        && naam.EndsWith("-win-x64.zip", StringComparison.OrdinalIgnoreCase)
        && naam.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');

    static bool VeiligeUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;
        return uri.Scheme == "https"
            && uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            && uri.AbsolutePath.StartsWith("/roberthein/Power-DB/releases/download/", StringComparison.Ordinal);
    }

    public static Version Norm(Version versie) =>
        new(versie.Major, versie.Minor, Math.Max(versie.Build, 0), Math.Max(versie.Revision, 0));
}

public static class BijwerkGrenzen
{
    public static bool IsDatabase(string pad)
    {
        var naam = Path.GetFileName(pad.Replace('\\', '/'));
        return naam.EndsWith(".db", StringComparison.OrdinalIgnoreCase)
            || naam.EndsWith(".db-wal", StringComparison.OrdinalIgnoreCase)
            || naam.EndsWith(".db-shm", StringComparison.OrdinalIgnoreCase)
            || naam.EndsWith(".db-journal", StringComparison.OrdinalIgnoreCase);
    }

    public static bool Overlapt(string een, string twee)
    {
        var links = Schoon(een);
        var rechts = Schoon(twee);
        var scheiding = Path.DirectorySeparatorChar.ToString();
        return links.Equals(rechts, StringComparison.OrdinalIgnoreCase)
            || links.StartsWith(rechts + scheiding, StringComparison.OrdinalIgnoreCase)
            || rechts.StartsWith(links + scheiding, StringComparison.OrdinalIgnoreCase);
    }

    public static string? Weigering(string? programmaMap, string databaseMap)
    {
        if (string.IsNullOrWhiteSpace(programmaMap))
            return "De programmamap is niet gevonden.";
        if (Overlapt(programmaMap, databaseMap))
            return "Het programma staat in de map van de database. Verplaats Power DB, dan kan bijwerken de database niet raken.";
        return null;
    }

    public static List<string> KiesBestanden(IEnumerable<string> paden)
    {
        var gekozen = new List<string>();
        foreach (var ruw in paden)
        {
            var pad = ruw.Replace('\\', '/').TrimStart('/');
            if (pad.Length == 0 || IsDatabase(pad))
                continue;
            var delen = pad.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (delen.Any(deel => deel == "." || deel == ".."))
                continue;
            gekozen.Add(string.Join('/', delen));
        }

        return gekozen;
    }

    static string Schoon(string pad) =>
        Path.GetFullPath(pad).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}

public static class BijwerkUitpakker
{
    public static void PakUit(string zip, string doel)
    {
        var wortel = Path.GetFullPath(doel);
        Directory.CreateDirectory(wortel);
        var grens = wortel + Path.DirectorySeparatorChar;
        using var archief = ZipFile.OpenRead(zip);
        foreach (var entry in archief.Entries)
        {
            var relatief = entry.FullName.Replace('\\', '/');
            if (relatief.EndsWith('/'))
                continue;
            var veilig = BijwerkGrenzen.KiesBestanden([relatief]);
            if (veilig.Count != 1)
                continue;
            var uit = Path.GetFullPath(Path.Combine(wortel, veilig[0].Replace('/', Path.DirectorySeparatorChar)));
            if (!uit.StartsWith(grens, StringComparison.OrdinalIgnoreCase))
                continue;
            Directory.CreateDirectory(Path.GetDirectoryName(uit)!);
            entry.ExtractToFile(uit, overwrite: true);
        }
    }
}
