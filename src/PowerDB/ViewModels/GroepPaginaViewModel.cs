using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using PowerDB.Core;

namespace PowerDB.ViewModels;

public enum GroepSoort
{
    Albums,
    Artiesten,
    Genres,
    Mappen,
    Selecties,
    Duplicaten
}

public sealed class GroepRij
{
    public required string Soort { get; init; }
    public required string Sleutel { get; init; }
    public string Sleutel2 { get; init; } = "";
    public long BronId { get; init; }
    public required string Titel { get; init; }
    public required string Subtitel { get; init; }
    public required string Meta { get; init; }
    public required string Letter { get; init; }
    public string? HoesPad { get; init; }
    public long CoverId { get; init; }
    public bool HeeftSubtitel => Subtitel.Length > 0;
}

public partial class GroepPaginaViewModel : ObservableObject, ITrackScherm
{
    readonly BibliotheekStaat _staat;
    readonly GroepSoort _soort;
    string _zoek = "";
    string _kolom;
    bool _af;
    int _generatie;
    int _trackGeneratie;
    bool _onderdruk;

    public GroepPaginaViewModel(GroepSoort soort, BibliotheekStaat staat, ITrackActies acties, TabelOpslag tabel)
    {
        _soort = soort;
        _staat = staat;
        Acties = acties;
        Tabel = tabel;
        Rijen = new TrackVenster(staat, []);
        _kolom = soort switch
        {
            GroepSoort.Albums => "nummer",
            GroepSoort.Duplicaten or GroepSoort.Mappen => "locatie",
            GroepSoort.Selecties => "toegevoegd",
            _ => "standaard"
        };
        _af = soort == GroepSoort.Selecties;
        (_kolom, _af) = tabel.SorteerVan(SorteerSleutel, _kolom, _af);
        Kop = soort switch
        {
            GroepSoort.Albums => "Albums",
            GroepSoort.Artiesten => "Artiesten",
            GroepSoort.Genres => "Genres",
            GroepSoort.Mappen => "Mappen",
            GroepSoort.Selecties => "Selecties",
            _ => "Duplicaten"
        };
        Uitleg = soort switch
        {
            GroepSoort.Duplicaten => "Nummers met dezelfde artiest en titel. Power DB verwijdert geen bestanden.",
            GroepSoort.Selecties => "Vaste selecties uit de database. Niets wordt in de muziekbestanden geschreven.",
            _ => ""
        };
        LeegTekst = soort == GroepSoort.Duplicaten
            ? "Geen duplicaten gevonden."
            : "Nog niets om te tonen.";
    }

    public ITrackActies Acties { get; }
    public TabelOpslag Tabel { get; }
    public string SorteerSleutel => _soort.ToString();
    public bool IsRaster => _soort == GroepSoort.Albums;
    public bool IsLijst => !IsRaster;
    public bool KanSorteren => true;
    public TrackRij? GekozenRij { get; set; }
    public long SelecteerId { get; set; }
    public string Kop { get; }
    public string Uitleg { get; }
    public bool HeeftUitleg => Uitleg.Length > 0;
    public string LeegTekst { get; }
    public Action? NaTeller { get; set; }
    public bool HeeftSelectie => Geselecteerd is not null;
    public int RasterOverspanning => HeeftSelectie ? 1 : 2;
    public string SelectieTitel => Geselecteerd?.Titel ?? "";
    public string SelectieSubtitel => Geselecteerd?.Subtitel ?? "";
    public bool HeeftSelectieSubtitel => SelectieSubtitel.Length > 0;

    [ObservableProperty] public partial ObservableCollection<GroepRij> Groepen { get; set; } = [];
    [ObservableProperty] public partial GroepRij? Geselecteerd { get; set; }
    [ObservableProperty] public partial TrackVenster Rijen { get; set; }
    [ObservableProperty] public partial string Teller { get; set; } = "";
    [ObservableProperty] public partial bool Leeg { get; set; }

    partial void OnTellerChanged(string value) => NaTeller?.Invoke();

    public void ZetZoek(string zoek)
    {
        _zoek = zoek;
        Teller = string.IsNullOrWhiteSpace(zoek) ? "Laden…" : "Zoeken…";
        _trackGeneratie++;
        _ = LaadGroepen();
    }

    public void Ververs() => ZetZoek(_zoek);

    partial void OnGeselecteerdChanged(GroepRij? value)
    {
        OnPropertyChanged(nameof(HeeftSelectie));
        OnPropertyChanged(nameof(RasterOverspanning));
        OnPropertyChanged(nameof(SelectieTitel));
        OnPropertyChanged(nameof(SelectieSubtitel));
        OnPropertyChanged(nameof(HeeftSelectieSubtitel));
        if (_onderdruk)
            return;
        _ = LaadTracks();
    }

    public void LaatLos()
    {
        _generatie++;
        _trackGeneratie++;
        _onderdruk = true;
        Geselecteerd = null;
        _onderdruk = false;
        Groepen = [];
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
        _ = LaadTracks();
    }

