using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PowerDB.Core;
using PowerDB.Services;
using PowerDB.Views;

namespace PowerDB.ViewModels;

public sealed class ProbleemRij
{
    public required string Naam { get; init; }
    public required string Map { get; init; }
    public required string Bericht { get; init; }
    public bool HeeftMap => Map.Length > 0;
}

public enum InstellingenDeel
{
    Weergave,
    Afspelen,
    Bibliotheek,
    Database,
    Bijwerken,
    Diagnose
}

public sealed class DiagnoseRij
{
    public required string Label { get; init; }
    public required string Waarde { get; init; }
}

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
    readonly CancellationToken _leven;
    ReleaseAanbod? _aanbod;
    bool _klaar;

    public InstellingenViewModel(
        LibraryDatabase db,
        UiterlijkDienst uiterlijk,
        Voorkeuren voorkeuren,
        MainViewModel hoofd,
        Action bewaar,
        Func<long?, Task> inlezen,
        Func<Task> verwijderOntbrekend,
        Action herlaad,
        CancellationToken leven)
    {
        _db = db;
        _uiterlijk = uiterlijk;
        _voorkeuren = voorkeuren;
        Hoofd = hoofd;
        _bewaar = bewaar;
        _inlezen = inlezen;
        _verwijderOntbrekend = verwijderOntbrekend;
        _herlaad = herlaad;
        _leven = leven;
        TekstProcent = voorkeuren.TekstProcent;
        GelijkVolume = voorkeuren.GelijkVolume;
        IsLicht = voorkeuren.Thema == "licht";
        IsDonker = voorkeuren.Thema == "donker";
        IsSysteem = voorkeuren.Thema is not ("licht" or "donker");
        _klaar = true;
        Ververs();
    }

    public MainViewModel Hoofd { get; }

    [ObservableProperty] public partial ObservableCollection<BronRij> Bronnen { get; set; } = [];
    [ObservableProperty] public partial ObservableCollection<ProbleemRij> Problemen { get; set; } = [];
    [ObservableProperty] public partial ObservableCollection<DiagnoseRij> Diagnose { get; set; } = [];
    [ObservableProperty] public partial InstellingenDeel Deel { get; set; } = InstellingenDeel.Weergave;
    [ObservableProperty] public partial int TekstProcent { get; set; } = 100;
    [ObservableProperty] public partial bool GelijkVolume { get; set; } = true;
    [ObservableProperty] public partial bool IsLicht { get; set; }
    [ObservableProperty] public partial bool IsDonker { get; set; }
    [ObservableProperty] public partial bool IsSysteem { get; set; }
    [ObservableProperty] public partial string OntbrekendTekst { get; set; } = "";
    [ObservableProperty] public partial string DatabasePad { get; set; } = "";
    [ObservableProperty] public partial string BijwerkStatus { get; set; } = "Zoeken naar een nieuwe versie…";
    [ObservableProperty] public partial bool BijwerkBezig { get; set; }
    [ObservableProperty] public partial bool KanBijwerken { get; set; }

    public string VersieRegel => "Power DB " + AppBijwerker.VersieTekst + " · door Henk Hooijmans";
    public string BijwerkUitleg =>
        "Power DB kijkt bij het starten of GitHub een nieuwere versie heeft. Bijwerken vervangt alleen het programma en start opnieuw. De database en alle nummers, beoordelingen en afspeellijsten blijven staan.";

    public bool ToonDiagnose =>
#if DEBUG
        OperatingSystem.IsLinux();
#else
        false;
