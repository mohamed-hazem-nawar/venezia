using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace VeneziaErp;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Fit.Install(); AppInfo.InstallIcon();
        // أي خطأ مش متوقع: يتسجّل في ملف وتطلع رسالة، والبرنامج يفضل شغّال (قبل كده كان بيقفل على المستخدم)
        Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) => { e.Handled = true; AppInfo.LogError(e.Exception); try { ((ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow as MainWindow)?.Say("حصل خطأ مش متوقع والعملية دي ماكملتش: " + e.Exception.GetBaseException().Message); } catch { } };
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var a = desktop.Args ?? System.Array.Empty<string>(); One.Watch(() => desktop.MainWindow);
            if (System.Array.IndexOf(a, "--agent") >= 0) { desktop.MainWindow = new AgentWindow(true, System.Array.IndexOf(a, "--minimized") >= 0); base.OnFrameworkInitializationCompleted(); return; }
            desktop.MainWindow = System.Array.IndexOf(a, "--kiosk") >= 0 ? new KioskWindow(null, System.Linq.Enumerable.FirstOrDefault(a, x => x.StartsWith("--station="))?[10..] ?? "") : FirstRun() ? Setup(desktop) : new MainWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>أول تشغيل بعد التسطيب: مفيش إعداد اتصال محفوظ ولا قاعدة محلية قديمة → نسأل البيانات فين الأول (زي البايثون)، بدل ما نعمل قاعدة محلية من غير ما حد يعرف.</summary>
    static bool FirstRun() => !Data.DbConfig.Exists() && !System.IO.File.Exists(Data.Db.CurrentPath);
    static ConnectionDialog Setup(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var d = new ConnectionDialog(true);
        d.Closing += (_, _) => { if (!d.Saved || desktop.MainWindow != d) return; var w = new MainWindow(); desktop.MainWindow = w; w.Show(); };
        return d;
    }
}
