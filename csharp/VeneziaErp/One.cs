using System.IO.Pipes;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;

namespace VeneziaErp;

/// <summary>البرنامج بيتفتح مرة واحدة بس على الجهاز (طلب المستخدم 1-1-2027): اللي يدوس على الأيقونة تاني بيتفتح له نفس الشباك. محطة الكارت ووسيط التوقيع ليهم قفل لوحدهم.</summary>
static class One
{
    static Mutex? _m; static string _n = "";
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

    /// <summary>true = أنا أول نسخة. false = فيه نسخة شغالة واتقال لها تظهر.</summary>
    public static bool First(string[] args)
    {
        string k = args.Contains("--agent") ? "Agent" : args.Contains("--kiosk") ? "Kiosk" + string.Concat((args.FirstOrDefault(a => a.StartsWith("--station=")) ?? "").Where(char.IsLetterOrDigit)) : "Main"; _n = $"VeneziaErp_{k}_{string.Concat(Environment.UserName.Where(char.IsLetterOrDigit))}_{System.Diagnostics.Process.GetCurrentProcess().SessionId}";
        try
        {
            _m = new Mutex(false, "Local\\" + _n); if (Take(0)) return true; if (Wake() && !args.Contains("--restart")) return false;
            return Take(8000);      // القديمة بتقفل دلوقتي (تحديث أو إعادة تشغيل): نستناها
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { return true; }
    }
    static bool Take(int ms) { try { return _m!.WaitOne(ms); } catch (AbandonedMutexException) { return true; } }
    static bool Wake()
    {
        try { if (OperatingSystem.IsWindows()) AllowSetForegroundWindow(-1); using var c = new NamedPipeClientStream(".", _n, PipeDirection.InOut, PipeOptions.CurrentUserOnly); c.Connect(1500); c.WriteByte(1); return c.ReadByte() == 1; } catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { return false; }
    }
    /// <summary>بيستنى أي محاولة فتح تانية ويظهّر الشباك.</summary>
    public static void Listen(Action show)
    {
        if (_n == "") return; new Thread(() =>
        {
            while (true) try { using var s = new NamedPipeServerStream(_n, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly); s.WaitForConnection(); if (s.ReadByte() == 1) { show(); s.WriteByte(1); s.Flush(); } } catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { Thread.Sleep(300); }
        }) { IsBackground = true, Name = "one" }.Start();
    }
    static WindowState _st = WindowState.Maximized;
    public static void Watch(Func<Window?> win)
    {
        Listen(() => Dispatcher.UIThread.Post(() => { if (win() is not { } w) return; if (!w.IsVisible) w.Show(); if (w.WindowState == WindowState.Minimized) w.WindowState = _st; w.Activate(); }));
        DispatcherTimer.Run(() => { if (win() is { WindowState: not WindowState.Minimized } w) _st = w.WindowState; return true; }, TimeSpan.FromSeconds(1));
    }
}
