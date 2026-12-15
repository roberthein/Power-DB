using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using PowerDB.ViewModels;

namespace PowerDB.Views;

public partial class MainWindow : Window
{
    readonly Dictionary<Scherm, Control> _schermen = [];

    public MainWindow()
    {
        InitializeComponent();
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OpOver);
        AddHandler(DragDrop.DropEvent, OpDrop);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is MainViewModel model)
            model.PropertyChanged += (_, wijziging) =>
            {
                if (wijziging.PropertyName == nameof(MainViewModel.Scherm))
                    ToonScherm();
            };
        ToonScherm();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ToonScherm();
        if (DataContext is MainViewModel model)
            model.VensterZichtbaar();
    }

    void ToonScherm()
    {
        if (DataContext is not MainViewModel model)
            return;
        if (!_schermen.TryGetValue(model.Scherm, out var view))
        {
            view = model.Scherm switch
            {
                Scherm.Bestandsnaam => new NummersView { DataContext = model.Bestanden },
                Scherm.Nummers => new NummersView { DataContext = model.Nummers },
                Scherm.Albums => new GroepView { DataContext = model.Albums },
                Scherm.Artiesten => new GroepView { DataContext = model.Artiesten },
                Scherm.Genres => new GroepView { DataContext = model.Genres },
                Scherm.Mappen => new GroepView { DataContext = model.Mappen },
                Scherm.Selecties => new GroepView { DataContext = model.Selecties },
                Scherm.Afspeellijsten => new AfspeellijstenView { DataContext = model.Afspeellijsten },
                Scherm.Duplicaten => new GroepView { DataContext = model.Duplicaten },
                _ => new InstellingenView { DataContext = model.Instellingen }
            };
            _schermen[model.Scherm] = view;
        }

        SchermHost.Content = view;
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
