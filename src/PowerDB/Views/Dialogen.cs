using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using PowerDB.Core;

namespace PowerDB.Views;

public static class Dialogen
{
    public static async Task Toon(string titel, string tekst)
    {
        var eigenaar = Eigenaar();
        if (eigenaar is null)
            return;
        var venster = new MeldingVenster(titel, tekst);
        await venster.ShowDialog(eigenaar);
    }

    public static async Task<string?> KiesSchijf(IReadOnlyList<SchijfKeuze> schijven)
    {
        var eigenaar = Eigenaar();
        if (eigenaar is null)
            return null;
        var venster = new SchijfVenster(schijven);
        return await venster.ShowDialog<string?>(eigenaar);
    }

    public static async Task<TrackGegevens?> VraagGegevens(string titel, string artiest, string album, string componist, string albumArtiest)
    {
        var eigenaar = Eigenaar();
        if (eigenaar is null)
            return null;
        var venster = new GegevensVenster(titel, artiest, album, componist, albumArtiest);
        return await venster.ShowDialog<TrackGegevens?>(eigenaar);
    }

    public static async Task<string?> VraagNaam(string titel, string huidig)
    {
        var eigenaar = Eigenaar();
        if (eigenaar is null)
            return null;
        var venster = new NaamVenster(titel, huidig);
        return await venster.ShowDialog<string?>(eigenaar);
    }

    public static async Task<VerhuisKeuze?> Verhuis(IReadOnlyList<string> paden)
    {
        var eigenaar = Eigenaar();
        if (eigenaar is null)
            return null;
        var venster = new VerhuisVenster(paden);
        return await venster.ShowDialog<VerhuisKeuze?>(eigenaar);
    }

    public static async Task Afdrukken(IReadOnlyList<AfdrukRegel> regels)
    {
        var eigenaar = Eigenaar();
        if (eigenaar is null || regels.Count == 0)
            return;
        var venster = new AfdrukVenster(regels);
        await venster.ShowDialog(eigenaar);
    }

    public static async Task<bool> Bevestig(string titel, string tekst, string knop)
    {
        var eigenaar = Eigenaar();
        if (eigenaar is null)
            return false;
        var venster = new BevestigVenster(titel, tekst, knop);
        return await venster.ShowDialog<bool>(eigenaar);
    }

    static Window? Eigenaar() =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
}
