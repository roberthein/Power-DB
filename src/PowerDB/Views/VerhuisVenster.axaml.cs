using Avalonia.Controls;
using Avalonia.Interactivity;

namespace PowerDB.Views;

public sealed record VerhuisKeuze(string Oud, string Nieuw);

public partial class VerhuisVenster : Window
{
    public VerhuisVenster()
    {
        InitializeComponent();
    }

    public VerhuisVenster(IReadOnlyList<string> paden) : this()
    {
        Title = "Database inlezen";
        Paden.Text = paden.Count == 0
            ? "Dit bestand heeft nog geen mappen."
            : string.Join(Environment.NewLine, paden);
    }

    void Doorgaan(object? sender, RoutedEventArgs e)
    {
        var oud = (Oud.Text ?? "").Trim();
        var nieuw = (Nieuw.Text ?? "").Trim();
        if (oud.Length == 0 && nieuw.Length == 0)
        {
            Close(new VerhuisKeuze("", ""));
            return;
        }

        if (oud.Length == 0 || nieuw.Length == 0)
        {
            Melding.Text = "Vul beide paden in, of laat ze allebei leeg als het pad hetzelfde blijft.";
            Melding.IsVisible = true;
            return;
        }

        Close(new VerhuisKeuze(oud, nieuw));
    }

    void Annuleer(object? sender, RoutedEventArgs e) => Close(null);
}
