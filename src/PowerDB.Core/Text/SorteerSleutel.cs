using System.Globalization;

namespace PowerDB.Core;

public static class SorteerSleutel
{
    public static string Maak(string? artiest, string? album, int? schijf, int? nummer, string? titel) =>
        string.Join('\u001f',
            Norm(artiest),
            Norm(album),
            (schijf ?? 0).ToString("D5", CultureInfo.InvariantCulture),
            (nummer ?? 0).ToString("D5", CultureInfo.InvariantCulture),
            Norm(titel));

    static string Norm(string? tekst) => (tekst ?? "").Trim().ToLowerInvariant();
}
