using System.Collections.Concurrent;

namespace PowerDB.Core;

public static class Paden
{
    public static string Sleutel(string pad)
    {
        var volledig = Path.GetFullPath(pad.Trim());
        return volledig.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    public static string Label(string pad)
    {
        var sleutel = Sleutel(pad);
        var naam = Path.GetFileName(sleutel);
        return string.IsNullOrEmpty(naam) ? sleutel : naam;
    }

    public static bool Overlapt(string eerste, string tweede)
    {
        var a = Sleutel(eerste) + Path.DirectorySeparatorChar;
        var b = Sleutel(tweede) + Path.DirectorySeparatorChar;
        return a.StartsWith(b, StringComparison.OrdinalIgnoreCase)
            || b.StartsWith(a, StringComparison.OrdinalIgnoreCase);
    }

    public static string Stempel(DateTime utc) =>
        utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

    public static bool CaseOngevoelig() =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

    public static string DatabaseSleutel(string pad) =>
        string.IsNullOrEmpty(pad) || !CaseOngevoelig() ? pad : pad.ToLowerInvariant();

    public static bool? MapAanwezig(string pad, int tijdMs) =>
        Aanwezig(pad, tijdMs, Directory.Exists);

    public static bool? BestandAanwezig(string pad, int tijdMs) =>
        Aanwezig(pad, tijdMs, File.Exists);

    static readonly ConcurrentDictionary<string, byte> Bezig = new();

    static bool? Aanwezig(string pad, int tijdMs, Func<string, bool> proef)
    {
        var sleutel = proef.Method.Name + "|" + pad;
        if (!Bezig.TryAdd(sleutel, 0))
            return null;

        bool? uitslag = null;
        var klaar = new ManualResetEventSlim(false);
        var draad = new Thread(() =>
        {
            try
            {
                uitslag = proef(pad);
            }
            catch
            {
                uitslag = false;
            }
            finally
            {
                Bezig.TryRemove(sleutel, out _);
                klaar.Set();
            }
        })
        {
            IsBackground = true,
            Name = "PowerDB-pad"
        };
        draad.Start();
        return klaar.Wait(tijdMs) ? uitslag : null;
    }
}
