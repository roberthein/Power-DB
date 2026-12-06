using System.Globalization;
using System.Text;

namespace PowerDB.Core;

public static class Nl
{
    public static readonly CultureInfo Cultuur = CultureInfo.GetCultureInfo("nl-NL");
    public static readonly StringComparer Vergelijk = StringComparer.Create(Cultuur, ignoreCase: true);

    public static string Getal(int n) => n.ToString("N0", Cultuur);

    public static string Getal(long n) => n.ToString("N0", Cultuur);

    public static string Aantal(int n, string enkel, string meer) =>
        n == 1 ? "1 " + enkel : Getal(n) + " " + meer;

    public static string Duur(int ms)
    {
        if (ms < 0)
            ms = 0;
        var tijd = TimeSpan.FromMilliseconds(ms);
        if (tijd.TotalHours >= 1)
            return $"{(int)tijd.TotalHours}:{tijd.Minutes:00}:{tijd.Seconds:00}";
        return $"{tijd.Minutes}:{tijd.Seconds:00}";
    }

    public static string Datum(DateTime? utc)
    {
        if (utc is null)
            return "";
        return utc.Value.ToLocalTime().ToString("d MMM yyyy", Cultuur);
    }

    public static string Bytes(long n)
    {
        double waarde = n;
        string[] eenheden = ["B", "KB", "MB", "GB", "TB"];
        var i = 0;
        while (waarde >= 1024 && i < eenheden.Length - 1)
        {
            waarde /= 1024;
            i++;
        }

        return i == 0
            ? n.ToString("N0", Cultuur) + " B"
            : waarde.ToString("0.0", Cultuur) + " " + eenheden[i];
    }

    public static string Hertz(int? hz)
    {
        if (hz is not > 0)
            return "";
        if (hz >= 1000)
            return (hz.Value / 1000d).ToString("0.##", Cultuur) + " kHz";
        return hz.Value.ToString(Cultuur) + " Hz";
    }

    public static string Vouw(string? tekst)
    {
        if (string.IsNullOrEmpty(tekst))
            return "";

        var vorm = tekst.Normalize(NormalizationForm.FormD);
        var bouwer = new StringBuilder(vorm.Length);
        foreach (var teken in vorm)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(teken) != UnicodeCategory.NonSpacingMark)
                bouwer.Append(char.ToLowerInvariant(teken));
        }

        return bouwer.ToString().Normalize(NormalizationForm.FormC);
    }
}