#endif

    public bool IsWeergave => Deel == InstellingenDeel.Weergave;
    public bool IsAfspelen => Deel == InstellingenDeel.Afspelen;
    public bool IsBibliotheek => Deel == InstellingenDeel.Bibliotheek;
    public bool IsDatabase => Deel == InstellingenDeel.Database;
    public bool IsBijwerken => Deel == InstellingenDeel.Bijwerken;
    public bool IsDiagnose => Deel == InstellingenDeel.Diagnose;
    public bool HeeftBronnen => Bronnen.Count > 0;
    public bool HeeftGeenBronnen => Bronnen.Count == 0;
    public bool HeeftOntbrekend { get; private set; }
    public bool HeeftProblemen => Problemen.Count > 0;
    public string ProbleemKop => Problemen.Count == 0
        ? "Geen problemen bij het lezen."
        : Nl.Aantal(Problemen.Count, "probleem bij het lezen.", "problemen bij het lezen.");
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

    partial void OnGelijkVolumeChanged(bool value)
    {
        if (!_klaar)
            return;
        _voorkeuren.GelijkVolume = value;
        Hoofd.Speler.ZetGelijkVolume(value);
        _bewaar();
    }

    partial void OnDeelChanged(InstellingenDeel value)
    {
        OnPropertyChanged(nameof(IsWeergave));
        OnPropertyChanged(nameof(IsAfspelen));
        OnPropertyChanged(nameof(IsBibliotheek));
        OnPropertyChanged(nameof(IsDatabase));
        OnPropertyChanged(nameof(IsBijwerken));
        OnPropertyChanged(nameof(IsDiagnose));
    }

    [RelayCommand]
    void KiesDeel(string deel)
    {
        if (Enum.TryParse<InstellingenDeel>(deel, out var gekozen))
            Deel = gekozen;
    }

    [RelayCommand]
    void KiesThema(string thema)
    {
        IsLicht = thema == "licht";
        IsDonker = thema == "donker";
        IsSysteem = thema == "systeem";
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
        Problemen = new ObservableCollection<ProbleemRij>(_db.Problemen().Select(NaarProbleem));
        var ontbrekend = _db.AantalOntbrekend();
        HeeftOntbrekend = ontbrekend > 0;
        OntbrekendTekst = ontbrekend == 0
            ? "Een scan van een aangesloten schijf of map haalt nummers weg die daar niet meer staan. Er staan nu geen ontbrekende nummers."
            : "Een scan van een aangesloten schijf of map haalt nummers weg die daar niet meer staan. "
              + Nl.Aantal(ontbrekend, "nummer is bij afspelen niet gevonden.", "nummers zijn bij afspelen niet gevonden.");
        DatabasePad = _db.Pad;
        if (ToonDiagnose)
            Diagnose = new ObservableCollection<DiagnoseRij>(DiagnoseRegels());
        OnPropertyChanged(nameof(HeeftProblemen));
        OnPropertyChanged(nameof(HeeftBronnen));
        OnPropertyChanged(nameof(HeeftGeenBronnen));
        OnPropertyChanged(nameof(HeeftOntbrekend));
        OnPropertyChanged(nameof(ProbleemKop));
        OnPropertyChanged(nameof(DatabaseTekst));
    }

    IEnumerable<DiagnoseRij> DiagnoseRegels()
    {
        var totalen = _db.Totalen();
        var debugmap = Path.Combine(AppPaden.GegevensMap(), "debug");
        yield return new DiagnoseRij { Label = "Build", Waarde = "Debug · alleen deze Ubuntu-computer" };
        yield return new DiagnoseRij { Label = "Systeem", Waarde = System.Runtime.InteropServices.RuntimeInformation.OSDescription };
        yield return new DiagnoseRij { Label = "Runtime", Waarde = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription };
        yield return new DiagnoseRij { Label = "Versie", Waarde = AppBijwerker.VersieTekst };
        yield return new DiagnoseRij { Label = "Database", Waarde = _db.Pad };
        yield return new DiagnoseRij { Label = "Nummers", Waarde = totalen.Nummers.ToString(Nl.Cultuur) };
        yield return new DiagnoseRij { Label = "Artiesten", Waarde = totalen.Artiesten.ToString(Nl.Cultuur) };
        yield return new DiagnoseRij { Label = "Albums", Waarde = totalen.Albums.ToString(Nl.Cultuur) };
        yield return new DiagnoseRij { Label = "Zoekindex", Waarde = _db.ZoekindexKlaar ? "Klaar" : "Bezig" };
        yield return new DiagnoseRij { Label = "Debugmap", Waarde = debugmap };
        yield return new DiagnoseRij { Label = "Meenemen", Waarde = "Nee. Een Windows-uitgave maakt deze map niet aan." };
    }

    static ProbleemRij NaarProbleem(ScanIssue probleem)
    {
        var pad = probleem.FilePath;
        var naam = Path.GetFileName(pad.Replace('\\', '/'));
        var map = pad;
        if (!string.IsNullOrEmpty(naam) && pad.EndsWith(naam, StringComparison.OrdinalIgnoreCase))
            map = pad[..^naam.Length].TrimEnd('\\', '/', ' ');
        if (string.IsNullOrEmpty(naam))
            naam = pad;
        return new ProbleemRij
        {
            Naam = naam,
            Map = map == naam ? "" : map,
            Bericht = probleem.Message
        };
    }

    [RelayCommand]
    public async Task Controleer()
    {
        if (BijwerkBezig)
            return;
        BijwerkBezig = true;
        KanBijwerken = false;
        BijwerkStatus = "Zoeken naar een nieuwe versie…";
        try
        {
            _aanbod = await AppBijwerker.Controleer(_leven);
            BijwerkStatus = _aanbod is null
                ? "Je hebt de nieuwste versie."
                : OperatingSystem.IsWindows()
                    ? $"Versie {_aanbod.Versie} staat klaar."
                    : $"Versie {_aanbod.Versie} staat op GitHub. Bijwerken installeert die op Windows en laat de database staan.";
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            _aanbod = null;
            BijwerkStatus = ex is InvalidOperationException
                ? ex.Message
                : "De controle lukte niet. Controleer de verbinding en probeer het opnieuw.";
            System.Diagnostics.Trace.WriteLine("Release controleren mislukt: " + ex.GetType().Name);
        }
        finally
        {
            BijwerkBezig = false;
            KanBijwerken = _aanbod is not null && OperatingSystem.IsWindows();
        }
    }

    [RelayCommand]
    async Task Bijwerken()
    {
        if (_aanbod is null || BijwerkBezig || !OperatingSystem.IsWindows())
            return;
        var versie = _aanbod.Versie;
        var ok = await Dialogen.Bevestig(
            "Bijwerken",
            $"Power DB {versie} vervangt het programma en start opnieuw. De database en alles wat erin staat blijft op deze computer staan.",
            "Bijwerken");
        if (!ok)
            return;

        BijwerkBezig = true;
        KanBijwerken = false;
        try
        {
            BijwerkStatus = "Downloaden…";
            var zip = await AppBijwerker.Download(_aanbod, new Progress<string>(tekst => BijwerkStatus = tekst), _leven);
            BijwerkStatus = "Bijwerken starten…";
            AppBijwerker.Start(zip);
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                desktop.Shutdown();
        }
        catch (OperationCanceledException)
        {
            BijwerkBezig = false;
            KanBijwerken = true;
        }
        catch (Exception ex)
        {
            BijwerkStatus = ex is InvalidOperationException
                ? ex.Message
                : "Bijwerken lukte niet. De database is niet aangeraakt.";
            System.Diagnostics.Trace.WriteLine("Bijwerken mislukt: " + ex);
            BijwerkBezig = false;
            KanBijwerken = true;
        }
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
            "Map uit de database halen",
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
