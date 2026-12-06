namespace PowerDB.Core;

public static class PadVoorvoegsel
{
    public static string? Vervang(string pad, string van, string naar)
    {
        if (string.IsNullOrWhiteSpace(pad))
            return null;
        van = Schoon(van);
        naar = Schoon(naar);
        if (van.Length == 0 || naar.Length == 0)
            return null;
        if (!pad.StartsWith(van, StringComparison.OrdinalIgnoreCase))
            return null;
        if (pad.Length > van.Length && pad[van.Length] is not ('\\' or '/'))
            return null;

        var rest = pad[van.Length..].TrimStart('\\', '/');
        var sep = naar.Contains('\\') ? '\\' : '/';
        if (rest.Length > 0)
            rest = rest.Replace('\\', sep).Replace('/', sep);
        return rest.Length == 0 ? naar : naar + sep + rest;
    }

    static string Schoon(string tekst) => tekst.Trim().TrimEnd('\\', '/');
}
