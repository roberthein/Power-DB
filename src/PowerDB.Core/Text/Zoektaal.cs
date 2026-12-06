namespace PowerDB.Core;

public static class Zoektaal
{
    public static bool IsLeeg(string? zoek) => string.IsNullOrWhiteSpace(zoek);

    public static string? Match(string? zoek)
    {
        if (string.IsNullOrWhiteSpace(zoek))
            return null;

        var delen = new List<string>();
        foreach (var ruw in zoek.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var term = Filter(ruw);
            if (term.Length == 0)
                continue;
            delen.Add(term + "*");
        }

        return delen.Count == 0 ? "" : string.Join(' ', delen);
    }

    static string Filter(string ruw)
    {
        var tekens = new char[ruw.Length];
        var n = 0;
        foreach (var teken in ruw)
        {
            if (char.IsLetterOrDigit(teken))
                tekens[n++] = char.ToLowerInvariant(teken);
        }

        return n == 0 ? "" : new string(tekens, 0, n);
    }
}
