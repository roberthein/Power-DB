using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using PowerDB.Core;
using PowerDB.Services;

namespace PowerDB.Views;

public partial class AfdrukVenster : Window
{
    readonly IReadOnlyList<AfdrukPagina> _paginas;
    bool _bezig;

    public AfdrukVenster()
    {
        InitializeComponent();
        _paginas = [];
    }

    public AfdrukVenster(IReadOnlyList<AfdrukRegel> regels) : this()
    {
        _paginas = AfdrukOpmaak.Paginas(regels);
        Kop.Text = Nl.Aantal(regels.Count, "nummer", "nummers");
        Status.Text = "Printers zoeken…";
        ToonVellen();
        Opened += async (_, _) => await ZoekPrinters();
    }

    async Task ZoekPrinters()
    {
        IReadOnlyList<AfdrukPrinter> lijst;
        try
        {
            lijst = await Task.Run(AfdrukDienst.Printers);
        }
        catch
        {
            Status.Text = "De printers konden niet worden gelezen.";
            return;
        }

        PrinterKeuze.ItemsSource = lijst;
        PrinterKeuze.SelectedItem = lijst.FirstOrDefault(p => p.Standaard) ?? lijst.FirstOrDefault();
        if (lijst.Count == 0)
        {
            Status.Text = "Geen printer gevonden.";
            return;
        }

        Status.Text = "";
        AfdrukKnop.IsEnabled = true;
    }

    void ToonVellen()
    {
        foreach (var pagina in _paginas)
        {
            var vel = new Border
            {
                Background = Brushes.White,
                Padding = new Thickness(36, 32),
                Width = 640,
                BoxShadow = BoxShadows.Parse("0 12 32 0 #33000000"),
                Child = new StackPanel { Spacing = 0 }
            };
            var stapel = (StackPanel)vel.Child;
            var eerst = true;
            foreach (var blok in pagina.Blokken)
            {
                if (!eerst)
                    stapel.Children.Add(new Border { Height = 12 });
                eerst = false;
                var kop = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                var titel = new TextBlock
                {
                    Text = string.Join('\n', blok.TitelRegels),
                    FontSize = 18,
                    FontWeight = FontWeight.Bold,
                    Foreground = Brushes.Black,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 16, 0)
                };
                Grid.SetColumn(titel, 0);
                var duur = new TextBlock
                {
                    Text = blok.Duur,
                    FontSize = 16,
                    FontWeight = FontWeight.Bold,
                    Foreground = Brushes.Black,
                    VerticalAlignment = VerticalAlignment.Top
                };
                Grid.SetColumn(duur, 1);
                kop.Children.Add(titel);
                kop.Children.Add(duur);
                stapel.Children.Add(kop);
                if (blok.Artiest.Length > 0)
                    stapel.Children.Add(Regel(blok.Artiest, 16));
                if (blok.Album.Length > 0)
                    stapel.Children.Add(Regel(blok.Album, 16));
            }

            stapel.Children.Add(new TextBlock
            {
                Text = $"Power DB    {pagina.Nummer} / {pagina.Totaal}",
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.Parse("#666666")),
                Margin = new Thickness(0, 18, 0, 0)
            });
            Vellen.Children.Add(vel);
        }
    }

    static TextBlock Regel(string tekst, double grootte) => new()
    {
        Text = tekst,
        FontSize = grootte,
        Foreground = Brushes.Black,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 2, 0, 0)
    };

    async void Afdrukken(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_bezig || PrinterKeuze.SelectedItem is not AfdrukPrinter printer)
            return;
        _bezig = true;
        AfdrukKnop.IsEnabled = false;
        Status.Text = "Bezig met afdrukken…";
        try
        {
            if (OperatingSystem.IsWindows())
                AfdrukDienst.DrukAf(printer.Naam, _paginas);
            else
                await Task.Run(() => AfdrukDienst.DrukAf(printer.Naam, _paginas));
            Close(true);
        }
        catch (Exception ex)
        {
            Status.Text = ex is InvalidOperationException ? ex.Message : "Afdrukken lukte niet.";
            AfdrukKnop.IsEnabled = true;
            _bezig = false;
        }
    }

    void Annuleer(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close(false);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            Close(false);
            e.Handled = true;
        }
    }
}
