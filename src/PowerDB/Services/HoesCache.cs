using PowerDB.Core;

namespace PowerDB.Services;

public static class HoesCache
{
    const int Max = 180;
    static readonly object Poort = new();
    static readonly Dictionary<string, byte[]?> Items = [];
    static readonly Queue<string> Volgorde = [];
    static LibraryDatabase? _db;

    public static void Koppel(LibraryDatabase db) => _db = db;

    public static byte[]? Lees(long coverId, string? pad)
    {
        if (coverId > 0 && _db is not null)
        {
            var sleutel = "c:" + coverId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            lock (Poort)
            {
                if (Items.TryGetValue(sleutel, out var hit))
                    return hit;
            }

            var uitDb = _db.LeesHoes(coverId);
            if (uitDb is { Length: > 32 })
            {
                Onthoud(sleutel, uitDb);
                return uitDb;
            }
        }

        if (string.IsNullOrWhiteSpace(pad))
            return null;
        return LeesBestand(pad);
    }

    public static void Leeg()
    {
        lock (Poort)
        {
            Items.Clear();
            Volgorde.Clear();
        }
    }

    static byte[]? LeesBestand(string pad)
    {
        if (!File.Exists(pad))
        {
            Vergeet(pad);
            return null;
        }

        var sleutel = pad + "|" + File.GetLastWriteTimeUtc(pad).Ticks;
        lock (Poort)
        {
            if (Items.TryGetValue(sleutel, out var hit))
                return hit;
        }

        var data = HoesLezer.Probeer(pad);
        Onthoud(sleutel, data);
        return data;
    }

    static void Onthoud(string sleutel, byte[]? data)
    {
        lock (Poort)
        {
            Items[sleutel] = data;
            Volgorde.Enqueue(sleutel);
            while (Volgorde.Count > Max && Volgorde.TryDequeue(out var oud))
                Items.Remove(oud);
        }
    }

    static void Vergeet(string pad)
    {
        lock (Poort)
        {
            var doden = Items.Keys.Where(k => k.StartsWith(pad + "|", StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var sleutel in doden)
                Items.Remove(sleutel);
        }
    }
}
