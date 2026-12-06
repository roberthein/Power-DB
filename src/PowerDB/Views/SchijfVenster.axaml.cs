using Avalonia.Controls;
using Avalonia.Interactivity;
using PowerDB.Core;

namespace PowerDB.Views;

public partial class SchijfVenster : Window
{
    public SchijfVenster()
    {
        InitializeComponent();
    }

    public SchijfVenster(IReadOnlyList<SchijfKeuze> schijven) : this()
    {
        Lijst.ItemsSource = schijven;
        if (schijven.Count > 0)
            Lijst.SelectedIndex = 0;
    }

    void Doorgaan(object? sender, RoutedEventArgs e) =>
        Close(Lijst.SelectedItem is SchijfKeuze keuze ? keuze.Pad : null);

    void Annuleer(object? sender, RoutedEventArgs e) => Close(null);
}
