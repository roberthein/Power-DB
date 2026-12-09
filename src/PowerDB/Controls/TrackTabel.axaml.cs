using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using PowerDB.Core;
using PowerDB.ViewModels;

namespace PowerDB.Controls;

public partial class TrackTabel : UserControl
{
    public static readonly StyledProperty<long> SelecteerIdProperty =
        AvaloniaProperty.Register<TrackTabel, long>(nameof(SelecteerId));

    readonly DispatcherTimer _breedteTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    bool _pastToe;
    bool _bewaart;
    bool _bezigKolom;
    bool _gekoppeld;
    TabelOpslag? _tabel;
    List<TrackRij>? _selectieVoorMenu;

    public TrackTabel()
    {
        InitializeComponent();
        Grid.AddHandler(PointerPressedEvent, OpRechterDruk, RoutingStrategies.Tunnel);
        Grid.ColumnReordered += (_, _) =>
        {
            if (!_pastToe)
                BewaarIndeling();
        };
        _breedteTimer.Tick += BewaarBreedtes;
        DataContextChanged += (_, _) =>
        {
            KoppelTabel();
            PasIndeling();
        };
        AttachedToVisualTree += (_, _) =>
        {
            if (!_gekoppeld)
            {
                _gekoppeld = true;
                foreach (var kolom in Grid.Columns)
                    kolom.PropertyChanged += KolomGewijzigd;
            }

            PasIndeling();
        };
        Grid.PropertyChanged += (_, e) =>
        {
            if (e.Property == DataGrid.ItemsSourceProperty)
                Dispatcher.UIThread.Post(KiesRij);
        };
    }

    public long SelecteerId
    {
        get => GetValue(SelecteerIdProperty);
        set => SetValue(SelecteerIdProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SelecteerIdProperty)
            KiesRij();
    }

    void OpSorteren(object? sender, DataGridColumnEventArgs e)
    {
        e.Handled = true;
        if (DataContext is not ITrackScherm scherm || !scherm.KanSorteren)
            return;
        if (e.Column.Tag is string kolom)
            scherm.Sorteer(kolom);
    }

