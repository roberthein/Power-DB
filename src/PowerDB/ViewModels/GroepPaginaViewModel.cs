using System.Collections.ObjectModel;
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
    public required string Sleutel { get; init; }
    public required string Titel { get; init; }
    public required string Subtitel { get; init; }
    public required string Meta { get; init; }
    public required string Letter { get; init; }
    public string? HoesPad { get; init; }
    public long CoverId { get; init; }
    public required long[] Ids { get; init; }
    public bool HeeftSubtitel => Subtitel.Length > 0;
}

public partial class GroepPaginaViewModel : ObservableObject, ITrackScherm
{
    readonly BibliotheekStaat _staat;
    readonly GroepSoort _soort;
    string _zoek = "";
    string _kolom;
    bool _af;

    public GroepPaginaViewModel(GroepSoort soort, BibliotheekStaat staat, ITrackActies acties, TabelOpslag tabel)
    {
        _soort = soort;
        _staat = staat;
        Acties = acties;
        Tabel = tabel;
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

    [ObservableProperty] public partial ObservableCollection<GroepRij> Groepen { get; set; } = [];
    [ObservableProperty] public partial GroepRij? Geselecteerd { get; set; }
    [ObservableProperty] public partial ObservableCollection<TrackRij> Rijen { get; set; } = [];
    [ObservableProperty] public partial string Teller { get; set; } = "";
    [ObservableProperty] public partial bool Leeg { get; set; } = true;

    public void ZetZoek(string zoek)
    {
        _zoek = zoek;
        Ververs();
    }

    public void Ververs()
    {
        var alles = _staat.Nummers;
        var gemaakt = Bouw(alles);
        var zichtbaar = new List<GroepRij>();
        foreach (var groep in gemaakt)
        {
            if (string.IsNullOrWhiteSpace(_zoek) || GroepZichtbaar(groep))
                zichtbaar.Add(groep);
        }

        var sleutel = Geselecteerd?.Sleutel;
        Groepen = new ObservableCollection<GroepRij>(zichtbaar);
        Leeg = Groepen.Count == 0;
        Teller = Leeg
            ? ""
            : _soort == GroepSoort.Selecties
                ? Nl.Aantal(Groepen.Count, "selectie", "selecties")
                : Nl.Aantal(Groepen.Count, "groep", "groepen");
        Geselecteerd = Groepen.FirstOrDefault(g => g.Sleutel == sleutel) ?? Groepen.FirstOrDefault();
        VulTracks();
    }

    partial void OnGeselecteerdChanged(GroepRij? value) => VulTracks();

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
        VulTracks();
    }

    void VulTracks()
    {
        if (Geselecteerd is null)
        {
            Rijen = [];
            return;
        }

        var leden = new List<TrackRij>();
        foreach (var id in Geselecteerd.Ids)
        {
            var rij = _staat.Zoek(id);
            if (rij is null)
                continue;
            if (string.IsNullOrWhiteSpace(_zoek) || Zoeker.Past(_zoek, Geselecteerd.Titel, Geselecteerd.Subtitel) || rij.PastBij(_zoek))
                leden.Add(rij);
        }

        Rijen = new ObservableCollection<TrackRij>(RijSorter.Sorteer(leden, _kolom, _af));
    }

    bool GroepZichtbaar(GroepRij groep)
    {
        if (Zoeker.Past(_zoek, groep.Titel, groep.Subtitel))
            return true;
        foreach (var id in groep.Ids)
        {
            var rij = _staat.Zoek(id);
            if (rij is not null && rij.PastBij(_zoek))
                return true;
        }

        return false;
    }

    List<GroepRij> Bouw(IReadOnlyList<TrackRij> alles) => _soort switch
    {
        GroepSoort.Albums => Groepeer(alles, t => (Nl.Vouw(t.AlbumArtiest), Nl.Vouw(t.Album)), t => t.Album, t => t.AlbumArtiest, true)
            .OrderBy(g => g.Subtitel, Nl.Vergelijk).ThenBy(g => g.Titel, Nl.Vergelijk).ToList(),
        GroepSoort.Artiesten => Groepeer(alles, t => (Nl.Vouw(t.Artiest), ""), t => t.Artiest, t => AlbumsVan(t.Artiest, alles), false),
        GroepSoort.Genres => Groepeer(alles, t => (Nl.Vouw(string.IsNullOrWhiteSpace(t.Genre) ? "Zonder genre" : t.Genre), ""), t => string.IsNullOrWhiteSpace(t.Genre) ? "Zonder genre" : t.Genre, _ => "", false),
        GroepSoort.Mappen => Groepeer(alles, t => (t.Map, t.BronId.ToString()), t => PadNaam(t.Map), t => t.Map, false),
        GroepSoort.Selecties => Selecties(alles),
        _ => Duplicaten(alles)
    };

