namespace PowerDB.Core;

public static class AudioFormats
{
    static readonly HashSet<string> Extensies = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".wave", ".flac", ".aiff", ".aif", ".aifc",
        ".m4a", ".mp4", ".aac", ".ogg", ".oga", ".opus",
        ".wma", ".ape", ".wv", ".m4b", ".dsf", ".dff", ".mpc", ".mp2", ".m4p", ".alac"
    };

    public static bool IsAudio(string pad)
    {
        var extensie = Path.GetExtension(pad);
        return extensie.Length > 0 && Extensies.Contains(extensie);
    }

    public static string FormaatVan(string pad)
    {
        var extensie = Path.GetExtension(pad);
        if (extensie.Length <= 1)
            return "";
        return extensie[1..].ToUpperInvariant();
    }
}
