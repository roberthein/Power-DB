using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace PowerDB.Controls;

public partial class SegmentKeuze : UserControl
{
    public static readonly StyledProperty<string> GekozenProperty =
        AvaloniaProperty.Register<SegmentKeuze, string>(nameof(Gekozen), "");

    readonly Transitions _overgang;
    bool _staat;
    bool _gekoppeld;
    double _doelX = double.NaN;
    double _doelBreedte;

    public SegmentKeuze()
    {
        InitializeComponent();
        _overgang = Markering.Transitions ?? new Transitions();
        AttachedToVisualTree += (_, _) =>
        {
            if (_gekoppeld)
                return;
            _gekoppeld = true;
            LayoutUpdated += (_, _) => Plaats(false);
        };
    }

    public string Gekozen
    {
        get => GetValue(GekozenProperty);
        set => SetValue(GekozenProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == GekozenProperty)
            Plaats(true);
    }

    void Plaats(bool animeren)
    {
        Button? knop = null;
        foreach (var kind in Knoppen.Children)
        {
            if (kind is Button kandidaat && kandidaat.CommandParameter as string == Gekozen)
                knop = kandidaat;
        }

        if (knop is null || knop.Bounds.Width <= 1)
            return;
        var punt = knop.TranslatePoint(new Point(0, 0), Veld);
        if (punt is null || Markering.RenderTransform is not TranslateTransform verschuiving)
            return;
        if (Math.Abs(_doelX - punt.Value.X) < 0.5 && Math.Abs(_doelBreedte - knop.Bounds.Width) < 0.5)
            return;
        _doelX = punt.Value.X;
        _doelBreedte = knop.Bounds.Width;

        var eerste = !_staat;
        _staat = true;
        if (eerste || !animeren)
            Markering.Transitions = null;
        Markering.Width = knop.Bounds.Width;
        Markering.Height = knop.Bounds.Height;
        verschuiving.X = punt.Value.X;
        if (eerste || !animeren)
            Dispatcher.UIThread.Post(() => Markering.Transitions = _overgang, DispatcherPriority.Background);
        if (animeren)
            knop.BringIntoView();
    }
}
