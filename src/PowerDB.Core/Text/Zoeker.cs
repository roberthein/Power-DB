namespace PowerDB.Core;

public static class Zoeker
{
    public static bool Past(string? zoek, params string?[] velden)
    {
        if (string.IsNullOrWhiteSpace(zoek))
            return true;

        var hooiberg = Nl.Vouw(string.Join('\n', velden.Select(veld => veld ?? "")));
        foreach (var term in zoek.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!hooiberg.Contains(Nl.Vouw(term), StringComparison.Ordinal))
                return false;
        }

        return true;
    }
}
