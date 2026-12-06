namespace PowerDB.Core;

public static class Ontbrekend
{
    public enum Oordeel
    {
        Aanwezig,
        Ontbreekt,
        Onbekend
    }

    public static Oordeel Beoordeel(
        string root,
        string filePath,
        IReadOnlySet<string> seenFiles,
        IReadOnlySet<string> listedDirs,
        IReadOnlyDictionary<string, IReadOnlySet<string>> childDirs)
    {
        var bestand = Paden.Sleutel(filePath);
        if (seenFiles.Contains(bestand))
            return Oordeel.Aanwezig;

        var wortel = Paden.Sleutel(root);
        if (!listedDirs.Contains(wortel))
            return Oordeel.Onbekend;

        var map = Paden.Sleutel(Path.GetDirectoryName(bestand) ?? bestand);
        if (listedDirs.Contains(map))
            return Oordeel.Ontbreekt;

        var relatief = Path.GetRelativePath(wortel, bestand);
        var delen = relatief.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var huidig = wortel;
        for (var i = 0; i < delen.Length - 1; i++)
        {
            if (!listedDirs.Contains(huidig))
                return Oordeel.Onbekend;
            var volgende = Paden.Sleutel(Path.Combine(huidig, delen[i]));
            if (!childDirs.TryGetValue(huidig, out var kinderen) || !kinderen.Contains(volgende))
                return Oordeel.Ontbreekt;
            huidig = volgende;
        }

        return listedDirs.Contains(huidig) ? Oordeel.Ontbreekt : Oordeel.Onbekend;
    }
}
