using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PowerDB.Core;
using PowerDB.Services;
using PowerDB.Views;

namespace PowerDB.ViewModels;

public enum Scherm
{
    Bestandsnaam,
    Nummers,
    Albums,
    Artiesten,
    Genres,
    Mappen,
    Selecties,
    Afspeellijsten,
    Duplicaten,
    Instellingen
}

public partial class MainViewModel : ObservableObject, ITrackActies
{
    readonly LibraryDatabase _db;
    readonly LibraryScanner _scanner;
    readonly LibVlcAfspeler _engine;
    readonly CancellationTokenSource _leven = new();
    readonly DispatcherTimer _zoekTimer;
    readonly DispatcherTimer _beschikbaarTimer;
    readonly Dictionary<long, bool?> _laatste = [];
    CancellationTokenSource? _scan;
    string _zoekConcept = "";
    int _herlaad;
    int _telling;
    int _herstel;
    Scherm _gezien = Scherm.Bestandsnaam;
    bool _bezigBeschikbaar;
    bool _vensterOpen;
    bool _schermKlaar;
    bool _bannerWacht;
    DateTime? _geopend;

    public MainViewModel()
    {
        _db = new LibraryDatabase(AppPaden.DatabasePad());
        HoesCache.Koppel(_db);
        Voorkeuren = Voorkeuren.Laad(_db);
        Uiterlijk = new UiterlijkDienst();
        Uiterlijk.PasTekst(Voorkeuren.TekstProcent);
        Uiterlijk.PasThema(Voorkeuren.Thema);
        Staat = new BibliotheekStaat(_db);
        Tabel = new TabelOpslag(_db);
        _engine = new LibVlcAfspeler();
        Speler = new SpelerViewModel(_engine, Staat, _db, Voorkeuren, Bewaar);
        Bestanden = new NummersViewModel(
            Staat, this, this, Tabel, "bestandsnaam", "locatie",
            "Nog geen muziek in Power DB",
            "Gebruik Toevoegen hierboven, of plak een pad naar een schijf of netwerkmap. De bestanden blijven waar ze zijn.");
        Nummers = new NummersViewModel(
            Staat, this, this, Tabel, "nummers", "standaard",
            "Nog geen muziek in Power DB",
            "Gebruik Toevoegen hierboven, of plak een pad naar een schijf of netwerkmap. De bestanden blijven waar ze zijn.");
        Albums = new GroepPaginaViewModel(GroepSoort.Albums, Staat, this, Tabel);
        Artiesten = new GroepPaginaViewModel(GroepSoort.Artiesten, Staat, this, Tabel);
        Genres = new GroepPaginaViewModel(GroepSoort.Genres, Staat, this, Tabel);
        Mappen = new GroepPaginaViewModel(GroepSoort.Mappen, Staat, this, Tabel);
        Selecties = new GroepPaginaViewModel(GroepSoort.Selecties, Staat, this, Tabel);
        Duplicaten = new GroepPaginaViewModel(GroepSoort.Duplicaten, Staat, this, Tabel);
        Afspeellijsten = new AfspeellijstenViewModel(_db, Staat, this, Tabel);
        Bestanden.NaTeller = WerkTeller;
        Nummers.NaTeller = WerkTeller;
        Albums.NaTeller = WerkTeller;
        Artiesten.NaTeller = WerkTeller;
        Genres.NaTeller = WerkTeller;
        Mappen.NaTeller = WerkTeller;
        Selecties.NaTeller = WerkTeller;
        Afspeellijsten.NaTeller = WerkTeller;
        Duplicaten.NaTeller = WerkTeller;
        Instellingen = new InstellingenViewModel(
            _db, Uiterlijk, Voorkeuren, this, Bewaar, Inlezen, VerwijderOntbrekend, () => _ = HerlaadAsync(), _leven.Token);
        _scanner = new LibraryScanner(_db);
        _zoekTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        _zoekTimer.Tick += (_, _) =>
        {
            _zoekTimer.Stop();
            PasZoek();
        };
        _beschikbaarTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _beschikbaarTimer.Tick += async (_, _) => await ControleerBronnen();
        _beschikbaarTimer.Start();
#if DEBUG
        if (OperatingSystem.IsLinux())
            DebugBibliotheek.Zorg(_db);
#endif
        _ = HerlaadAsync();
        _ = BewaarHoezenAsync();
        _ = Instellingen.Controleer();
    }

