using Avalonia.Controls;
using Avalonia.Interactivity;

namespace PowerDB.Views;

public partial class MeldingVenster : Window
{
    public MeldingVenster()
    {
        InitializeComponent();
    }

    public MeldingVenster(string titel, string tekst) : this()
    {
        Title = titel;
        Kop.Text = titel;
        Tekst.Text = tekst;
    }

    void Sluiten(object? sender, RoutedEventArgs e) => Close();
}
