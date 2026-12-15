using System.Globalization;
using Avalonia;
using PowerDB.Services;

namespace PowerDB;

sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var nl = CultureInfo.GetCultureInfo("nl-NL");
        CultureInfo.DefaultThreadCurrentCulture = nl;
        CultureInfo.DefaultThreadCurrentUICulture = nl;
        Thread.CurrentThread.CurrentCulture = nl;
        Thread.CurrentThread.CurrentUICulture = nl;

        if (!EnkelVenster.Neem())
            return;

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        EnkelVenster.Sluit();
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
