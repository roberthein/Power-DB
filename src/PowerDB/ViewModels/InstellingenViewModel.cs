using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PowerDB.Core;
using PowerDB.Views;

namespace PowerDB.ViewModels;

public sealed class BronRij
{
    public long Id { get; init; }
    public required string Label { get; init; }
    public required string Pad { get; init; }
    public required string Status { get; init; }
    public required string Laatst { get; init; }
    public required IRelayCommand InlezenCommand { get; init; }
    public required IAsyncRelayCommand VerwijderenCommand { get; init; }
}

public partial class InstellingenViewModel : ObservableObject
{
    readonly LibraryDatabase _db;
    readonly UiterlijkDienst _uiterlijk;
    readonly Voorkeuren _voorkeuren;
    readonly Action _bewaar;
    readonly Func<long?, Task> _inlezen;
    readonly Func<Task> _verwijderOntbrekend;
    readonly Action _herlaad;
    bool _klaar;

    public InstellingenViewModel(
        LibraryDatabase db,
        UiterlijkDienst uiterlijk,
        Voorkeuren voorkeuren,
        MainViewModel hoofd,
        Action bewaar,
        Func<long?, Task> inlezen,
        Func<Task> verwijderOntbrekend,
        Action herlaad)
    {
        _db = db;
        _uiterlijk = uiterlijk;
        _voorkeuren = voorkeuren;
        Hoofd = hoofd;
        _bewaar = bewaar;
        _inlezen = inlezen;
        _verwijderOntbrekend = verwijderOntbrekend;
        _herlaad = herlaad;
        TekstProcent = voorkeuren.TekstProcent;
        IsLicht = voorkeuren.Thema == "licht";
        IsDonker = voorkeuren.Thema == "donker";
        IsSysteem = voorkeuren.Thema is not ("licht" or "donker");
        _klaar = true;
        Ververs();
    }

    public MainViewModel Hoofd { get; }

    [ObservableProperty] public partial ObservableCollection<BronRij> Bronnen { get; set; } = [];
    [ObservableProperty] public partial ObservableCollection<string> Problemen { get; set; } = [];
    [ObservableProperty] public partial int TekstProcent { get; set; } = 100;
    [ObservableProperty] public partial bool IsLicht { get; set; }
    [ObservableProperty] public partial bool IsDonker { get; set; }
    [ObservableProperty] public partial bool IsSysteem { get; set; }
    [ObservableProperty] public partial string OntbrekendTekst { get; set; } = "";
    [ObservableProperty] public partial string DatabasePad { get; set; } = "";

    public bool HeeftProblemen => Problemen.Count > 0;
    public string TekstLabel => $"Tekstgrootte {TekstProcent}%";
    public string DatabaseTekst => "Bestand: " + DatabasePad;

    partial void OnTekstProcentChanged(int value)
    {
        if (!_klaar)
            return;
        _uiterlijk.PasTekst(value);
        _voorkeuren.TekstProcent = value;
        OnPropertyChanged(nameof(TekstLabel));
        _bewaar();
    }

    partial void OnIsLichtChanged(bool value) { if (value) ZetThema("licht"); }
    partial void OnIsDonkerChanged(bool value) { if (value) ZetThema("donker"); }
    partial void OnIsSysteemChanged(bool value) { if (value) ZetThema("systeem"); }

    public void Ververs()
    {
        Bronnen = new ObservableCollection<BronRij>(_db.Bronnen().Select(bron => new BronRij
        {
            Id = bron.Id,
            Label = bron.Label,
            Pad = bron.Path,
            Status = bron.Available switch
            {
                true => "Bereikbaar",
                false => "Niet aangesloten",
                _ => "Nog niet gecontroleerd"
            },
            Laatst = bron.LastScanUtc is null ? "Nog niet ingelezen" : "Ingelezen " + Nl.Datum(bron.LastScanUtc),
            InlezenCommand = new RelayCommand(() => _ = _inlezen(bron.Id)),
            VerwijderenCommand = new AsyncRelayCommand(() => VerwijderBron(bron.Id, bron.Label))
        }));
        Problemen = new ObservableCollection<string>(_db.Problemen().Select(p => p.FilePath + " · " + p.Message));
        var ontbrekend = _db.AantalOntbrekend();
        OntbrekendTekst = ontbrekend == 0
            ? "Geen ontbrekende nummers."
            : Nl.Aantal(ontbrekend, "nummer is niet gevonden bij de laatste scan.", "nummers zijn niet gevonden bij de laatste scan.");
        DatabasePad = _db.Pad;
        OnPropertyChanged(nameof(HeeftProblemen));
        OnPropertyChanged(nameof(DatabaseTekst));
    }

    [RelayCommand]
    Task AllesInlezen() => _inlezen(null);

    [RelayCommand]
    async Task OntbrekendWeg()
    {
        if (_db.AantalOntbrekend() == 0)
            return;
        var ok = await Dialogen.Bevestig(
            "Ontbrekende nummers weghalen",
            "Deze nummers verdwijnen uit Power DB. De bestanden zelf, als ze er nog zijn, blijven staan.",
            "Weghalen");
        if (!ok)
            return;
        await _verwijderOntbrekend();
    }

    async Task VerwijderBron(long id, string label)
    {
        var ok = await Dialogen.Bevestig(
            "Map uit de bibliotheek halen",
            $"„{label}” verdwijnt uit Power DB. De muziekbestanden blijven op hun plaats staan.",
            "Weghalen");
        if (!ok)
            return;
        _db.VerwijderBron(id);
        _herlaad();
    }

    void ZetThema(string thema)
    {
        if (!_klaar)
            return;
        _uiterlijk.PasThema(thema);
        _voorkeuren.Thema = thema;
        _bewaar();
    }
}
