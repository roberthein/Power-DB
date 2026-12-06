using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using PowerDB.Core;

namespace PowerDB.Views;

public partial class GegevensVenster : Window
{
    public GegevensVenster()
    {
        InitializeComponent();
    }

    public GegevensVenster(string titel, string artiest, string album, string componist, string albumArtiest) : this()
    {
        Title = "Gegevens wijzigen";
        Kop.Text = "Gegevens wijzigen";
        TitelVeld.Text = titel;
        ArtiestVeld.Text = artiest;
        AlbumVeld.Text = album;
        ComponistVeld.Text = componist;
        if (!string.Equals(Nl.Vouw(artiest), Nl.Vouw(albumArtiest), StringComparison.Ordinal))
        {
            Albumartiest.IsVisible = true;
            Albumartiest.Text = $"Albumartiest blijft „{albumArtiest}”.";
        }

        Opened += (_, _) =>
        {
            TitelVeld.Focus();
            TitelVeld.SelectAll();
        };
    }

    void Opslaan(object? sender, RoutedEventArgs e) =>
        Close(new TrackGegevens(
            TitelVeld.Text?.Trim() ?? "",
            ArtiestVeld.Text?.Trim() ?? "",
            AlbumVeld.Text?.Trim() ?? "",
            ComponistVeld.Text?.Trim() ?? "",
            ""));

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