    async Task LaadGroepen()
    {
        var gen = ++_generatie;
        var zoek = _zoek;
        GroepLading lading;
        try
        {
            lading = await Task.Run(() => Laad(zoek));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine("Groepen laden mislukt: " + ex.Message);
            await Dispatcher.UIThread.InvokeAsync(() => (Acties as MainViewModel)?.EersteSchermKlaar());
            return;
        }

        if (gen != _generatie)
            return;
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (gen != _generatie)
                return;
            var vorige = Geselecteerd;
            var rijen = lading.Groepen.Select(NaarRij).ToList();
            Groepen = new ObservableCollection<GroepRij>(rijen);
            Leeg = !lading.IndexBezig && Groepen.Count == 0;
            Teller = lading.IndexBezig
                ? "Zoekindex wordt bijgewerkt…"
                : TellerVan(lading.Totaal, Groepen.Count);
            _onderdruk = true;
            Geselecteerd = Groepen.FirstOrDefault(g => Zelfde(g, vorige)) ?? Groepen.FirstOrDefault();
            _onderdruk = false;
            _ = LaadTracks();
            (Acties as MainViewModel)?.EersteSchermKlaar();
        });
    }

    GroepLading Laad(string zoek) => _soort switch
    {
        GroepSoort.Albums => _staat.Db.ZoekAlbums(zoek),
        GroepSoort.Artiesten => _staat.Db.ZoekArtiesten(zoek),
        GroepSoort.Genres => _staat.Db.ZoekGenres(zoek),
        GroepSoort.Mappen => _staat.Db.ZoekMappen(zoek),
        GroepSoort.Selecties => _staat.Db.ZoekSelecties(zoek),
        _ => _staat.Db.ZoekDuplicaten(zoek)
    };

    async Task LaadTracks()
    {
        var gen = ++_trackGeneratie;
        var groep = Geselecteerd;
        if (groep is null)
        {
            Rijen = new TrackVenster(_staat, []);
            return;
        }

        var zoek = _zoek;
        var alles = string.IsNullOrWhiteSpace(zoek) || Zoeker.Past(zoek, groep.Titel, groep.Subtitel);
        var kolom = _kolom;
        var af = _af;
        long[] ids;
        try
        {
            ids = await Task.Run(() => _staat.Db.IdsVan(groep.Soort, groep.Sleutel, groep.Sleutel2, groep.BronId, zoek, alles, kolom, af));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine("Nummers van groep laden mislukt: " + ex.Message);
            return;
        }

        if (gen != _trackGeneratie)
            return;
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (gen != _trackGeneratie)
                return;
            Rijen = new TrackVenster(_staat, ids);
        });
    }

    GroepRij NaarRij(GroepInfo info)
    {
        var subtitel = info.Soort == "artiest"
            ? Nl.Aantal(info.Extra, "album", "albums")
            : info.Subtitel;
        var meta = info.Soort switch
        {
            "duplicaat" => Nl.Aantal(info.Aantal, "exemplaar", "exemplaren"),
            "selectie" => Nl.Aantal(info.Aantal, "nummer", "nummers"),
            _ => Nl.Aantal(info.Aantal, "nummer", "nummers") + " · " + Nl.Duur((int)Math.Min(int.MaxValue, info.DuurMs))
        };
        return new GroepRij
        {
            Soort = info.Soort,
            Sleutel = info.Sleutel,
            Sleutel2 = info.Sleutel2,
            BronId = info.BronId,
            Titel = info.Titel,
            Subtitel = subtitel,
            Meta = meta,
            Letter = LetterVan(info.Titel),
            HoesPad = info.Pad,
            CoverId = info.CoverId
        };
    }

    string TellerVan(int totaal, int zichtbaar)
    {
        if (zichtbaar == 0)
            return "";
        var (enkel, meer) = _soort switch
        {
            GroepSoort.Albums => ("album", "albums"),
            GroepSoort.Artiesten => ("artiest", "artiesten"),
            GroepSoort.Genres => ("genre", "genres"),
            GroepSoort.Mappen => ("map", "mappen"),
            GroepSoort.Selecties => ("selectie", "selecties"),
            _ => ("groep", "groepen")
        };
        return zichtbaar < totaal
            ? $"{Nl.Getal(zichtbaar)} van {Nl.Getal(totaal)} {meer}. Verfijn de zoekopdracht."
            : Nl.Aantal(zichtbaar, enkel, meer);
    }

    static bool Zelfde(GroepRij groep, GroepRij? vorige) =>
        vorige is not null
        && groep.Soort == vorige.Soort
        && groep.Sleutel == vorige.Sleutel
        && groep.Sleutel2 == vorige.Sleutel2
        && groep.BronId == vorige.BronId;

    static string LetterVan(string tekst)
    {
        var schoon = tekst.Trim();
        return schoon.Length == 0 ? "?" : schoon[..1].ToUpper(Nl.Cultuur);
    }
}