    async Task BewaarHoezenAsync()
    {
        try
        {
            var totaal = 0;
            for (var i = 0; i < 8 && !_leven.IsCancellationRequested; i++)
            {
                var n = await Task.Run(() => _db.HerstelHoezen(80));
                totaal += n;
                if (n == 0)
                    break;
                await Task.Delay(40, _leven.Token);
            }

            if (totaal <= 0)
                return;
            HoesCache.Leeg();
            Speler.WerkHoesBij();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine("Hoezen bewaren mislukt: " + ex.Message);
        }
    }

    public Voorkeuren Voorkeuren { get; }
    public UiterlijkDienst Uiterlijk { get; }
    public BibliotheekStaat Staat { get; }
    public TabelOpslag Tabel { get; }
    public SpelerViewModel Speler { get; }
    public NummersViewModel Bestanden { get; }
    public NummersViewModel Nummers { get; }
    public GroepPaginaViewModel Albums { get; }
    public GroepPaginaViewModel Artiesten { get; }
    public GroepPaginaViewModel Genres { get; }
    public GroepPaginaViewModel Mappen { get; }
    public GroepPaginaViewModel Selecties { get; }
    public GroepPaginaViewModel Duplicaten { get; }
    public AfspeellijstenViewModel Afspeellijsten { get; }
    public InstellingenViewModel Instellingen { get; }

    [ObservableProperty] public partial bool ToonStart { get; set; }
    [ObservableProperty] public partial bool Geladen { get; set; }
    [ObservableProperty] public partial bool ToonBanner { get; set; } = true;
    [ObservableProperty] public partial bool Bezig { get; set; }
    [ObservableProperty] public partial Scherm Scherm { get; set; } = Scherm.Bestandsnaam;
    [ObservableProperty] public partial string Zoek { get; set; } = "";
    [ObservableProperty] public partial string PadTekst { get; set; } = "";
    [ObservableProperty] public partial string PadMelding { get; set; } = "";
    [ObservableProperty] public partial string Voortgang { get; set; } = "";
    [ObservableProperty] public partial string ScanMelding { get; set; } = "";
    [ObservableProperty] public partial string Teller { get; set; } = "";
    [ObservableProperty] public partial string NummersTekst { get; set; } = "0 nummers";
    [ObservableProperty] public partial string ArtiestenTekst { get; set; } = "0 artiesten";
    [ObservableProperty] public partial string AlbumsTekst { get; set; } = "0 albums";
    [ObservableProperty] public partial string ImportKop { get; set; } = "Importeren in de database";
    [ObservableProperty] public partial string ImportDetail { get; set; } = "";
    [ObservableProperty] public partial string ImportBestand { get; set; } = "";
    [ObservableProperty] public partial double ImportMaximum { get; set; } = 1;
    [ObservableProperty] public partial double ImportWaarde { get; set; }
    [ObservableProperty] public partial bool ImportOnbepaald { get; set; } = true;

    public bool HeeftPadMelding => PadMelding.Length > 0;
    public bool HeeftScanMelding => ScanMelding.Length > 0;
    public bool HeeftTeller => Teller.Length > 0;
    public bool IsBestandsnaam => Scherm == Scherm.Bestandsnaam;
    public bool IsNummers => Scherm == Scherm.Nummers;
    public bool IsAlbums => Scherm == Scherm.Albums;
    public bool IsArtiesten => Scherm == Scherm.Artiesten;
    public bool IsGenres => Scherm == Scherm.Genres;
    public bool IsMappen => Scherm == Scherm.Mappen;
    public bool IsSelecties => Scherm == Scherm.Selecties;
    public bool IsAfspeellijsten => Scherm == Scherm.Afspeellijsten;
    public bool IsDuplicaten => Scherm == Scherm.Duplicaten;
    public bool IsInstellingen => Scherm == Scherm.Instellingen;

    public string SchermNaam => Scherm.ToString();

    public string Kop => Scherm switch
    {
        Scherm.Bestandsnaam => "Bestandsnaam",
        Scherm.Nummers => "Nummers",
        Scherm.Albums => "Albums",
        Scherm.Artiesten => "Artiesten",
        Scherm.Genres => "Genres",
        Scherm.Mappen => "Mappen",
        Scherm.Selecties => "Selecties",
        Scherm.Afspeellijsten => "Afspeellijsten",
        Scherm.Duplicaten => "Duplicaten",
        _ => "Instellingen"
    };

