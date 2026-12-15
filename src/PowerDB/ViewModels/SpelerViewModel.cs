using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PowerDB.Core;
using PowerDB.Services;
using PowerDB.Views;

namespace PowerDB.ViewModels;

public sealed class PresetKeuze
{
    public PresetKeuze(int index, string naam)
    {
        Index = index;
        Naam = naam;
    }

    public int Index { get; }
    public string Naam { get; }
    public override string ToString() => Naam;
}

public partial class BandRij : ObservableObject
{
    readonly Action _veranderd;
    bool _stil = true;

    public BandRij(string label, double waarde, Action veranderd)
    {
        Label = label;
        _veranderd = veranderd;
        Waarde = waarde;
        _stil = false;
    }

    public string Label { get; }
    [ObservableProperty] public partial double Waarde { get; set; }

    partial void OnWaardeChanged(double value)
    {
        if (!_stil)
            _veranderd();
    }
}

public partial class SpelerViewModel : ObservableObject
{
    static readonly Dictionary<string, string> PresetNl = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Flat"] = "Plat",
        ["Classical"] = "Klassiek",
        ["Club"] = "Club",
        ["Dance"] = "Dance",
        ["Full bass"] = "Volle bastonen",
        ["Full bass and treble"] = "Bas en hoog",
        ["Full treble"] = "Volle hoge tonen",
        ["Headphones"] = "Koptelefoon",
        ["Large hall"] = "Grote zaal",
        ["Live"] = "Live",
        ["Party"] = "Feest",
        ["Pop"] = "Pop",
        ["Reggae"] = "Reggae",
        ["Rock"] = "Rock",
        ["Ska"] = "Ska",
        ["Soft"] = "Zacht",
        ["Soft rock"] = "Softrock",
        ["Techno"] = "Techno"
    };

    readonly LibVlcAfspeler _engine;
    readonly BibliotheekStaat _staat;
    readonly LibraryDatabase _db;
    readonly Voorkeuren _voorkeuren;
    readonly Action _bewaar;
    readonly PlayQueue _wachtrij = new();
    readonly DispatcherTimer _timer;
    bool _klaar;
    bool _onderdruk = true;
    bool _wissel;
    bool _alert;

    public SpelerViewModel(
        LibVlcAfspeler engine,
        BibliotheekStaat staat,
        LibraryDatabase db,
        Voorkeuren voorkeuren,
        Action bewaar)
    {
        _engine = engine;
        _staat = staat;
        _db = db;
        _voorkeuren = voorkeuren;
        _bewaar = bewaar;
        Volume = voorkeuren.Volume;
        _engine.ZetGelijkVolume(voorkeuren.GelijkVolume);
        Willekeurig = voorkeuren.Willekeurig;
        Herhalen = voorkeuren.Herhalen;
        _wachtrij.SetShuffle(Willekeurig);
        _wachtrij.Repeat = NaarRepeat(Herhalen);
        _engine.ZetVolume(Volume);
        if (!engine.Beschikbaar && engine.Fout.Length > 0)
            System.Diagnostics.Trace.WriteLine(engine.Fout);
        MotorFout = engine.Beschikbaar ? "" : "Afspelen is op deze computer niet beschikbaar.";
        BouwEqualizer();
        _klaar = true;
        _onderdruk = false;
        LaadEqualizer();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _timer.Tick += (_, _) => Hartslag();
        _timer.Start();
    }

    public void ZetGelijkVolume(bool aan)
    {
        var tijd = _engine.Tijd;
        var pad = Huidig?.Pad;
        var speelde = Speelt && !string.IsNullOrWhiteSpace(pad);
        _engine.ZetGelijkVolume(aan);
        if (!speelde || pad is null)
            return;
        try
        {
            _engine.SpeelBestand(pad);
            if (tijd > 0)
                _engine.Zoek(tijd);
            _engine.ZetVolume(Volume);
            _engine.ZetDempen(Gedempt);
            PasEqualizer();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine("Gelijk volume wisselen mislukt: " + ex.Message);
        }
    }

    public ObservableCollection<WachtrijRegel> Wachtrij { get; } = [];
    public ObservableCollection<BandRij> Banden { get; } = [];
    public ObservableCollection<PresetKeuze> Presets { get; } = [];

    [ObservableProperty] public partial TrackRij? Huidig { get; set; }
    [ObservableProperty] public partial bool Speelt { get; set; }
    [ObservableProperty] public partial bool Gedempt { get; set; }
    [ObservableProperty] public partial bool Willekeurig { get; set; }
    [ObservableProperty] public partial bool ToonWachtrij { get; set; }
    [ObservableProperty] public partial bool Sleept { get; set; }
    [ObservableProperty] public partial int Volume { get; set; } = 80;
    [ObservableProperty] public partial double PositieMs { get; set; }
    [ObservableProperty] public partial double DuurMs { get; set; }
    [ObservableProperty] public partial string Herhalen { get; set; } = "uit";
    [ObservableProperty] public partial string Melding { get; set; } = "";
    [ObservableProperty] public partial string MotorFout { get; set; } = "";
    [ObservableProperty] public partial double Preamp { get; set; }
    [ObservableProperty] public partial PresetKeuze? GekozenPreset { get; set; }

    public bool EqBeschikbaar => _engine.Beschikbaar && Banden.Count > 0;
    public bool WachtrijLeeg => Wachtrij.Count == 0;
    public bool HeeftMelding => Melding.Length > 0;
    public double DuurSlider => Math.Max(DuurMs, 1);
    public string PositieTekst => Nl.Duur((int)PositieMs);
    public string DuurTekst => Nl.Duur((int)DuurMs);
    public string Titel => string.IsNullOrWhiteSpace(Huidig?.Titel) ? "Geen nummer" : Huidig.Titel;
    public string Letter => string.IsNullOrWhiteSpace(Huidig?.Titel) ? "P" : Huidig.Titel.Trim()[..1].ToUpper(Nl.Cultuur);
    public long HoesId => Huidig?.CoverId ?? 0;
    public string? HoesPad => Huidig is { Beschikbaar: true } ? Huidig.Pad : null;

    public string Subtitel
    {
        get
        {
            if (Huidig is null)
                return MotorFout.Length > 0 ? MotorFout : "Kies een nummer in de database";
            return string.Join(" · ", new[] { Huidig.Artiest, Huidig.Album, Huidig.JaarTekst, Huidig.Techniek }
                .Where(deel => !string.IsNullOrWhiteSpace(deel)));
        }
    }

    public string HerhaalTekst => Herhalen switch
    {
        "een" => "Nummer herhalen",
        "alles" => "Alles herhalen",
        _ => "Niet herhalen"
    };

    public string HerhaalTeken => Herhalen switch
    {
        "een" => "1×",
        "alles" => "alle",
        _ => "uit"
    };

    public string VensterTitel => Huidig is null
        ? "Power DB"
        : $"{Huidig.Titel} · {Huidig.Artiest} · Power DB";

    public int Beoordeling
    {
        get => Huidig?.Beoordeling ?? 0;
        set
        {
            if (Huidig is not null)
                Huidig.Beoordeling = value;
        }
    }

    public bool Herhaalt => Herhalen != "uit";

    partial void OnVolumeChanged(int value)
    {
        _engine.ZetVolume(value);
        if (!_klaar)
            return;
        _voorkeuren.Volume = Math.Clamp(value, 0, 100);
        _bewaar();
    }

    partial void OnGedemptChanged(bool value) => _engine.ZetDempen(value);

    partial void OnMeldingChanged(string value) => OnPropertyChanged(nameof(HeeftMelding));

    partial void OnPositieMsChanged(double value) => OnPropertyChanged(nameof(PositieTekst));

    partial void OnDuurMsChanged(double value)
    {
        OnPropertyChanged(nameof(DuurTekst));
        OnPropertyChanged(nameof(DuurSlider));
    }

    partial void OnHerhalenChanged(string value)
    {
        OnPropertyChanged(nameof(HerhaalTekst));
        OnPropertyChanged(nameof(HerhaalTeken));
        OnPropertyChanged(nameof(Herhaalt));
    }

    partial void OnHuidigChanged(TrackRij? value) => MeldWeergave();

    partial void OnPreampChanged(double value)
    {
        if (_onderdruk)
            return;
        KiesEigen();
        PasEqualizer();
    }

    partial void OnGekozenPresetChanged(PresetKeuze? value)
    {
        if (_onderdruk || value is null || value.Index == -2)
            return;
        var gelezen = _engine.LeesPreset(value.Index);
        _onderdruk = true;
        Preamp = gelezen.Preamp;
        for (var i = 0; i < Banden.Count && i < gelezen.Banden.Length; i++)
            Banden[i].Waarde = gelezen.Banden[i];
        _onderdruk = false;
        PasEqualizer();
        BewaarEqualizer(value.Naam);
    }

    public async Task Afspelen(IReadOnlyList<long> ids, TrackRij start)
    {
        var index = 0;
        for (var i = 0; i < ids.Count; i++)
        {
            if (ids[i] == start.Id)
            {
                index = i;
                break;
            }
        }

        _wachtrij.Play(ids, index);
        if (start.BronOnline == false)
        {
            ToonZonderGeluid(start);
            BouwWachtrij();
            await MeldSchijf(start);
            return;
        }

        await GaNaar(_wachtrij.Current, tellen: true, alert: true);
        BouwWachtrij();
    }

    public void NaarWachtrij(IReadOnlyList<TrackRij> gekozen)
    {
        _wachtrij.Enqueue(gekozen.Select(r => r.Id).ToList());
        BouwWachtrij();
        ToonWachtrij = true;
    }

    public void AlsVolgende(IReadOnlyList<TrackRij> gekozen)
    {
        _wachtrij.EnqueueNext(gekozen.Select(r => r.Id).ToList());
        BouwWachtrij();
        ToonWachtrij = true;
    }

    public async Task SpringNaar(int index)
    {
        await GaNaar(_wachtrij.Jump(index), tellen: true, alert: true);
        BouwWachtrij();
    }

    public void HaalWeg(int index)
    {
        var huidige = _wachtrij.Index == index;
        var id = _wachtrij.RemoveAt(index);
        if (_wachtrij.Count == 0)
            Stoppen();
        else if (huidige)
            _ = GaNaar(id, tellen: true, alert: true);
        BouwWachtrij();
    }

    public void WerkHoesBij()
    {
        OnPropertyChanged(nameof(HoesId));
        OnPropertyChanged(nameof(HoesPad));
    }

    public void NaGegevens(long id)
    {
        if (Huidig?.Id == id)
            MeldWeergave();
        if (_wachtrij.Ids.Contains(id))
            BouwWachtrij();
    }

    [RelayCommand]
    async Task WisselAfspelen()
    {
        if (Huidig is null)
        {
            await GaNaar(_wachtrij.StartOrResume(), tellen: true, alert: true);
            BouwWachtrij();
            return;
        }

        if (!Huidig.Beschikbaar)
        {
            await GaNaar(Huidig.Id, tellen: false, alert: true);
            return;
        }

        if (!_engine.Speelt && _engine.Lengte > 0 && _engine.Tijd >= _engine.Lengte - 500)
            _engine.Zoek(0);
        _engine.Wissel();
        Speelt = _engine.Speelt;
        OnPropertyChanged(nameof(VensterTitel));
    }

    [RelayCommand]
    async Task Volgende() => await GaVooruit(vanGebruiker: true);

    [RelayCommand]
    async Task Vorige()
    {
        if (PositieMs > 3000)
        {
            _engine.Zoek(0);
            PositieMs = 0;
            if (!Speelt)
                _engine.Wissel();
            Speelt = _engine.Speelt;
            return;
        }

        await GaNaar(_wachtrij.Previous(), tellen: true, alert: true);
        BouwWachtrij();
    }

    [RelayCommand]
    void Stoppen()
    {
        _engine.Stop();
        Speelt = false;
        PositieMs = 0;
    }

    [RelayCommand]
    void WisselWillekeurig()
    {
        Willekeurig = !Willekeurig;
        _wachtrij.SetShuffle(Willekeurig);
        _voorkeuren.Willekeurig = Willekeurig;
        _bewaar();
        BouwWachtrij();
    }

    [RelayCommand]
    void CyclusHerhalen()
    {
        Herhalen = Herhalen switch
        {
            "uit" => "een",
            "een" => "alles",
            _ => "uit"
        };
        _wachtrij.Repeat = NaarRepeat(Herhalen);
        _voorkeuren.Herhalen = Herhalen;
        _bewaar();
    }

    [RelayCommand]
    void WisselDempen() => Gedempt = !Gedempt;

    [RelayCommand]
    void WisselWachtrij() => ToonWachtrij = !ToonWachtrij;

    [RelayCommand]
    void LeegWachtrij()
    {
        _wachtrij.Clear();
        Stoppen();
        Huidig = null;
        BouwWachtrij();
    }

    public void BeginZoeken() => Sleept = true;

    public void TijdensZoeken(double ms)
    {
        if (Sleept)
            PositieMs = ms;
    }

    public void EindeZoeken(double ms)
    {
        Sleept = false;
        _engine.Zoek((long)ms);
        PositieMs = ms;
    }

    public void Sluit() => _timer.Stop();

    void Hartslag()
    {
        if (_wissel)
            return;
        if (_engine.PakFout())
        {
            Melding = "Dit bestand kon niet worden afgespeeld.";
            _ = GaVooruit(vanGebruiker: true);
            return;
        }

        if (_engine.PakEinde())
        {
            _ = GaVooruit(vanGebruiker: false);
            return;
        }

        var speelt = _engine.Speelt;
        if (speelt != Speelt)
        {
            Speelt = speelt;
            OnPropertyChanged(nameof(VensterTitel));
        }

        if (!Sleept)
        {
            if (Huidig is { Beschikbaar: false })
            {
                PositieMs = 0;
                DuurMs = Huidig.DuurMs;
            }
            else
            {
                PositieMs = _engine.Tijd;
                var lengte = _engine.Lengte;
                DuurMs = lengte > 0 ? lengte : Huidig?.DuurMs ?? 0;
            }
        }
    }

    async Task GaVooruit(bool vanGebruiker)
    {
        if (_wissel)
            return;
        _wissel = true;
        try
        {
            for (var poging = 0; poging < 40; poging++)
            {
                var id = _wachtrij.Advance(vanGebruiker || poging > 0);
                if (id is null)
                {
                    Stoppen();
                    BouwWachtrij();
                    return;
                }

                var uitkomst = await GaNaar(id, tellen: true, alert: poging == 0);
                if (uitkomst == SpeelUitkomst.Ok)
                {
                    BouwWachtrij();
                    return;
                }

                if (uitkomst == SpeelUitkomst.Schijf)
                {
                    Stoppen();
                    BouwWachtrij();
                    return;
                }
            }

            Stoppen();
        }
        finally
        {
            _wissel = false;
        }
    }

    async Task<SpeelUitkomst> GaNaar(long? id, bool tellen, bool alert)
    {
        if (id is null)
            return SpeelUitkomst.Geen;
        var rij = _staat.Zoek(id.Value);
        if (rij is null)
            return SpeelUitkomst.Geen;
        if (rij.BronOnline == false)
        {
            ToonZonderGeluid(rij);
            return await MeldSchijfUitkomst(rij, alert);
        }

        var bestaat = await Task.Run(() => Paden.BestandAanwezig(rij.Pad, 2500));
        if (bestaat != true)
        {
            if (bestaat == false)
                _staat.ZetOntbreekt(rij.Id, true);
            ToonZonderGeluid(rij);
            if (SchijfWeg(rij) || bestaat is null)
                return await MeldSchijfUitkomst(rij, alert);
            Melding = $"Dit bestand staat niet meer op {SchijfWeergave(rij)}.";
            return SpeelUitkomst.Bestand;
        }

        if (!_engine.Beschikbaar)
        {
            Melding = MotorFout;
            return SpeelUitkomst.Motor;
        }

        try
        {
            _engine.SpeelBestand(rij.Pad);
            _engine.ZetVolume(Volume);
            _engine.ZetDempen(Gedempt);
            PasEqualizer();
        }
        catch (Exception ex)
        {
            Melding = "Afspelen lukt niet. " + ex.Message;
            return SpeelUitkomst.Motor;
        }

        if (Huidig is not null)
            Huidig.PropertyChanged -= OpTrack;
        Huidig = rij;
        Huidig.PropertyChanged += OpTrack;
        if (tellen)
        {
            var gespeeld = rij.Id;
            var wanneer = DateTime.UtcNow;
            _staat.Schrijf(() => _db.NoteerAfspeel(gespeeld, wanneer));
            _staat.Noteer(rij.Id, rij.Afspeelbeurten + 1, wanneer);
        }

        Melding = "";
        Speelt = true;
        return SpeelUitkomst.Ok;
    }

    void ToonZonderGeluid(TrackRij rij)
    {
        _engine.Stop();
        if (!ReferenceEquals(Huidig, rij))
        {
            if (Huidig is not null)
                Huidig.PropertyChanged -= OpTrack;
            Huidig = rij;
            Huidig.PropertyChanged += OpTrack;
        }

        Speelt = false;
        PositieMs = 0;
        DuurMs = rij.DuurMs;
        MeldWeergave();
    }

    async Task<SpeelUitkomst> MeldSchijfUitkomst(TrackRij rij, bool alert)
    {
        if (alert)
            await MeldSchijf(rij);
        else
            Melding = Schijven.Ontbreekt(rij.Titel, rij.SchijfNaam, rij.SchijfWortel);
        return SpeelUitkomst.Schijf;
    }

    async Task MeldSchijf(TrackRij rij)
    {
        var tekst = Schijven.Ontbreekt(rij.Titel, rij.SchijfNaam, rij.SchijfWortel);
        Melding = tekst;
        if (_alert)
            return;
        _alert = true;
        try
        {
            await Dialogen.Toon("Schijf niet aangesloten", tekst);
        }
        finally
        {
            _alert = false;
        }
    }

    static bool SchijfWeg(TrackRij rij)
    {
        var wortel = string.IsNullOrWhiteSpace(rij.SchijfWortel) ? rij.Pad : rij.SchijfWortel;
        return Paden.MapAanwezig(wortel, 2000) == false;
    }

    static string SchijfWeergave(TrackRij rij)
    {
        if (!string.IsNullOrWhiteSpace(rij.SchijfNaam) && !string.IsNullOrWhiteSpace(rij.SchijfWortel)
            && !string.Equals(rij.SchijfNaam, rij.SchijfWortel, StringComparison.OrdinalIgnoreCase))
            return $"{rij.SchijfNaam} ({rij.SchijfWortel})";
        if (!string.IsNullOrWhiteSpace(rij.SchijfNaam))
            return rij.SchijfNaam;
        return string.IsNullOrWhiteSpace(rij.SchijfWortel) ? rij.BronLabel : rij.SchijfWortel;
    }

    void OpTrack(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TrackRij.Beschikbaar) && Huidig is { Beschikbaar: false } rij)
        {
            Stoppen();
            if (rij.BronOnline == false)
                _ = MeldSchijf(rij);
            else
                Melding = $"„{rij.Titel}” is niet meer bereikbaar op {SchijfWeergave(rij)}.";
        }

        if (e.PropertyName is nameof(TrackRij.Beschikbaar) or nameof(TrackRij.Beoordeling))
            MeldWeergave();
    }

    void BouwWachtrij()
    {
        Wachtrij.Clear();
        var totaal = _wachtrij.Ids.Count;
        if (totaal == 0)
        {
            OnPropertyChanged(nameof(WachtrijLeeg));
            return;
        }

        const int venster = 240;
        var huidig = _wachtrij.Index < 0 ? 0 : _wachtrij.Index;
        var start = Math.Max(0, huidig - 40);
        var eind = Math.Min(totaal, start + venster);
        start = Math.Max(0, eind - venster);
        for (var i = start; i < eind; i++)
        {
            var rij = _staat.Zoek(_wachtrij.Ids[i]);
            Wachtrij.Add(new WachtrijRegel
            {
                Index = i,
                Regel = rij is null ? "Onbekend nummer" : $"{rij.Titel} · {rij.Artiest}",
                Duur = rij is null ? "" : rij.DuurTekst,
                IsHuidig = i == _wachtrij.Index
            });
        }

        OnPropertyChanged(nameof(WachtrijLeeg));
    }

    void MeldWeergave()
    {
        OnPropertyChanged(nameof(Titel));
        OnPropertyChanged(nameof(Subtitel));
        OnPropertyChanged(nameof(Letter));
        OnPropertyChanged(nameof(HoesId));
        OnPropertyChanged(nameof(HoesPad));
        OnPropertyChanged(nameof(Beoordeling));
        OnPropertyChanged(nameof(VensterTitel));
    }

    void BouwEqualizer()
    {
        if (!_engine.Beschikbaar)
            return;
        var frequenties = _engine.Frequenties();
        foreach (var hz in frequenties)
            Banden.Add(new BandRij(LabelVan(hz), 0, BandVeranderd));
        Presets.Add(new PresetKeuze(-1, "Plat"));
        foreach (var (index, naam) in _engine.Presets())
            Presets.Add(new PresetKeuze(index, PresetNl.TryGetValue(naam, out var nl) ? nl : naam));
        Presets.Add(new PresetKeuze(-2, "Eigen"));
    }

    void LaadEqualizer()
    {
        if (Banden.Count == 0)
            return;
        var opgeslagen = Toonregeling.UitJson(_voorkeuren.EqualizerJson);
        if (opgeslagen.Preset == "Eigen")
        {
            _onderdruk = true;
            Preamp = opgeslagen.Preamp;
            for (var i = 0; i < Banden.Count && i < opgeslagen.Banden.Length; i++)
                Banden[i].Waarde = opgeslagen.Banden[i];
            GekozenPreset = Presets.FirstOrDefault(p => p.Index == -2);
            _onderdruk = false;
            PasEqualizer();
            return;
        }

        GekozenPreset = Presets.FirstOrDefault(p => p.Naam == opgeslagen.Preset) ?? Presets.FirstOrDefault();
    }

    void BandVeranderd()
    {
        if (_onderdruk)
            return;
        KiesEigen();
        PasEqualizer();
    }

    void KiesEigen()
    {
        var eigen = Presets.FirstOrDefault(p => p.Index == -2);
        if (eigen is null || GekozenPreset == eigen)
            return;
        _onderdruk = true;
        GekozenPreset = eigen;
        _onderdruk = false;
    }

    void PasEqualizer()
    {
        if (!_engine.Beschikbaar || _onderdruk)
            return;
        _engine.ZetEqualizer((float)Preamp, Banden.Select(b => (float)b.Waarde).ToArray());
        BewaarEqualizer(GekozenPreset?.Naam ?? "Plat");
    }

    void BewaarEqualizer(string preset)
    {
        if (!_klaar)
            return;
        var toon = new Toonregeling
        {
            Preset = preset,
            Preamp = (float)Preamp,
            Banden = Banden.Select(b => (float)b.Waarde).ToArray()
        };
        _voorkeuren.EqualizerJson = toon.NaarJson();
        _bewaar();
    }

    static string LabelVan(float hz) =>
        hz >= 1000
            ? (hz / 1000d).ToString("0.#", Nl.Cultuur) + "k"
            : ((int)hz).ToString(Nl.Cultuur);

    static RepeatMode NaarRepeat(string waarde) => waarde switch
    {
        "een" => RepeatMode.One,
        "alles" => RepeatMode.All,
        _ => RepeatMode.Off
    };
}

enum SpeelUitkomst
{
    Geen,
    Ok,
    Schijf,
    Bestand,
    Motor
}

public sealed class WachtrijRegel
{
    public int Index { get; init; }
    public required string Regel { get; init; }
    public required string Duur { get; init; }
    public bool IsHuidig { get; init; }
}
