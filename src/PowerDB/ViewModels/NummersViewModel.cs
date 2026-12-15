using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using PowerDB.Core;

namespace PowerDB.ViewModels;

public partial class NummersViewModel : ObservableObject, ITrackScherm
{
    readonly BibliotheekStaat _staat;
    string _zoek = "";
    string _kolom = "standaard";
    bool _af;
    int _generatie;

    public NummersViewModel(
        BibliotheekStaat staat,
        ITrackActies acties,
        MainViewModel hoofd,
        TabelOpslag tabel,
        string sleutel,
        string standaardKolom,
        string leegTitel,
        string leegUitleg)
    {
        _staat = staat;
        Acties = acties;
        Hoofd = hoofd;
        Tabel = tabel;
        SorteerSleutel = sleutel;
        LeegTitel = leegTitel;
        LeegUitleg = leegUitleg;
        Rijen = new TrackVenster(staat, []);
        (_kolom, _af) = tabel.SorteerVan(SorteerSleutel, standaardKolom, false);
    }

    public ITrackActies Acties { get; }
    public MainViewModel Hoofd { get; }
    public TabelOpslag Tabel { get; }
    public string SorteerSleutel { get; }
    public string LeegTitel { get; }
    public string LeegUitleg { get; }
    public bool KanSorteren => true;
    public TrackRij? GekozenRij { get; set; }
    public long SelecteerId { get; set; }
    public Action? NaTeller { get; set; }

    [ObservableProperty] public partial TrackVenster Rijen { get; set; }
    [ObservableProperty] public partial string Teller { get; set; } = "";
    [ObservableProperty] public partial bool Leeg { get; set; }
    [ObservableProperty] public partial bool GeenResultaat { get; set; }

    partial void OnTellerChanged(string value) => NaTeller?.Invoke();

    public void ZetZoek(string zoek)
    {
        _zoek = zoek;
        Teller = string.IsNullOrWhiteSpace(zoek) ? "Laden…" : "Zoeken…";
        _ = LaadAsync();
    }

    public void Ververs() => ZetZoek(_zoek);

    public void LaatLos()
    {
        _generatie++;
        Rijen = new TrackVenster(_staat, []);
    }

    public void Sorteer(string kolom)
    {
        if (_kolom == kolom)
            _af = !_af;
        else
        {
            _kolom = kolom;
            _af = RijSorter.EerstHoog(kolom);
        }

        Tabel.ZetSorteer(SorteerSleutel, _kolom, _af);
        Ververs();
    }

    async Task LaadAsync()
    {
        var gen = ++_generatie;
        var zoek = _zoek;
        var kolom = _kolom;
        var af = _af;
        NummerOverzicht overzicht;
        try
        {
            overzicht = await Task.Run(() => _staat.Db.Overzicht(zoek));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine("Nummers laden mislukt: " + ex.Message);
            await Dispatcher.UIThread.InvokeAsync(Hoofd.EersteSchermKlaar);
            return;
        }

        if (gen != _generatie)
            return;
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (gen != _generatie)
                return;
            Toon(overzicht, zoek, kolom, af);
        });
    }

    void Toon(NummerOverzicht overzicht, string zoek, string kolom, bool af)
    {
        var zoekt = !string.IsNullOrWhiteSpace(zoek);
        Leeg = !zoekt && !overzicht.IndexBezig && overzicht.Totaal == 0;
        GeenResultaat = zoekt && !overzicht.IndexBezig && overzicht.Totaal == 0;
        Rijen = new TrackVenster(
            _staat,
            overzicht.Zichtbaar,
            (eerste, aantal) => _staat.Db.LeesRijen(zoek, kolom, af, eerste, aantal),
            id => _staat.Db.Positie(id, zoek, kolom, af),
            () => _staat.Db.ZoekNummers(zoek, kolom, af).Ids);
        Teller = overzicht.IndexBezig
            ? "Zoekindex wordt bijgewerkt…"
            : Leeg
                ? ""
                : !zoekt
                    ? Nl.Aantal(overzicht.Zichtbaar, "nummer", "nummers")
                    : overzicht.Afgekapt
                        ? $"{Nl.Getal(overzicht.Zichtbaar)} van {Nl.Getal(overzicht.Totaal)} — verfijn de zoekopdracht"
                        : $"{Nl.Getal(overzicht.Zichtbaar)} van {Nl.Getal(overzicht.Totaal)}";
        Hoofd.EersteSchermKlaar();
    }
}
