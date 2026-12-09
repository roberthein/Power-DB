using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using VormPad = Avalonia.Controls.Shapes.Path;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace PowerDB.Controls;

public partial class Sterren : UserControl
{
    public static readonly StyledProperty<int> WaardeProperty =
        AvaloniaProperty.Register<Sterren, int>(nameof(Waarde), defaultBindingMode: BindingMode.TwoWay);

    readonly VormPad[] _sterren;
    int _preview;

    public Sterren()
    {
        InitializeComponent();
        _sterren = [Ster1, Ster2, Ster3, Ster4, Ster5];
        AddHandler(PointerMovedEvent, OpBewogen, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OpDruk, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OpLos, RoutingStrategies.Tunnel);
        AddHandler(PointerExitedEvent, OpWeg, RoutingStrategies.Tunnel);
        ActualThemeVariantChanged += (_, _) => Teken();
        Teken();
    }

    public int Waarde
    {
        get => GetValue(WaardeProperty);
        set => SetValue(WaardeProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WaardeProperty)
            Teken();
    }

    void OpDruk(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        e.Pointer.Capture(this);
        _preview = WaardeOp(e);
        Teken();
        e.Handled = true;
    }

    void OpBewogen(object? sender, PointerEventArgs e)
    {
        if (!Equals(e.Pointer.Captured, this))
            return;
        var nieuw = WaardeOp(e);
        if (nieuw == _preview)
            return;
        _preview = nieuw;
        Teken();
    }

    void OpLos(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left)
            Waarde = WaardeOp(e);
        _preview = 0;
        e.Pointer.Capture(null);
        Teken();
        e.Handled = true;
    }

    void OpWeg(object? sender, PointerEventArgs e)
    {
        if (Equals(e.Pointer.Captured, this))
            return;
        _preview = 0;
        Teken();
    }

    int WaardeOp(PointerEventArgs e)
    {
        var breedte = Math.Max(Bounds.Width, 1);
        var n = (int)Math.Ceiling(e.GetPosition(this).X / (breedte / 5d));
        return Math.Clamp(n, 1, 5);
    }

    void Teken()
    {
        var gevuld = _preview > 0 ? _preview : Waarde;
        var kwast = Vind("SterBrush");
        var leeg = Vind("SterLeegBrush");
        for (var i = 0; i < _sterren.Length; i++)
            _sterren[i].Fill = i < gevuld ? kwast : leeg;
    }

    IBrush Vind(string sleutel) =>
        this.TryFindResource(sleutel, ActualThemeVariant, out var waarde) && waarde is IBrush kwast
            ? kwast
            : Brushes.Gray;
}