    partial void OnPadMeldingChanged(string value) => OnPropertyChanged(nameof(HeeftPadMelding));
    partial void OnScanMeldingChanged(string value) => OnPropertyChanged(nameof(HeeftScanMelding));
    partial void OnTellerChanged(string value) => OnPropertyChanged(nameof(HeeftTeller));

    partial void OnSchermChanged(Scherm value)
    {
        OnPropertyChanged(nameof(IsBestandsnaam));
        OnPropertyChanged(nameof(IsNummers));
        OnPropertyChanged(nameof(SchermNaam));
        OnPropertyChanged(nameof(IsAlbums));
        OnPropertyChanged(nameof(IsArtiesten));
        OnPropertyChanged(nameof(IsGenres));
        OnPropertyChanged(nameof(IsMappen));
        OnPropertyChanged(nameof(IsSelecties));
        OnPropertyChanged(nameof(IsAfspeellijsten));
        OnPropertyChanged(nameof(IsDuplicaten));
        OnPropertyChanged(nameof(IsInstellingen));
        OnPropertyChanged(nameof(Kop));
        if (_gezien != value)
        {
            LaatSchermLos(_gezien);
            _gezien = value;
        }

        if (Bestanden is not null)
            PasZoek();
    }

    void LaatSchermLos(Scherm scherm)
    {
        switch (scherm)
        {
            case Scherm.Bestandsnaam:
                Bestanden.LaatLos();
                break;
            case Scherm.Nummers:
                Nummers.LaatLos();
                break;
            case Scherm.Albums:
                Albums.LaatLos();
                break;
            case Scherm.Artiesten:
                Artiesten.LaatLos();
                break;
            case Scherm.Genres:
                Genres.LaatLos();
                break;
            case Scherm.Mappen:
                Mappen.LaatLos();
                break;
            case Scherm.Selecties:
                Selecties.LaatLos();
                break;
            case Scherm.Afspeellijsten:
                Afspeellijsten.LaatLos();
                break;
            case Scherm.Duplicaten:
                Duplicaten.LaatLos();
                break;
        }
    }

    partial void OnZoekChanged(string value)
    {
        _zoekConcept = value;
        _zoekTimer.Stop();
        _zoekTimer.Start();
    }

    [RelayCommand]
    void OpenDatabase() => ToonStart = false;

    [RelayCommand]
    void GaNaar(string naam)
    {
        if (Enum.TryParse<Scherm>(naam, out var scherm))
            Scherm = scherm;
    }

    [RelayCommand]
    Task PadToevoegen() => VoegPaden([PadTekst]);

