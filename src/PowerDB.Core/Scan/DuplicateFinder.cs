using System.Globalization;

namespace PowerDB.Core;

public static class DuplicateFinder
{
    static readonly HashSet<string> Generiek = new(StringComparer.Ordinal)
    {
        "track", "audio", "untitled", "onbekend", "unknown", "titel", "nummer",
        "song", "muziek", "music", "spoor", "title"
    };

    public static IReadOnlyList<DuplicateGroep<T>> Find<T>(
        IEnumerable<T> items,
        Func<T, string> artist,
        Func<T, string> title)
    {
        var groepen = new Dictionary<(string Artiest, string Titel), List<T>>();
        var weergave = new Dictionary<(string Artiest, string Titel), (string Artiest, string Titel)>();

        foreach (var item in items)
        {
            var titel = title(item);
            var artiest = artist(item);
            if (string.IsNullOrWhiteSpace(titel))
                continue;

            var sleutel = (Nl.Vouw(artiest), Nl.Vouw(titel));
            if (sleutel.Item2.Length < 2)
                continue;

            if (!groepen.TryGetValue(sleutel, out var lijst))
            {
                lijst = [];
                groepen[sleutel] = lijst;
                weergave[sleutel] = (artiest.Trim(), titel.Trim());
            }

            lijst.Add(item);
        }

        var onbekend = Nl.Vouw(Onbekend.Artiest);
        var resultaat = new List<DuplicateGroep<T>>();
        foreach (var (sleutel, lijst) in groepen)
        {
            if (lijst.Count < 2)
                continue;
            if (sleutel.Artiest == onbekend && Generiek.Contains(sleutel.Titel))
                continue;

            var (artiest, titel) = weergave[sleutel];
            resultaat.Add(new DuplicateGroep<T>(artiest, titel, lijst));
        }

        resultaat.Sort((x, y) =>
        {
            var vergelijk = y.Items.Count.CompareTo(x.Items.Count);
            if (vergelijk != 0)
                return vergelijk;
            vergelijk = string.Compare(x.Artiest, y.Artiest, Nl.Cultuur, CompareOptions.IgnoreCase);
            return vergelijk != 0
                ? vergelijk
                : string.Compare(x.Titel, y.Titel, Nl.Cultuur, CompareOptions.IgnoreCase);
        });
        return resultaat;
    }
}
