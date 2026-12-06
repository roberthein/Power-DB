using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace PowerDB.Views;

public partial class NaamVenster : Window
{
    public NaamVenster()
    {
        InitializeComponent();
    }

    public NaamVenster(string titel, string huidig) : this()
    {
        Title = titel;
        Kop.Text = titel;
        Invoer.Text = huidig;
        Opened += (_, _) =>
        {
            Invoer.Focus();
            Invoer.SelectAll();
        };
    }

    void Opslaan(object? sender, RoutedEventArgs e) =>
        Close(string.IsNullOrWhiteSpace(Invoer.Text) ? null : Invoer.Text.Trim());

    void Annuleer(object? sender, RoutedEventArgs e) => Close(null);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            Close(null);
            e.Handled = true;
        }
    }
}
