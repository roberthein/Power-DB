using Avalonia.Media.Imaging;
using PowerDB.Core;

namespace PowerDB.Services;

public static class HoesCache
{
    const int Max = 48;
    const int MiniMax = 160;
    static readonly object Poort = new();
    static readonly Dictionary<string, byte[]?> Items = [];
    static readonly Queue<string> Volgorde = [];
    static readonly Dictionary<string, Bitmap> Mini = [];
    static readonly Queue<string> MiniVolgorde = [];
    static LibraryDatabase? _db;

    public static void Koppel(LibraryDatabase db) => _db = db;

    public static Bitmap? Miniatuur(long coverId, string? pad, int breedte)
    {
        breedte = Math.Clamp(breedte, 40, 320);
        var sleutel = (coverId > 0
                ? "c:" + coverId.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : "p:" + (pad ?? ""))
            + ":" + breedte.ToString(System.Globalization.CultureInfo.InvariantCulture);
        lock (Poort)
        {
            if (Mini.TryGetValue(sleutel, out var klaar))
                return klaar;
        }

        var bytes = LeesZonderCache(coverId, pad);
        if (bytes is not { Length: > 32 })
            return null;

        Bitmap bitmap;
        try
        {
            using var stroom = new MemoryStream(bytes);
            bitmap = Bitmap.DecodeToWidth(stroom, breedte, BitmapInterpolationMode.MediumQuality);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine("Hoes: " + ex.Message);
            return null;
        }

        lock (Poort)
        {
            if (Mini.TryGetValue(sleutel, out var klaar))
            {
                bitmap.Dispose();
                return klaar;
            }

            Mini[sleutel] = bitmap;
            MiniVolgorde.Enqueue(sleutel);
            while (MiniVolgorde.Count > MiniMax && MiniVolgorde.TryDequeue(out var oud))
            {
                if (Mini.Remove(oud, out var weg) && !ReferenceEquals(weg, bitmap))
                    weg.Dispose();
            }
        }

        return bitmap;
    }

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
            foreach (var bitmap in Mini.Values)
                bitmap.Dispose();
            Mini.Clear();
            MiniVolgorde.Clear();
        }
    }

    static byte[]? LeesZonderCache(long coverId, string? pad)
    {
        if (coverId > 0 && _db is not null)
        {
            var uitDb = _db.LeesHoes(coverId);
            if (uitDb is { Length: > 32 })
                return uitDb;
        }

        if (string.IsNullOrWhiteSpace(pad) || !File.Exists(pad))
            return null;
        return HoesLezer.Probeer(pad);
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
