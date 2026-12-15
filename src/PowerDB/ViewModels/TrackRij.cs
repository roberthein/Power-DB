using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using PowerDB.Core;

namespace PowerDB.ViewModels;

public partial class TrackRij : ObservableObject
{
    bool _stil = true;
    string? _blob;

    public TrackRij(Track track)
    {
        Id = track.Id;
        BronId = track.SourceId;
        Pad = track.FilePath;
        Map = track.FolderPath;
        Bestandsnaam = track.FileName;
        Titel = track.Title;
        Artiest = track.Artist;
        AlbumArtiest = track.AlbumArtist;
        Album = track.Album;
        Genre = track.Genre;
        Jaar = track.Year;
        DuurMs = track.DurationMs;
        Formaat = track.Format;
        Beoordeling = track.Rating;
        Afspeelbeurten = track.PlayCount;
        LaatstAfgespeeld = track.LastPlayedUtc;
        BronOnline = track.SourceAvailable;
        Ontbreekt = track.Missing;
        Nummer = track.TrackNumber;
        Schijf = track.DiscNumber;
        Composer = track.Composer;
        Grootte = track.FileSize;
        Bitrate = track.Bitrate;
        SampleRate = track.SampleRate;
        Kanalen = track.Channels;
        BronLabel = track.SourceLabel;
        SchijfNaam = track.DiskName;
        SchijfWortel = track.DiskRoot;
        Toegevoegd = track.DateAddedUtc;
        CoverId = track.CoverId;
        _stil = false;
    }

    public long Id { get; }
    public long BronId { get; }
    public string Pad { get; }
    public string Map { get; }
    public string Bestandsnaam { get; }
    public string Titel { get; private set; }
    public string Artiest { get; private set; }
    public string AlbumArtiest { get; private set; }
    public string Album { get; private set; }
    public string Genre { get; }
    public int? Jaar { get; }
    public int DuurMs { get; }
    public string Formaat { get; }
    public int? Nummer { get; }
    public int? Schijf { get; }
    public string Composer { get; private set; }
    public long Grootte { get; }
    public int? Bitrate { get; }
    public int? SampleRate { get; }
    public int? Kanalen { get; }
    public string BronLabel { get; }
    public string SchijfNaam { get; }
    public string SchijfWortel { get; }
    public DateTime Toegevoegd { get; }
    public long CoverId { get; }
    public bool? BronOnline { get; private set; }
    public bool Ontbreekt { get; private set; }

    [ObservableProperty] public partial int Beoordeling { get; set; }
    [ObservableProperty] public partial int Afspeelbeurten { get; set; }
    [ObservableProperty] public partial DateTime? LaatstAfgespeeld { get; set; }

    public event Action<TrackRij>? Gewijzigd;

    public bool Beschikbaar => BronOnline == true && !Ontbreekt;

    public string StatusTekst => Ontbreekt
        ? "Niet beschikbaar"
        : BronOnline == false
            ? "Schijf niet aangesloten"
            : BronOnline is null
                ? "Controleren…"
                : "Beschikbaar";

    public string NummerTekst
    {
        get
        {
            if (Schijf is > 0 && Nummer is > 0)
                return $"{Schijf}.{Nummer}";
            return Nummer is > 0 ? Nummer.Value.ToString(Nl.Cultuur) : "";
        }
    }

    public string DuurTekst => Nl.Duur(DuurMs);
    public string JaarTekst => Jaar is > 0 ? Jaar.Value.ToString(Nl.Cultuur) : "";
    public string LaatstTekst => Nl.Datum(LaatstAfgespeeld);
    public string ToegevoegdTekst => Nl.Datum(Toegevoegd);
    public string SchijfTekst => Schijf is > 0 ? Schijf.Value.ToString(Nl.Cultuur) : "";
    public string GenreTekst => string.IsNullOrWhiteSpace(Genre) ? "" : Genre;

    public string Techniek
    {
        get
        {
            var delen = new List<string>();
            if (Formaat.Length > 0)
                delen.Add(Formaat);
            if (Bitrate is > 0)
                delen.Add($"{Bitrate} kbps");
            var hertz = Nl.Hertz(SampleRate);
            if (hertz.Length > 0)
                delen.Add(hertz);
            if (Kanalen == 1)
                delen.Add("mono");
            else if (Kanalen == 2)
                delen.Add("stereo");
            else if (Kanalen is > 2)
                delen.Add($"{Kanalen} kanalen");
            return string.Join(" · ", delen);
        }
    }

    public void PasGegevens(TrackGegevens gegevens)
    {
        Titel = gegevens.Titel;
        Artiest = gegevens.Artiest;
        AlbumArtiest = gegevens.AlbumArtiest;
        Album = gegevens.Album;
        Composer = gegevens.Componist;
        _blob = null;
        OnPropertyChanged(nameof(Titel));
        OnPropertyChanged(nameof(Artiest));
        OnPropertyChanged(nameof(AlbumArtiest));
        OnPropertyChanged(nameof(Album));
        OnPropertyChanged(nameof(Composer));
    }

    public bool PastBij(string zoek)
    {
        _blob ??= Nl.Vouw(string.Join('\n', Titel, Artiest, AlbumArtiest, Album, Genre, Bestandsnaam, Pad, Formaat, Composer, BronLabel));
        return Zoeker.Past(zoek, _blob);
    }

    public string SterrenTekst => new string('★', Math.Clamp(Beoordeling, 0, 5)) + new string('☆', Math.Max(0, 5 - Beoordeling));

    partial void OnBeoordelingChanged(int value)
    {
        OnPropertyChanged(nameof(SterrenTekst));
        if (!_stil)
            Gewijzigd?.Invoke(this);
    }

    partial void OnLaatstAfgespeeldChanged(DateTime? value) => OnPropertyChanged(nameof(LaatstTekst));

    public void ZetBron(bool? online)
    {
        if (BronOnline == online)
            return;
        BronOnline = online;
        MeldStatus();
    }

    public void ZetOntbreekt(bool ontbreekt)
    {
        if (Ontbreekt == ontbreekt)
            return;
        Ontbreekt = ontbreekt;
        MeldStatus();
    }

    public void NoteerAfspeel(int count, DateTime wanneer)
    {
        _stil = true;
        Afspeelbeurten = count;
        LaatstAfgespeeld = wanneer;
        _stil = false;
    }

    void MeldStatus()
    {
        OnPropertyChanged(nameof(Beschikbaar));
        OnPropertyChanged(nameof(StatusTekst));
    }
}

public interface ITrackActies
{
    void Afspelen(IReadOnlyList<long> ids, TrackRij start);
    void NaarWachtrij(IReadOnlyList<TrackRij> gekozen);
    void AlsVolgende(IReadOnlyList<TrackRij> gekozen);
    void Beoordeling(IReadOnlyList<TrackRij> gekozen, int sterren);
    void WijzigGegevens(TrackRij rij);
    IReadOnlyList<(long Id, string Naam)> LijstNamen();
    void NaarAfspeellijst(long id, IReadOnlyList<TrackRij> gekozen);
    void NieuweAfspeellijst(IReadOnlyList<TrackRij> gekozen);
    void Afdrukken(IReadOnlyList<TrackRij> gekozen);
}

public interface ITrackScherm
{
    ITrackActies Acties { get; }
    bool KanSorteren { get; }
    TrackRij? GekozenRij { get; set; }
    TrackVenster Rijen { get; set; }
    long SelecteerId { get; set; }
    TabelOpslag Tabel { get; }
    string SorteerSleutel { get; }
    void Sorteer(string kolom);
}
