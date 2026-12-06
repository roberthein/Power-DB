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

    public TrackTabel()
    {
        InitializeComponent();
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
}
