namespace PowerDB.Core;

public readonly record struct SchijfInfo(string Naam, string Wortel);

public sealed class SchijfKeuze
{
    public required string Naam { get; init; }
    public required string Pad { get; init; }

    public override string ToString()
    {
        if (string.IsNullOrWhiteSpace(Naam)
            || string.Equals(Naam, Pad, StringComparison.OrdinalIgnoreCase))
            return Pad;
        return Naam + "   " + Pad;
    }
}

public static class Schijven
{
    public static SchijfInfo Van(string pad)
    {
        var uit = UitPad(pad);
        if (uit is not null)
        {
            if (OperatingSystem.IsWindows() && uit.Value.Wortel.Length >= 2 && uit.Value.Wortel[1] == ':')
            {
                var label = WindowsLabel(uit.Value.Wortel);
                if (!string.IsNullOrWhiteSpace(label))
                    return uit.Value with { Naam = label };
            }

            return uit.Value;
        }

        try
        {
            var live = LangsteKoppeling(Paden.Sleutel(pad));
            if (live is not null)
                return live.Value;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
        }

        return new SchijfInfo(Paden.Label(pad), pad);
    }

    public static SchijfInfo? UitPad(string pad)
    {
        if (string.IsNullOrWhiteSpace(pad))
            return null;

        var ruw = pad.Trim().Trim('"');
        if (ruw.Length >= 2 && char.IsLetter(ruw[0]) && ruw[1] == ':')
        {
            var letter = char.ToUpperInvariant(ruw[0]);
            return new SchijfInfo($"{letter}:", $"{letter}:\\");
        }

        var norm = ruw.Replace('\\', '/');
        if (norm.StartsWith("//", StringComparison.Ordinal))
        {
            var delen = norm.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (delen.Length >= 2)
            {
                var wortel = $@"\\{delen[0]}\{delen[1]}";
                return new SchijfInfo(wortel, wortel);
            }
        }

        return VolumeUit(norm);
    }

    public static string Ontbreekt(string titel, string schijfNaam, string schijfWortel)
    {
        var naam = string.IsNullOrWhiteSpace(schijfNaam) ? schijfWortel.Trim() : schijfNaam.Trim();
        if (naam.Length == 0)
            naam = "onbekende schijf";
        var wortel = schijfWortel.Trim();
        var exact = wortel.Length == 0 || string.Equals(wortel, naam, StringComparison.OrdinalIgnoreCase)
            ? naam
            : $"{naam} ({wortel})";
        var lied = string.IsNullOrWhiteSpace(titel) ? "Dit nummer" : $"„{titel}”";
        return $"{lied} kan niet worden afgespeeld. De schijf {exact} is niet aangesloten. Sluit {naam} aan.";
    }

    public static IReadOnlyList<SchijfKeuze> Beschikbaar()
    {
        DriveInfo[] drives;
        try
        {
            drives = DriveInfo.GetDrives();
        }
        catch
        {
            return [];
        }

        var lijst = new List<SchijfKeuze>();
        foreach (var drive in drives)
        {
            if (drive.DriveType is DriveType.Ram or DriveType.Unknown)
                continue;

            string pad;
            try
            {
                pad = drive.Name;
            }
            catch
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(pad) || IsNep(pad))
                continue;
            if (Paden.MapAanwezig(pad, 1200) != true)
                continue;

            var info = Van(pad);
            var naam = string.IsNullOrWhiteSpace(info.Naam) ? pad : info.Naam;
            try
            {
                if (drive.IsReady && !string.IsNullOrWhiteSpace(drive.VolumeLabel))
                    naam = drive.VolumeLabel;
            }
            catch
            {
            }

            string sleutel;
            try
            {
                sleutel = Paden.Sleutel(pad);
            }
            catch
            {
                sleutel = pad;
            }

            if (lijst.Exists(k => string.Equals(k.Pad, sleutel, StringComparison.OrdinalIgnoreCase)))
                continue;
            lijst.Add(new SchijfKeuze { Naam = naam, Pad = sleutel });
        }

