using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using PowerDB.ViewModels;

namespace PowerDB.Controls;

public partial class TrackTabel : UserControl
{
    public static readonly StyledProperty<long> SelecteerIdProperty =
        AvaloniaProperty.Register<TrackTabel, long>(nameof(SelecteerId));

    readonly DispatcherTimer _breedteTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    bool _pastToe;
    bool _bezigKolom;
    bool _gekoppeld;

    public TrackTabel()
    {
        InitializeComponent();
        _breedteTimer.Tick += BewaarBreedtes;
        DataContextChanged += (_, _) => PasIndeling();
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
        scherm.Acties.Afspelen(Zichtbaar(), track);
        e.Handled = true;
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

        var gekozen = Grid.SelectedItems.OfType<TrackRij>().ToList();
        if (!gekozen.Contains(track))
        {
            Grid.SelectedItem = track;
            gekozen = [track];
        }

        var menu = new ContextMenu();
        menu.Items.Add(Item("Afspelen", () => scherm.Acties.Afspelen(Zichtbaar(), track)));
        menu.Items.Add(Item("Gegevens wijzigen…", () => scherm.Acties.WijzigGegevens(track)));
        menu.Items.Add(Item("Toevoegen aan wachtrij", () => scherm.Acties.NaarWachtrij(gekozen)));
        menu.Items.Add(Item("Als volgende afspelen", () => scherm.Acties.AlsVolgende(gekozen)));
        menu.Items.Add(new Separator());
        menu.Items.Add(SterrenMenu(scherm, gekozen));
        menu.Items.Add(LijstMenu(scherm, gekozen));
        menu.Open(rij);
        e.Handled = true;
    }

    void KiesRij()
    {
        if (SelecteerId <= 0 || Grid.ItemsSource is not System.Collections.IEnumerable items)
            return;
        foreach (var item in items)
        {
            if (item is TrackRij rij && rij.Id == SelecteerId)
            {
                Grid.SelectedItem = rij;
                Grid.ScrollIntoView(rij, null);
                return;
            }
        }
    }

    List<TrackRij> Zichtbaar() =>
        Grid.ItemsSource?.OfType<TrackRij>().ToList() ?? [];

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

    static MenuItem Item(string kop, Action actie) =>
        new() { Header = kop, Command = new RelayCommand(actie) };

    void OpenKolommen(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control knop)
            return;
        var paneel = new StackPanel { Spacing = 4, MinWidth = 180, Margin = new Thickness(12) };
        foreach (var kolom in Grid.Columns)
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
        if (DataContext is not ITrackScherm scherm)
            return;
        var kolommen = new List<(string Tag, double Breedte, bool Zichtbaar)>();
        foreach (var kolom in Grid.Columns)
        {
            if (kolom.Tag is not string tag || !kolom.Width.IsAbsolute)
                continue;
            kolommen.Add((tag, kolom.Width.Value, kolom.IsVisible));
        }

        if (kolommen.Count > 0)
            scherm.Tabel.ZetKolommen(kolommen);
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
            foreach (var kolom in Grid.Columns)
            {
                if (kolom.Tag is not string tag)
                    continue;
                var stand = scherm.Tabel.Kolommen.FirstOrDefault(k => k.Tag == tag);
                if (stand is null)
                    continue;
                if (stand.Breedte >= kolom.MinWidth)
                    kolom.Width = new DataGridLength(stand.Breedte);
                if (stand.Zichtbaar)
                    kolom.IsVisible = true;
                else
                    verbergen.Add(kolom);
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
        "locatie" => "Bestand",
        _ => tag
    };
}
