using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using PowerDB.ViewModels;

namespace PowerDB.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OpOver);
        AddHandler(DragDrop.DropEvent, OpDrop);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (DataContext is MainViewModel model)
            model.VensterZichtbaar();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || DataContext is not MainViewModel model)
            return;

        if (e.Key == Key.F && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            model.ToonStart = false;
            ZoekVeld.Focus();
            e.Handled = true;
            return;
        }

        if (e.Key is Key.MediaPlayPause or Key.MediaNextTrack or Key.MediaPreviousTrack or Key.MediaStop)
        {
            switch (e.Key)
            {
                case Key.MediaPlayPause:
                    model.Speler.WisselAfspelenCommand.Execute(null);
                    break;
                case Key.MediaNextTrack:
                    model.Speler.VolgendeCommand.Execute(null);
                    break;
                case Key.MediaPreviousTrack:
                    model.Speler.VorigeCommand.Execute(null);
                    break;
                case Key.MediaStop:
                    model.Speler.StoppenCommand.Execute(null);
                    break;
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.Space && MagSpatie())
        {
            model.Speler.WisselAfspelenCommand.Execute(null);
            e.Handled = true;
        }
    }

    bool MagSpatie()
    {
        var focus = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        return focus is not TextBox and not Button and not Slider and not ComboBox;
    }

    void OpOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    async void OpDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not MainViewModel model)
            return;
        var bestanden = e.DataTransfer.TryGetFiles();
        if (bestanden is null)
            return;
        var paden = new List<string>();
        foreach (var bestand in bestanden)
        {
            var pad = bestand.TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(pad))
                paden.Add(pad);
        }

        if (paden.Count > 0)
            await model.VoegPaden(paden);
    }
}
