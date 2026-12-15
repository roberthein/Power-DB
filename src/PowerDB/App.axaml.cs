using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using PowerDB.Services;
using PowerDB.ViewModels;
using PowerDB.Views;

namespace PowerDB;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            try
            {
                var model = new MainViewModel();
                desktop.MainWindow = new MainWindow
                {
                    DataContext = model,
                    Width = model.Voorkeuren.VensterBreedte,
                    Height = model.Voorkeuren.VensterHoogte
                };
                desktop.ShutdownRequested += (_, _) => model.Sluit();
                EnkelVenster.Luister(() => Dispatcher.UIThread.Post(() => Activeer(desktop.MainWindow)));
            }
            catch (Exception ex)
            {
                desktop.MainWindow = new Avalonia.Controls.Window
                {
                    Title = "Power DB",
                    Width = 520,
                    Height = 220,
                    Content = new Avalonia.Controls.TextBlock
                    {
                        Text = "Power DB kon niet starten.\n\n" + ex.Message,
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                        Margin = new Thickness(24)
                    }
                };
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    static void Activeer(Window? venster)
    {
        if (venster is null)
            return;
        if (venster.WindowState == WindowState.Minimized)
            venster.WindowState = WindowState.Normal;
        venster.Show();
        venster.Activate();
        venster.Topmost = true;
        venster.Topmost = false;
    }
}