        lijst.Sort((a, b) => string.Compare(a.Naam, b.Naam, StringComparison.CurrentCultureIgnoreCase));
        return lijst;
    }

    static SchijfInfo? VolumeUit(string norm)
    {
        if (norm.StartsWith("/Volumes/", StringComparison.Ordinal))
            return NaamNa(norm, "/Volumes/", 0);
        if (norm.StartsWith("/run/media/", StringComparison.Ordinal))
            return NaamNa(norm, "/run/media/", 1);
        if (norm.StartsWith("/media/", StringComparison.Ordinal))
            return NaamNa(norm, "/media/", 1);
        if (norm.StartsWith("/mnt/", StringComparison.Ordinal))
            return NaamNa(norm, "/mnt/", 0);
        return null;
    }

    static SchijfInfo? NaamNa(string norm, string voorvoegsel, int naamIndex)
    {
        var rest = norm[voorvoegsel.Length..];
        var stukken = rest.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (stukken.Length <= naamIndex || stukken[naamIndex].Length == 0)
            return null;
        var naam = stukken[naamIndex];
        var wortel = voorvoegsel + string.Join('/', stukken.Take(naamIndex + 1));
        return new SchijfInfo(naam, wortel);
    }

    static string? WindowsLabel(string wortel)
    {
        try
        {
            var drive = new DriveInfo(wortel);
            if (drive.IsReady && !string.IsNullOrWhiteSpace(drive.VolumeLabel))
                return drive.VolumeLabel;
        }
        catch
        {
        }

        return null;
    }

    static SchijfInfo? LangsteKoppeling(string pad)
    {
        if (!File.Exists("/proc/mounts"))
            return null;

        var norm = pad.Replace('\\', '/');
        string? beste = null;
        string? apparaat = null;
        foreach (var regel in File.ReadLines("/proc/mounts"))
        {
            var delen = regel.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
            if (delen.Length < 2)
                continue;
            var mount = delen[1].Replace("\\040", " ", StringComparison.Ordinal);
            if (mount.Length > 1)
                mount = mount.TrimEnd('/');
            if (!(norm.Equals(mount, StringComparison.Ordinal) || norm.StartsWith(mount == "/" ? "/" : mount + "/", StringComparison.Ordinal)))
                continue;
            if (beste is not null && mount.Length <= beste.Length)
                continue;
            beste = mount;
            apparaat = delen[0];
        }

        if (beste is null)
            return null;

        var label = LabelVoorApparaat(apparaat);
        var naam = !string.IsNullOrWhiteSpace(label)
            ? label
            : beste == "/"
                ? "Systeemschijf"
                : Path.GetFileName(beste);
        if (string.IsNullOrWhiteSpace(naam))
            naam = beste;
        return new SchijfInfo(naam, beste);
    }

    static string? LabelVoorApparaat(string? apparaat)
    {
        if (string.IsNullOrWhiteSpace(apparaat) || !apparaat.StartsWith("/dev/", StringComparison.Ordinal))
            return null;
        if (!Directory.Exists("/dev/disk/by-label"))
            return null;

        string doel;
        try
        {
            doel = Path.GetFullPath(apparaat);
        }
        catch
        {
            return null;
        }

        foreach (var entry in Directory.EnumerateFiles("/dev/disk/by-label"))
        {
            try
            {
                if (Path.GetFullPath(entry) == doel)
                    return Path.GetFileName(entry);
            }
            catch
            {
            }
        }

        return null;
    }

    static bool IsNep(string pad)
    {
        var p = pad.Replace('\\', '/').TrimEnd('/');
        if (p is "/proc" or "/sys" or "/dev" or "/run" or "/snap" or "/boot" or "/tmp")
            return true;
        return p.StartsWith("/proc/", StringComparison.Ordinal)
            || p.StartsWith("/sys/", StringComparison.Ordinal)
            || p.StartsWith("/dev/", StringComparison.Ordinal)
            || p.StartsWith("/snap/", StringComparison.Ordinal)
            || (p.StartsWith("/run/", StringComparison.Ordinal) && !p.StartsWith("/run/media/", StringComparison.Ordinal));
    }
}
