using Avalonia;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using PowerDB.Core;

namespace PowerDB.ViewModels;

public partial class UiterlijkDienst : ObservableObject
{
    [ObservableProperty] public partial double Lettergrootte { get; set; } = 14;
    [ObservableProperty] public partial double Titelgrootte { get; set; } = 64;
    [ObservableProperty] public partial double Subgrootte { get; set; } = 22;
    [ObservableProperty] public partial string Thema { get; set; } = "systeem";

    public void PasTekst(int procent)
    {
        var schaal = Math.Clamp(procent, Voorkeuren.TekstMin, Voorkeuren.TekstMax) / 100d;
        Lettergrootte = 17 * schaal;
        Titelgrootte = 84 * schaal;
        Subgrootte = 28 * schaal;
    }

    public void PasThema(string thema)
    {
        Thema = thema is "licht" or "donker" or "systeem" ? thema : "systeem";
        if (Application.Current is null)
            return;
        Application.Current.RequestedThemeVariant = Thema switch
        {
            "licht" => ThemeVariant.Light,
            "donker" => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };
    }
}
