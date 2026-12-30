using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace VeneziaErp;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Fit.Install();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var a = desktop.Args ?? System.Array.Empty<string>();
            if (System.Array.IndexOf(a, "--agent") >= 0) { desktop.MainWindow = new AgentWindow(true, System.Array.IndexOf(a, "--minimized") >= 0); base.OnFrameworkInitializationCompleted(); return; }
            desktop.MainWindow = System.Array.IndexOf(a, "--kiosk") >= 0 ? new KioskWindow(null, System.Linq.Enumerable.FirstOrDefault(a, x => x.StartsWith("--station="))?[10..] ?? "") : new MainWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
