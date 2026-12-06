using System.Globalization;
using Avalonia;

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

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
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
