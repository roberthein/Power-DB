namespace PowerDB.Core;

public static class AlbumNaam
{
    public static string Kies(string tag, string map)
    {
        if (tag.Length > 0 && tag != Onbekend.Album)
            return tag;
        var uitMap = UitMap(map);
        return uitMap.Length == 0 ? Onbekend.Album : uitMap;
    }

    public static string UitMap(string map)
    {
        if (string.IsNullOrWhiteSpace(map))
            return "";
        var schoon = map.Trim().Replace('\\', '/').TrimEnd('/');
        if (schoon.Length == 0)
            return "";
        var slash = schoon.LastIndexOf('/');
        var naam = slash < 0 ? schoon : schoon[(slash + 1)..];
        if (string.IsNullOrEmpty(naam) || naam.EndsWith(':'))
            return "";
        return naam;
    }
}
