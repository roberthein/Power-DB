namespace PowerDB.Core;

public static class Bronnen
{
    public static (bool Ok, string? Fout, string Pad, string Label) ValideerNieuw(
        string invoer,
        IEnumerable<string> bestaand,
        bool? isBestand = null)
    {
        var ruw = invoer.Trim().Trim('"').Trim();
        if (ruw.Length == 0)
            return (false, "Vul een pad in.", "", "");

        string volledig;
        try
        {
            volledig = Paden.Sleutel(ruw);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return (false, "Dit pad is ongeldig.", "", "");
        }

        if (isBestand == true)
        {
            var map = Path.GetDirectoryName(volledig);
            if (string.IsNullOrEmpty(map))
                return (false, "Kies een map, geen bestand.", volledig, "");
            try
            {
                volledig = Paden.Sleutel(map);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return (false, "Dit pad is ongeldig.", "", "");
            }
        }

        foreach (var pad in bestaand)
        {
            if (Paden.Overlapt(pad, volledig))
                return (false, "Deze map overlapt een map die al in de bibliotheek staat.", volledig, "");
        }

        return (true, null, volledig, Paden.Label(volledig));
    }
}