    [RelayCommand]
    async Task Bladeren()
    {
        var venster = Venster();
        if (venster is null)
            return;
        var mappen = await venster.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Kies een map met muziek",
            AllowMultiple = true
        });
        var paden = mappen
            .Select(map => map.TryGetLocalPath())
            .Where(pad => !string.IsNullOrWhiteSpace(pad))
            .Cast<string>()
            .ToList();
        if (mappen.Count > 0 && paden.Count == 0)
        {
            PadMelding = "Deze locatie heeft geen lokaal pad. Plak een pad, bijvoorbeeld \\\\nas\\muziek.";
            return;
        }

        if (paden.Count > 0)
            await VoegPaden(paden);
    }

    [RelayCommand]
    void StopInlezen() => _scan?.Cancel();

    [RelayCommand]
    async Task KiesSchijf()
    {
        var schijven = await Task.Run(Schijven.Beschikbaar);
        if (schijven.Count == 0)
        {
            PadMelding = "Geen aangesloten schijf gevonden.";
            return;
        }

        var pad = await Dialogen.KiesSchijf(schijven);
        if (!string.IsNullOrWhiteSpace(pad))
            await VoegPaden([pad]);
    }

    public async Task VoegPaden(IReadOnlyList<string> invoer)
    {
        var bestaand = _db.Bronnen().Select(b => b.Path).ToList();
        var nieuw = new List<long>();
        string? fout = null;
        foreach (var regel in invoer)
        {
            if (string.IsNullOrWhiteSpace(regel))
                continue;
            bool? isBestand = File.Exists(regel) ? true : Directory.Exists(regel) ? false : null;
            var uitkomst = Bronnen.ValideerNieuw(regel, bestaand, isBestand);
            if (!uitkomst.Ok)
            {
                fout ??= uitkomst.Fout;
                continue;
            }

            try
            {
                var id = _db.VoegBron(uitkomst.Pad, uitkomst.Label);
                bestaand.Add(uitkomst.Pad);
                nieuw.Add(id);
            }
            catch (InvalidOperationException ex)
            {
                fout ??= ex.Message;
            }
        }

        PadMelding = fout ?? "";
        if (nieuw.Count == 0)
            return;
        PadTekst = "";
        ToonStart = false;
        Scherm = Scherm.Nummers;
        await InlezenLijst(nieuw);
    }

    public void Afspelen(IReadOnlyList<long> ids, TrackRij start)
    {
        ToonStart = false;
        _ = Speler.Afspelen(ids, start);
    }

    public void NaarWachtrij(IReadOnlyList<TrackRij> gekozen) => Speler.NaarWachtrij(gekozen);

    public void AlsVolgende(IReadOnlyList<TrackRij> gekozen) => Speler.AlsVolgende(gekozen);

    public void Beoordeling(IReadOnlyList<TrackRij> gekozen, int sterren)
    {
        foreach (var rij in gekozen)
            rij.Beoordeling = Math.Clamp(sterren, 0, 5);
    }

    public async void WijzigGegevens(TrackRij rij)
    {
        var gekozen = await Dialogen.VraagGegevens(rij.Titel, rij.Artiest, rij.Album, rij.Composer, rij.AlbumArtiest);
        if (gekozen is null)
            return;
        var opgeslagen = _db.ZetGegevens(rij.Id, gekozen.Titel, gekozen.Artiest, gekozen.Album, gekozen.Componist);
        if (opgeslagen is null)
            return;
        rij.PasGegevens(opgeslagen);
        PasZoek();
        Speler.NaGegevens(rij.Id);
    }

    public IReadOnlyList<(long Id, string Naam)> LijstNamen() =>
        _db.Afspeellijsten().Select(p => (p.Id, p.Name)).ToList();

    public void NaarAfspeellijst(long id, IReadOnlyList<TrackRij> gekozen)
    {
        _db.VoegAanAfspeellijst(id, gekozen.Select(r => r.Id).ToList());
        Afspeellijsten.Ververs();
    }

    public void NieuweAfspeellijst(IReadOnlyList<TrackRij> gekozen) =>
        Afspeellijsten.MaakMet(gekozen.Select(r => r.Id).ToList());

    public async void Afdrukken(IReadOnlyList<TrackRij> gekozen)
    {
        var regels = new List<AfdrukRegel>();
        foreach (var rij in gekozen)
        {
            var titel = string.IsNullOrWhiteSpace(rij.Titel) ? rij.Bestandsnaam : rij.Titel.Trim();
            regels.Add(new AfdrukRegel(titel, rij.Artiest.Trim(), rij.Album.Trim(), rij.DuurTekst));
        }

        await Dialogen.Afdrukken(regels);
    }

    public void Sluit()
    {
        _beschikbaarTimer.Stop();
        _zoekTimer.Stop();
        _scan?.Cancel();
        _leven.Cancel();
        Speler.Sluit();
        if (Venster() is { WindowState: WindowState.Normal } venster)
        {
            Voorkeuren.VensterBreedte = venster.Width;
            Voorkeuren.VensterHoogte = venster.Height;
        }

        try
        {
            Voorkeuren.SlaOp(_db);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine("Voorkeuren opslaan mislukt: " + ex.Message);
        }

        try
        {
            Staat.WachtSchrijf();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine("Wachten op schrijven mislukt: " + ex.Message);
        }

        _engine.Dispose();
        _db.Dispose();
    }

    Task Inlezen(long? bronId) =>
        bronId is long id ? InlezenLijst([id]) : InlezenLijst(_db.Bronnen().Select(b => b.Id).ToList());

    async Task InlezenLijst(IReadOnlyList<long> ids)
    {
        if (Bezig || ids.Count == 0)
            return;
        Bezig = true;
        await Task.Run(Staat.WachtSchrijf);
        ScanMelding = "";
        ImportKop = "Importeren in de database";
        ImportDetail = "Alle submappen worden doorzocht.";
        ImportBestand = "";
        ImportOnbepaald = true;
        ImportMaximum = 1;
        ImportWaarde = 0;
        _scan = CancellationTokenSource.CreateLinkedTokenSource(_leven.Token);
        var problemen = 0;
        var verwijderd = 0;
        var meldingen = new List<string>();
        try
        {
            foreach (var id in ids)
            {
                if (_scan.IsCancellationRequested)
                    break;
                var voortgang = new Progress<ScanProgress>(ToonVoortgang);
                var resultaat = await _scanner.ScanAsync(id, voortgang, _scan.Token);
                problemen += resultaat.Problemen;
                verwijderd += resultaat.Verwijderd;
                if (resultaat.Afgebroken)
                {
                    meldingen.Add(resultaat.Melding ?? "Inlezen gestopt.");
                    break;
                }

                if (resultaat.NietBereikbaar && !string.IsNullOrWhiteSpace(resultaat.Melding))
                    meldingen.Add(resultaat.Melding);
            }

            if (verwijderd > 0)
                meldingen.Add(Nl.Aantal(verwijderd, "nummer stond niet meer op de schijf en is uit de database gehaald.", "nummers stonden niet meer op de schijf en zijn uit de database gehaald."));
            if (meldingen.Count == 0 && problemen > 0)
                meldingen.Add(Nl.Aantal(problemen, "bestand kon niet worden gelezen.", "bestanden konden niet worden gelezen."));
            ScanMelding = string.Join(" ", meldingen);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ScanMelding = "Inlezen mislukt. " + ex.Message;
        }
        finally
        {
            Bezig = false;
            Voortgang = "";
            HoesCache.Leeg();
            await HerlaadAsync();
            Speler.WerkHoesBij();
        }
    }

    Task VerwijderOntbrekend()
    {
        _db.VerwijderOntbrekend();
        return HerlaadAsync();
    }

    async Task HerlaadAsync()
    {
        var generatie = Interlocked.Increment(ref _herlaad);
        var (totalen, indexKlaar) = await Task.Run(() => (_db.Totalen(), _db.ZoekindexKlaar));
        if (generatie != _herlaad)
            return;
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (generatie != _herlaad)
                return;
            Staat.Leeg();
            ZetTotalen(totalen);
            PasZoek();
            Instellingen.Ververs();
            ZaaiBeschikbaarheid();
            Geladen = true;
            Speler.WerkHoesBij();
        });
        StartHerstel();
        if (!indexKlaar)
            _ = BouwIndexAsync();
    }

    void StartHerstel()
    {
        if (Interlocked.Exchange(ref _herstel, 1) != 0)
            return;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(400, _leven.Token);
                var n = _db.HerstelOnbekendeAlbums() + _db.HerstelDuur();
                if (n > 0 && !_leven.IsCancellationRequested)
                    await Dispatcher.UIThread.InvokeAsync(HerlaadAsync);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine("Herstel mislukt: " + ex.Message);
            }
        });
    }

    async Task BouwIndexAsync()
    {
        try
        {
            await Task.Run(() => _db.BouwZoekindex());
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (!_leven.IsCancellationRequested)
                    PasZoek();
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine("Zoekindex: " + ex.Message);
        }
    }

    void ToonVoortgang(ScanProgress p)
    {
        ImportBestand = p.Huidig;
        switch (p.Fase)
        {
            case ScanFase.Zoeken:
                ImportKop = "Submappen doorzoeken";
                ImportDetail = $"{p.Bron}: {Nl.Getal(p.Gevonden)} nummers gevonden, ook in submappen.";
                ImportOnbepaald = true;
                break;
            case ScanFase.Lezen:
                ImportKop = "Nummers lezen";
                ImportDetail = $"{p.Bron}: {Nl.Getal(p.Klaar)} van {Nl.Getal(p.Totaal)}";
                ImportOnbepaald = p.Totaal <= 0;
                ImportMaximum = Math.Max(p.Totaal, 1);
                ImportWaarde = p.Klaar;
                break;
            default:
                ImportKop = "Opslaan in de database";
                ImportDetail = $"{p.Bron}: {Nl.Getal(p.Klaar)} van {Nl.Getal(p.Totaal)} nummers";
                ImportOnbepaald = false;
                ImportMaximum = Math.Max(p.Totaal, 1);
                ImportWaarde = p.Klaar;
                break;
        }

        Voortgang = ImportKop;
    }

    public void VensterZichtbaar()
    {
        _vensterOpen = true;
        Dispatcher.UIThread.Post(() =>
        {
            _geopend = DateTime.UtcNow;
            ProbeerBannerWeg();
        }, DispatcherPriority.Background);
    }

    public void EersteSchermKlaar()
    {
        if (_schermKlaar)
            return;
        _schermKlaar = true;
        ProbeerBannerWeg();
    }

    void ProbeerBannerWeg()
    {
        if (!ToonBanner || !_vensterOpen || !_schermKlaar || _bannerWacht || _geopend is null)
            return;
        var rest = TimeSpan.FromMilliseconds(1200) - (DateTime.UtcNow - _geopend.Value);
        if (rest <= TimeSpan.Zero)
        {
            ToonBanner = false;
            return;
        }

        _bannerWacht = true;
        var timer = new DispatcherTimer { Interval = rest };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            ToonBanner = false;
        };
        timer.Start();
    }

    void ZetTotalen(DatabaseTotalen totalen)
    {
        NummersTekst = Nl.Getal(totalen.Nummers) + (totalen.Nummers == 1 ? " nummer" : " nummers");
        ArtiestenTekst = Nl.Getal(totalen.Artiesten) + (totalen.Artiesten == 1 ? " artiest" : " artiesten");
        AlbumsTekst = Nl.Getal(totalen.Albums) + (totalen.Albums == 1 ? " album" : " albums");
    }

    void ZetNummersAlleen(long nummers)
    {
        NummersTekst = Nl.Getal(nummers) + (nummers == 1 ? " nummer" : " nummers");
        ArtiestenTekst = "—";
        AlbumsTekst = "—";
    }

    void PasZoek()
    {
        var zoek = _zoekConcept;
        var telling = ++_telling;
        _ = Task.Run(() =>
        {
            try
            {
                var snel = _db.TelNummers(zoek);
                Dispatcher.UIThread.Post(() =>
                {
                    if (telling != _telling)
                        return;
                    if (snel.Volledig)
                        ZetTotalen(new DatabaseTotalen(0, snel.Nummers, snel.Albums, snel.Artiesten));
                    else
                        ZetNummersAlleen(snel.Nummers);
                });
                if (snel.Volledig || !snel.Smal)
                    return;
                var vol = _db.TotalenVoorZoek(zoek);
                Dispatcher.UIThread.Post(() =>
                {
                    if (telling == _telling)
                        ZetTotalen(vol);
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine("Tellen mislukt: " + ex.Message);
            }
        });

        switch (Scherm)
        {
            case Scherm.Bestandsnaam:
                Bestanden.ZetZoek(_zoekConcept);
                break;
            case Scherm.Nummers:
                Nummers.ZetZoek(_zoekConcept);
                break;
            case Scherm.Albums:
                Albums.ZetZoek(_zoekConcept);
                break;
            case Scherm.Artiesten:
                Artiesten.ZetZoek(_zoekConcept);
                break;
            case Scherm.Genres:
                Genres.ZetZoek(_zoekConcept);
                break;
            case Scherm.Mappen:
                Mappen.ZetZoek(_zoekConcept);
                break;
            case Scherm.Selecties:
                Selecties.ZetZoek(_zoekConcept);
                break;
            case Scherm.Afspeellijsten:
                Afspeellijsten.ZetZoek(_zoekConcept);
                break;
            case Scherm.Duplicaten:
                Duplicaten.ZetZoek(_zoekConcept);
                break;
            default:
                Teller = "";
                EersteSchermKlaar();
                break;
        }
    }

    void WerkTeller()
    {
        Teller = Scherm switch
        {
            Scherm.Bestandsnaam => Bestanden.Teller,
            Scherm.Nummers => Nummers.Teller,
            Scherm.Albums => Albums.Teller,
            Scherm.Artiesten => Artiesten.Teller,
            Scherm.Genres => Genres.Teller,
            Scherm.Mappen => Mappen.Teller,
            Scherm.Selecties => Selecties.Teller,
            Scherm.Afspeellijsten => Afspeellijsten.Teller,
            Scherm.Duplicaten => Duplicaten.Teller,
            _ => ""
        };
    }

    async Task ControleerBronnen()
    {
        if (_bezigBeschikbaar || Bezig || !Geladen)
            return;
        _bezigBeschikbaar = true;
        try
        {
            var bronnen = _db.Bronnen();
            var perBron = new Dictionary<long, bool?>();
            var opnieuw = new List<long>();
            foreach (var bron in bronnen)
            {
                var nu = await Task.Run(() => Paden.MapAanwezig(bron.Path, 2500));
                if (nu is not bool bekend)
                    continue;
                perBron[bron.Id] = bekend;
                _db.ZetBeschikbaar(bron.Id, bekend);
                if (_laatste.TryGetValue(bron.Id, out var vorige) && vorige == false && bekend)
                    opnieuw.Add(bron.Id);
                _laatste[bron.Id] = bekend;
            }

            var veranderd = Staat.WerkBeschikbaarheidBij(perBron);
            if (veranderd)
            {
                HoesCache.Leeg();
                Speler.WerkHoesBij();
                PasZoek();
                Afspeellijsten.Ververs();
                Instellingen.Ververs();
            }

            if (opnieuw.Count > 0)
            {
                var n = await Task.Run(() => _db.HerstelHoezen());
                if (n > 0)
                {
                    HoesCache.Leeg();
                    await HerlaadAsync();
                    Speler.WerkHoesBij();
                }
            }

            foreach (var id in opnieuw)
            {
                if (!Bezig)
                    await InlezenLijst([id]);
            }
        }
        finally
        {
            _bezigBeschikbaar = false;
        }
    }

    void ZaaiBeschikbaarheid()
    {
        foreach (var bron in _db.Bronnen())
            _laatste[bron.Id] = bron.Available;
    }

    void Bewaar()
    {
        try
        {
            Voorkeuren.SlaOp(_db);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine("Voorkeuren opslaan mislukt: " + ex.Message);
        }
    }

    [RelayCommand]
    async Task KopieOpslaan()
    {
        if (Bezig)
        {
            await Dialogen.Toon("Bezig met inlezen", "Wacht tot de muziek in de database staat.");
            return;
        }

        var venster = Venster();
        if (venster is null)
            return;
        var bestand = await venster.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Kopie van de database opslaan",
            SuggestedFileName = "PowerDB-" + DateTime.Now.ToString("yyyy-MM-dd") + ".db",
            DefaultExtension = "db",
            FileTypeChoices = [new FilePickerFileType("Power DB") { Patterns = ["*.db"] }]
        });
        var pad = bestand?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(pad))
            return;

        try
        {
            await Task.Run(() => _db.KopieerNaar(pad));
            await Dialogen.Toon(
                "Kopie opgeslagen",
                "De database staat in " + pad + ". De muziekbestanden zijn niet meegekopieerd. Op de andere computer kies je Instellingen en daarna Database inlezen.");
        }
        catch (Exception ex)
        {
            await Dialogen.Toon("Kopiëren mislukt", ex.Message);
        }
    }

    [RelayCommand]
    async Task DatabaseInlezen()
    {
        if (Bezig)
        {
            await Dialogen.Toon("Bezig met inlezen", "Wacht tot de muziek in de database staat.");
            return;
        }

        var venster = Venster();
        if (venster is null)
            return;
        var bestanden = await venster.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Database van een andere computer",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Power DB") { Patterns = ["*.db"] },
                new FilePickerFileType("Alle bestanden") { Patterns = ["*"] }
            ]
        });
        var pad = bestanden.Count == 0 ? null : bestanden[0].TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(pad))
            return;

        IReadOnlyList<string> paden;
        try
        {
            paden = await Task.Run(() => LibraryDatabase.BronPaden(pad));
        }
        catch (Exception ex)
        {
            await Dialogen.Toon("Inlezen mislukt", ex.Message);
            return;
        }

        var keuze = await Dialogen.Verhuis(paden);
        if (keuze is null)
            return;
        var ok = await Dialogen.Bevestig(
            "Database overnemen",
            "De database op deze computer wordt vervangen door het gekozen bestand. Beoordelingen en afspeellijsten die alleen hier staan, gaan daarbij verloren.",
            "Overnemen");
        if (!ok)
            return;

        try
        {
            Speler.LeegWachtrijCommand.Execute(null);
            await Task.Run(() =>
            {
                _db.VervangBestand(pad);
                if (keuze.Oud.Length > 0 && keuze.Nieuw.Length > 0)
                {
                    _db.VervangVoorvoegsel(keuze.Oud, keuze.Nieuw);
                    _db.HerstelDuur();
                }
            });
            await HerlaadAsync();
            await Dialogen.Toon(
                "Database overgenomen",
                "Beoordelingen, afspeelbeurten en afspeellijsten komen uit het ingelezen bestand. De muziek zelf is niet verplaatst.");
        }
        catch (Exception ex)
        {
            await Dialogen.Toon("Inlezen mislukt", ex.Message);
        }
    }

    static Window? Venster() =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
}