    List<GroepRij> Selecties(IReadOnlyList<TrackRij> alles)
    {
        var grens = DateTime.UtcNow.AddDays(-90);
        var lijst = new List<GroepRij>
        {
            Selectie("vijf", "Vijf sterren", "Beoordeling 5", alles.Where(t => t.Beoordeling == 5)),
            Selectie("nooit", "Nooit afgespeeld", "Nog geen afspeelbeurt", alles.Where(t => t.Afspeelbeurten == 0)),
            Selectie("recent", "Onlangs toegevoegd", "De laatste 90 dagen", alles.Where(t => t.Toegevoegd >= grens)),
            Selectie("schijf", "Op deze schijf", "Nu bereikbaar", alles.Where(t => t.Beschikbaar)),
            Selectie("mist", "Ontbrekend", "Niet bereikbaar", alles.Where(t => !t.Beschikbaar))
        };
        foreach (var groep in alles.GroupBy(t => string.IsNullOrWhiteSpace(t.SchijfNaam) ? t.BronLabel : t.SchijfNaam)
                     .OrderBy(g => g.Key, Nl.Vergelijk))
        {
            var online = groep.Any(t => t.BronOnline == true);
            lijst.Add(Selectie(
                "disk:" + groep.Key,
                groep.Key,
                online ? "Aangesloten" : "Niet aangesloten",
                groep));
        }

        return lijst;
    }

    GroepRij Selectie(string sleutel, string titel, string sub, IEnumerable<TrackRij> leden)
    {
        var ids = leden.Select(t => t.Id).ToArray();
        return new GroepRij
        {
            Sleutel = sleutel,
            Titel = titel,
            Subtitel = sub,
            Meta = Nl.Aantal(ids.Length, "nummer", "nummers"),
            Letter = LetterVan(titel),
            Ids = ids
        };
    }

    static string AlbumsVan(string artiest, IReadOnlyList<TrackRij> alles)
    {
        var sleutel = Nl.Vouw(artiest);
        var aantal = alles.Where(t => Nl.Vouw(t.Artiest) == sleutel).Select(t => Nl.Vouw(t.Album)).Distinct().Count();
        return Nl.Aantal(aantal, "album", "albums");
    }

    List<GroepRij> Groepeer(
        IReadOnlyList<TrackRij> alles,
        Func<TrackRij, (string, string)> sleutel,
        Func<TrackRij, string> titel,
        Func<TrackRij, string> sub,
        bool hoes)
    {
        return alles
            .GroupBy(sleutel)
            .Select(g =>
            {
                var eerste = g.First();
                var duur = g.Sum(t => (long)t.DuurMs);
                return new GroepRij
                {
                    Sleutel = g.Key.Item1 + "|" + g.Key.Item2,
                    Titel = titel(eerste),
                    Subtitel = sub(eerste),
                    Meta = Nl.Aantal(g.Count(), "nummer", "nummers") + " · " + Nl.Duur((int)Math.Min(int.MaxValue, duur)),
                    Letter = LetterVan(titel(eerste)),
                    HoesPad = hoes ? g.FirstOrDefault(t => t.Beschikbaar)?.Pad : null,
                    CoverId = hoes ? g.Select(t => t.CoverId).FirstOrDefault(id => id > 0) : 0,
                    Ids = g.Select(t => t.Id).ToArray()
                };
            })
            .OrderBy(g => g.Titel, Nl.Vergelijk)
            .ThenBy(g => g.Subtitel, Nl.Vergelijk)
            .ToList();
    }

    List<GroepRij> Duplicaten(IReadOnlyList<TrackRij> alles)
    {
        return DuplicateFinder.Find(alles, t => t.Artiest, t => t.Titel)
            .Select(g => new GroepRij
            {
                Sleutel = Nl.Vouw(g.Artiest) + "|" + Nl.Vouw(g.Titel),
                Titel = g.Titel,
                Subtitel = g.Artiest,
                Meta = Nl.Aantal(g.Items.Count, "exemplaar", "exemplaren"),
                Letter = LetterVan(g.Titel),
                HoesPad = g.Items.FirstOrDefault(t => t.Beschikbaar)?.Pad,
                CoverId = g.Items.Select(t => t.CoverId).FirstOrDefault(id => id > 0),
                Ids = g.Items.Select(t => t.Id).ToArray()
            })
            .ToList();
    }

    static string PadNaam(string pad)
    {
        var naam = Path.GetFileName(pad.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return string.IsNullOrEmpty(naam) ? pad : naam;
    }

    static string LetterVan(string tekst)
    {
        var schoon = tekst.Trim();
        return schoon.Length == 0 ? "?" : schoon[..1].ToUpper(Nl.Cultuur);
    }
}
