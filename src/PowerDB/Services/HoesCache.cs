using PowerDB.Core;

namespace PowerDB.Services;

public static class HoesCache
{
    const int Max = 180;
    static readonly object Poort = new();
    static readonly Dictionary<string, byte[]?> Items = [];
    static readonly Queue<string> Volgorde = [];

    public static byte[]? Lees(string pad)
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
        lock (Poort)
        {
            Items[sleutel] = data;
            Volgorde.Enqueue(sleutel);
            while (Volgorde.Count > Max && Volgorde.TryDequeue(out var oud))
                Items.Remove(oud);
        }

        return data;
    }

    public static void Leeg()
    {
        lock (Poort)
        {
            Items.Clear();
            Volgorde.Clear();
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