    void OpSelectie(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is ITrackScherm scherm)
            scherm.GekozenRij = Grid.SelectedItem as TrackRij;
    }

    void OpRij(object? sender, DataGridRowEventArgs e)
    {
        e.Row.DoubleTapped -= OpDubbel;
        e.Row.DoubleTapped += OpDubbel;
        if (e.Row.DataContext is TrackRij rij)
            e.Row.Opacity = rij.Beschikbaar ? 1 : 0.45;
    }

    void OpDubbel(object? sender, TappedEventArgs e)
    {
        if (sender is not DataGridRow rij || rij.DataContext is not TrackRij track || DataContext is not ITrackScherm scherm)
            return;
        if (e.Source is Visual bron && bron.FindAncestorOfType<Sterren>() is not null)
            return;
        scherm.Acties.Afspelen(ZichtbareIds(), track);
        e.Handled = true;
    }

    void OpRechterDruk(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(Grid).Properties.IsRightButtonPressed)
            return;
        var rij = (e.Source as Visual)?.FindAncestorOfType<DataGridRow>();
        if (rij?.DataContext is not TrackRij track)
            return;
        var gekozen = Grid.SelectedItems.OfType<TrackRij>().ToList();
        _selectieVoorMenu = gekozen.Contains(track) ? gekozen : null;
    }

    void OpContext(object? sender, ContextRequestedEventArgs e)
    {
        if (DataContext is not ITrackScherm scherm)
            return;
        var rij = (e.Source as Visual)?.FindAncestorOfType<DataGridRow>();
        if (rij?.DataContext is not TrackRij track)
        {
            e.Handled = true;
            return;
        }

        var vastgehouden = _selectieVoorMenu;
        _selectieVoorMenu = null;
        var gekozen = vastgehouden is not null && vastgehouden.Contains(track)
            ? vastgehouden.ToList()
            : Grid.SelectedItems.OfType<TrackRij>().ToList();
        if (!gekozen.Contains(track))
        {
            Grid.SelectedItem = track;
            gekozen = [track];
        }

        if (Grid.ItemsSource is TrackVenster venster)
        {
            gekozen = gekozen
                .OrderBy(rij =>
                {
                    var index = venster.IndexOf(rij);
                    return index < 0 ? int.MaxValue : index;
                })
                .ToList();
        }

        var menu = new ContextMenu();
        menu.Items.Add(Item("Afspelen", () => scherm.Acties.Afspelen(ZichtbareIds(), track)));
        menu.Items.Add(Item("Gegevens wijzigen…", () => scherm.Acties.WijzigGegevens(track)));
        menu.Items.Add(Item("Toevoegen aan wachtrij", () => scherm.Acties.NaarWachtrij(gekozen)));
        menu.Items.Add(Item("Als volgende afspelen", () => scherm.Acties.AlsVolgende(gekozen)));
        menu.Items.Add(new Separator());
        menu.Items.Add(SterrenMenu(scherm, gekozen));
        menu.Items.Add(LijstMenu(scherm, gekozen));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(AfdrukKop(gekozen.Count), () => scherm.Acties.Afdrukken(gekozen)));
        menu.Open(rij);
        e.Handled = true;
    }

    void KiesRij()
    {
        if (SelecteerId <= 0 || Grid.ItemsSource is not TrackVenster venster)
            return;
        var rij = venster.Zoek(SelecteerId);
        if (rij is null)
            return;
        Grid.SelectedItem = rij;
        Grid.ScrollIntoView(rij, null);
    }

    IReadOnlyList<long> ZichtbareIds() =>
        Grid.ItemsSource is TrackVenster venster ? venster.Ids : [];

    static MenuItem SterrenMenu(ITrackScherm scherm, List<TrackRij> gekozen)
    {
        var menu = new MenuItem { Header = "Beoordeling" };
        for (var sterren = 5; sterren >= 1; sterren--)
        {
            var vast = sterren;
            menu.Items.Add(Item(sterren == 1 ? "1 ster" : $"{sterren} sterren", () => scherm.Acties.Beoordeling(gekozen, vast)));
        }

        menu.Items.Add(Item("Geen beoordeling", () => scherm.Acties.Beoordeling(gekozen, 0)));
        return menu;
    }

    static MenuItem LijstMenu(ITrackScherm scherm, List<TrackRij> gekozen)
    {
        var menu = new MenuItem { Header = "Zet in afspeellijst" };
        foreach (var (id, naam) in scherm.Acties.LijstNamen())
        {
            var vast = id;
            menu.Items.Add(Item(naam, () => scherm.Acties.NaarAfspeellijst(vast, gekozen)));
        }

        if (menu.Items.Count > 0)
            menu.Items.Add(new Separator());
        menu.Items.Add(Item("Nieuwe afspeellijst…", () => scherm.Acties.NieuweAfspeellijst(gekozen)));
        return menu;
    }

    static string AfdrukKop(int aantal) =>
        aantal == 1 ? "Afdrukken…" : "Afdrukken (" + Nl.Getal(aantal) + ")…";

    static MenuItem Item(string kop, Action actie) =>
        new() { Header = kop, Command = new RelayCommand(actie) };

    void OpenKolommen(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control knop)
            return;
        var paneel = new StackPanel { Spacing = 4, MinWidth = 180, Margin = new Thickness(12) };
        foreach (var kolom in Grid.Columns.OrderBy(c => c.DisplayIndex))
        {
            if (kolom.Tag is not string tag)
                continue;
            var vak = new CheckBox { Content = LabelVan(tag), IsChecked = kolom.IsVisible };
            var vast = kolom;
            vak.IsCheckedChanged += (_, _) =>
            {
                if (_bezigKolom)
                    return;
                var aan = vak.IsChecked == true;
                var zichtbaar = Grid.Columns.Count(c => c.IsVisible);
                if (!aan && vast.IsVisible && zichtbaar <= 1)
                {
                    _bezigKolom = true;
                    vak.IsChecked = true;
                    _bezigKolom = false;
                    return;
                }

                vast.IsVisible = aan;
                BewaarKolom(vast);
            };
            paneel.Children.Add(vak);
        }

        new Flyout { Content = paneel }.ShowAt(knop);
    }

    void KolomGewijzigd(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_pastToe || e.Property != DataGridColumn.WidthProperty)
            return;
        _breedteTimer.Stop();
        _breedteTimer.Start();
    }

    void BewaarBreedtes(object? sender, EventArgs e)
    {
        _breedteTimer.Stop();
        BewaarIndeling();
    }

    void KoppelTabel()
    {
        if (DataContext is not ITrackScherm scherm || scherm.Tabel == _tabel)
            return;
        if (_tabel is not null)
            _tabel.Gewijzigd -= OpTabel;
        _tabel = scherm.Tabel;
        _tabel.Gewijzigd += OpTabel;
    }

    void OpTabel()
    {
        if (_bewaart || _pastToe)
            return;
        Dispatcher.UIThread.Post(() =>
        {
            if (!_bewaart)
                PasIndeling();
        });
    }

    void BewaarIndeling()
    {
        if (_bewaart || DataContext is not ITrackScherm scherm)
            return;
        var kolommen = new List<(string Tag, double Breedte, bool Zichtbaar, int Volgorde)>();
        foreach (var kolom in Grid.Columns)
        {
            if (kolom.Tag is not string tag || !kolom.Width.IsAbsolute)
                continue;
            kolommen.Add((tag, kolom.Width.Value, kolom.IsVisible, kolom.DisplayIndex));
        }

        if (kolommen.Count == 0)
            return;
        _bewaart = true;
        try
        {
            scherm.Tabel.ZetKolommen(kolommen);
        }
        finally
        {
            _bewaart = false;
        }
    }

    void BewaarKolom(DataGridColumn kolom)
    {
        if (DataContext is not ITrackScherm scherm || kolom.Tag is not string tag)
            return;
        var breedte = kolom.Width.IsAbsolute ? kolom.Width.Value : kolom.MinWidth;
        scherm.Tabel.ZetKolom(tag, breedte, kolom.IsVisible);
    }

    void PasIndeling()
    {
        if (DataContext is not ITrackScherm scherm)
            return;
        _pastToe = true;
        try
        {
            var verbergen = new List<DataGridColumn>();
            var volgorde = new List<(DataGridColumn Kolom, int Plek, int Bron)>();
            var bron = 0;
            var heeftVolgorde = false;
            foreach (var kolom in Grid.Columns)
            {
                if (kolom.Tag is not string tag)
                    continue;
                var stand = scherm.Tabel.Kolommen.FirstOrDefault(k => k.Tag == tag);
                var plek = stand?.Volgorde ?? bron;
                if (stand?.Volgorde is not null)
                    heeftVolgorde = true;
                volgorde.Add((kolom, plek, bron));
                bron++;
                if (stand is null)
                    continue;
                if (stand.Breedte >= kolom.MinWidth)
                    kolom.Width = new DataGridLength(stand.Breedte);
                if (stand.Zichtbaar)
                    kolom.IsVisible = true;
                else
                    verbergen.Add(kolom);
            }

            if (heeftVolgorde)
            {
                try
                {
                    var geordend = volgorde.OrderBy(v => v.Plek).ThenBy(v => v.Bron).ToList();
                    for (var i = 0; i < geordend.Count; i++)
                    {
                        if (geordend[i].Kolom.DisplayIndex != i)
                            geordend[i].Kolom.DisplayIndex = i;
                    }
                }
                catch (InvalidOperationException)
                {
                    // De tabel is zelf de kolommen aan het verplaatsen.
                }
            }

            var blijven = Grid.Columns.Count(c => c.Tag is string && !verbergen.Contains(c));
            if (blijven == 0 && verbergen.Count > 0)
                verbergen.RemoveAt(0);
            foreach (var kolom in verbergen)
                kolom.IsVisible = false;
        }
        finally
        {
            _pastToe = false;
        }
    }

    static string LabelVan(string tag) => tag switch
    {
        "nummer" => "Nummer",
        "cd" => "Cd",
        "titel" => "Titel",
        "artiest" => "Artiest",
        "album" => "Album",
        "componist" => "Componist",
        "duur" => "Duur",
        "beoordeling" => "Sterren",
        "jaar" => "Jaar",
        "genre" => "Genre",
        "formaat" => "Soort",
        "afspeelbeurten" => "Gespeeld",
        "laatst" => "Laatst",
        "toegevoegd" => "Toegevoegd",
        "status" => "Status",
        "locatie" => "Bestandsnaam",
        _ => tag
    };
}
