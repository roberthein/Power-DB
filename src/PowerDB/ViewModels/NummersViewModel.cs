using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using PowerDB.Core;

namespace PowerDB.ViewModels;

public partial class NummersViewModel : ObservableObject, ITrackScherm
{
    readonly BibliotheekStaat _staat;
    string _zoek = "";
    string _kolom = "standaard";
    bool _af;

    public NummersViewModel(BibliotheekStaat staat, ITrackActies acties, MainViewModel hoofd, TabelOpslag tabel)
    {
        _staat = staat;
        Acties = acties;
        Hoofd = hoofd;
        Tabel = tabel;
        (_kolom, _af) = tabel.SorteerVan(SorteerSleutel, "standaard", false);
    }

    public ITrackActies Acties { get; }
    public MainViewModel Hoofd { get; }
    public TabelOpslag Tabel { get; }
    public string SorteerSleutel => "nummers";
    public bool KanSorteren => true;
    public TrackRij? GekozenRij { get; set; }
    public long SelecteerId { get; set; }

    [ObservableProperty] public partial ObservableCollection<TrackRij> Rijen { get; set; } = [];
    [ObservableProperty] public partial string Teller { get; set; } = "";
    [ObservableProperty] public partial bool Leeg { get; set; } = true;
    [ObservableProperty] public partial bool GeenResultaat { get; set; }

    public void ZetZoek(string zoek)
    {
        _zoek = zoek;
        Ververs();
    }

    public void Ververs()
    {
        var alles = _staat.Nummers;
        Leeg = alles.Count == 0;
        var gefilterd = string.IsNullOrWhiteSpace(_zoek) ? alles : alles.Where(r => r.PastBij(_zoek));
        Rijen = new ObservableCollection<TrackRij>(RijSorter.Sorteer(gefilterd, _kolom, _af));
        GeenResultaat = !Leeg && Rijen.Count == 0;
        Teller = Leeg
            ? ""
            : string.IsNullOrWhiteSpace(_zoek)
                ? Nl.Aantal(Rijen.Count, "nummer", "nummers")
                : $"{Nl.Getal(Rijen.Count)} van {Nl.Getal(alles.Count)}";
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
}
