using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace PowerDB.Views;

public partial class BevestigVenster : Window
{
    public BevestigVenster()
    {
        InitializeComponent();
    }

    public BevestigVenster(string titel, string tekst, string knop) : this()
    {
        Title = titel;
        Kop.Text = titel;
        Tekst.Text = tekst;
        Actie.Content = knop;
    }

    void Doorgaan(object? sender, RoutedEventArgs e) => Close(true);

    void Annuleer(object? sender, RoutedEventArgs e) => Close(false);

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
