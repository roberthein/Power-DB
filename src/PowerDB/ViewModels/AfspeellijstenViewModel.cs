using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PowerDB.Core;
using PowerDB.Views;

namespace PowerDB.ViewModels;

public sealed class LijstRij
{
    public long Id { get; init; }
    public required string Naam { get; init; }
    public required string Meta { get; init; }
}

public partial class AfspeellijstenViewModel : ObservableObject, ITrackScherm
{
    readonly LibraryDatabase _db;
    readonly BibliotheekStaat _staat;
    IReadOnlyList<long>? _wachtend;
    string _zoek = "";

    public AfspeellijstenViewModel(LibraryDatabase db, BibliotheekStaat staat, ITrackActies acties, TabelOpslag tabel)
    {
        _db = db;
        _staat = staat;
        Acties = acties;
        Tabel = tabel;
    }

    public ITrackActies Acties { get; }
    public TabelOpslag Tabel { get; }
    public string SorteerSleutel => "afspeellijsten";
    public bool KanSorteren => false;
    public TrackRij? GekozenRij { get; set; }

    [ObservableProperty] public partial ObservableCollection<LijstRij> Lijsten { get; set; } = [];
    [ObservableProperty] public partial LijstRij? Geselecteerd { get; set; }
    [ObservableProperty] public partial ObservableCollection<TrackRij> Rijen { get; set; } = [];
    [ObservableProperty] public partial string Teller { get; set; } = "";
    [ObservableProperty] public partial bool Leeg { get; set; } = true;
    [ObservableProperty] public partial bool GeenResultaat { get; set; }
    [ObservableProperty] public partial long SelecteerId { get; set; }

    public void ZetZoek(string zoek)
    {
        _zoek = zoek;
        Ververs();
    }

    public void Ververs()
    {
        var id = Geselecteerd?.Id;
        var alles = _db.Afspeellijsten()
            .Select(p => new LijstRij
            {
                Id = p.Id,
                Naam = p.Name,
                Meta = Nl.Aantal(p.Count, "nummer", "nummers")
            })
            .ToList();
        var gemaakt = alles.Where(lijst => string.IsNullOrWhiteSpace(_zoek) || LijstZichtbaar(lijst)).ToList();
        Lijsten = new ObservableCollection<LijstRij>(gemaakt);
        Leeg = alles.Count == 0;
        GeenResultaat = !Leeg && Lijsten.Count == 0;
        Teller = Leeg
            ? ""
            : string.IsNullOrWhiteSpace(_zoek)
                ? Nl.Aantal(Lijsten.Count, "afspeellijst", "afspeellijsten")
                : $"{Nl.Getal(Lijsten.Count)} van {Nl.Getal(alles.Count)}";
        Geselecteerd = Lijsten.FirstOrDefault(l => l.Id == id) ?? Lijsten.FirstOrDefault();
        Vul();
    }

    partial void OnGeselecteerdChanged(LijstRij? value) => Vul();

    public void Sorteer(string kolom) { }

    public void MaakMet(IReadOnlyList<long> ids)
    {
        _wachtend = ids;
        _ = Nieuw();
    }

    [RelayCommand]
    async Task Nieuw()
    {
        var naam = await Dialogen.VraagNaam("Nieuwe afspeellijst", "");
        if (string.IsNullOrWhiteSpace(naam))
        {
            _wachtend = null;
            return;
        }

        var id = _db.MaakAfspeellijst(naam.Trim());
        if (_wachtend is { Count: > 0 })
            _db.VoegAanAfspeellijst(id, _wachtend);
        _wachtend = null;
        Ververs();
        Geselecteerd = Lijsten.FirstOrDefault(l => l.Id == id);
    }

    [RelayCommand]
    async Task Hernoem()
    {
        if (Geselecteerd is null)
            return;
        var naam = await Dialogen.VraagNaam("Naam wijzigen", Geselecteerd.Naam);
        if (string.IsNullOrWhiteSpace(naam))
            return;
        _db.HernoemAfspeellijst(Geselecteerd.Id, naam.Trim());
        Ververs();
    }

    [RelayCommand]
    async Task Verwijder()
    {
        if (Geselecteerd is null)
            return;
        var ok = await Dialogen.Bevestig(
            "Afspeellijst verwijderen",
            $"„{Geselecteerd.Naam}” wordt verwijderd. De nummers blijven in de database.",
            "Verwijderen");
        if (!ok)
            return;
        _db.VerwijderAfspeellijst(Geselecteerd.Id);
        Geselecteerd = null;
        Ververs();
    }

    [RelayCommand]
    void Omhoog() => Verplaats(-1);

    [RelayCommand]
    void Omlaag() => Verplaats(1);

    [RelayCommand]
    void HaalWeg()
    {
        if (Geselecteerd is null || GekozenRij is null)
            return;
        _db.HaalUitAfspeellijst(Geselecteerd.Id, [GekozenRij.Id]);
        Ververs();
    }

    [RelayCommand]
    void Speel()
    {
        if (Rijen.Count == 0)
            return;
        var start = GekozenRij ?? Rijen[0];
        Acties.Afspelen(Rijen.ToList(), start);
    }

    void Verplaats(int delta)
    {
        if (Geselecteerd is null || GekozenRij is null)
            return;
        var id = GekozenRij.Id;
        _db.VerplaatsInAfspeellijst(Geselecteerd.Id, id, delta);
        Vul();
        SelecteerId = 0;
        SelecteerId = id;
        GekozenRij = Rijen.FirstOrDefault(r => r.Id == id);
    }

    void Vul()
    {
        if (Geselecteerd is null)
        {
            Rijen = [];
            return;
        }

        var rijen = new List<TrackRij>();
        foreach (var id in _db.AfspeellijstIds(Geselecteerd.Id))
        {
            var rij = _staat.Zoek(id);
            if (rij is null)
                continue;
            if (string.IsNullOrWhiteSpace(_zoek) || Zoeker.Past(_zoek, Geselecteerd.Naam) || rij.PastBij(_zoek))
                rijen.Add(rij);
        }

        Rijen = new ObservableCollection<TrackRij>(rijen);
    }

    bool LijstZichtbaar(LijstRij lijst)
    {
        if (Zoeker.Past(_zoek, lijst.Naam))
            return true;
        foreach (var id in _db.AfspeellijstIds(lijst.Id))
        {
            var rij = _staat.Zoek(id);
            if (rij is not null && rij.PastBij(_zoek))
                return true;
        }

        return false;
    }
}
