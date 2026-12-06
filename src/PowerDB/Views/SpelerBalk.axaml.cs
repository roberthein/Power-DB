using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using PowerDB.ViewModels;

namespace PowerDB.Views;

public partial class SpelerBalk : UserControl
{
    bool _zoekt;

    public SpelerBalk()
    {
        InitializeComponent();
        Zoeker.AddHandler(PointerPressedEvent, OpZoekDruk, RoutingStrategies.Tunnel);
        Zoeker.AddHandler(PointerReleasedEvent, OpZoekLos, RoutingStrategies.Tunnel);
        Zoeker.AddHandler(PointerCaptureLostEvent, OpZoekVerloren, RoutingStrategies.Tunnel);
    }

    void OpZoekDruk(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not SpelerViewModel speler)
            return;
        speler.BeginZoeken();
        _zoekt = true;
    }

    void OpZoekLos(object? sender, PointerReleasedEventArgs e) => SluitZoeken();

    void OpZoekVerloren(object? sender, PointerCaptureLostEventArgs e) => SluitZoeken();

    void SluitZoeken()
    {
        if (!_zoekt || DataContext is not SpelerViewModel speler)
            return;
        _zoekt = false;
        speler.EindeZoeken(Zoeker.Value);
    }

    void OpSpring(object? sender, TappedEventArgs e)
    {
        if (WachtrijLijst.SelectedItem is WachtrijRegel regel && DataContext is SpelerViewModel speler)
            _ = speler.SpringNaar(regel.Index);
    }

    void OpHaalWeg(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: int index } && DataContext is SpelerViewModel speler)
            speler.HaalWeg(index);
        e.Handled = true;
    }
}
