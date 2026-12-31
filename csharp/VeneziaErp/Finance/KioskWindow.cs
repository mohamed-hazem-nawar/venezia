using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Microsoft.Win32;

namespace VeneziaErp;

/// <summary>محطة الحضور بملء الشاشة (_KioskWindow): بتفضل على شاشة الضرب، والخروج بكلمة المرور بس. user=null → فتحت لوحدها مع ويندوز، والخروج بأي حساب معتمد.</summary>
public sealed class KioskWindow : Window
{
    /// <summary>كام محطة مفتوحة — الخروج الأوتوماتيك بيقف طول ما المحطة شغّالة (البوابة بتفضل ساعات من غير كارت).</summary>
    public static int Open { get; private set; }
    MainWindow? _host; readonly bool _auto; readonly string _station; readonly Border _body = new(); readonly TextBlock _msg = Ui.Text("", 14, "#B91C1C", true); bool _ok, _asking;
    public KioskWindow(MainWindow? host, string station)
    {
        _host = host; _auto = host == null; _station = station; Title = "محطة الحضور — ملء الشاشة"; FlowDirection = FlowDirection.RightToLeft; Width = 1280; Height = 800; WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = Ui.C("#F1F5F9");
        var bar = new WrapPanel { Margin = new Thickness(12, 8) }; bar.Children.Add(Ui.Btn("✕ خروج (بكلمة المرور)", "danger", Exit)); _msg.Margin = new Thickness(14, 8); bar.Children.Add(_msg); DockPanel.SetDock(bar, Dock.Top); _body.Padding = new Thickness(18, 0, 18, 12);
        Content = new DockPanel { Children = { bar, _body } }; KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Exit(); } }; Closing += (_, e) => { if (!_ok) { e.Cancel = true; Dispatcher.UIThread.Post(Exit); } };
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; t.Tick += (_, _) => { if (!_asking && FocusManager?.GetFocusedElement() is not (TextBox or ComboBox or ComboBoxItem)) Focus1(); }; Opened += (_, _) => { Open++; WindowState = WindowState.FullScreen; Topmost = true; Dispatcher.UIThread.Post(() => { Boot(); t.Start(); }, DispatcherPriority.Background); }; Closed += (_, _) => { Open--; t.Stop(); if (_auto) _host?.Close(); };
    }
    void Focus1() => Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(_body).OfType<TextBox>().FirstOrDefault()?.Focus();
    /// <summary>أول ما ويندوز يقوم ممكن الشبكة لسه ماوصلتش — بنعيد المحاولة كل 5 ثواني.</summary>
    void Boot()
    {
        if (_ok) return; try { if (_host == null) { Data.Db.Init(); using (new Data.Fin.Sess()) { } _host = new MainWindow(); } _body.Child = _host.HrKiosk(true, _station); _msg.Text = ""; Focus1(); }
        catch (Exception e) { Console.WriteLine("kiosk: " + e.Message); _msg.Text = "مفيش اتصال بقاعدة البيانات — بيعيد المحاولة…"; DispatcherTimer.RunOnce(Boot, TimeSpan.FromSeconds(5)); }
    }
    public async void Exit()
    {
        if (_asking) return; if (_body.Child == null) { _ok = true; Close(); return; } _asking = true;
        try
        {
            var f = new Fields(1); f.Text("p", "كلمة مرور مستخدم معتمد للخروج", pass: true); var d = new Form("خروج من المحطة", 420, "خروج", () => { string p = ((TextBox)f.Ctl["p"]).Text ?? ""; return (_auto ? Session.AnyBoss(p) : Session.VerifyPassword(p)) ? Task.CompletedTask : throw new Data.FinError("كلمة المرور غلط أو مش من حساب معتمد — المحطة لسه مقفولة."); }) { Topmost = true }; d.Body.Children.Add(f);
            if (await d.Ask(this)) { _ok = true; Close(); } else Focus1();
        }
        finally { _asking = false; }
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", App_ = "VeneziaErpKiosk";
    public static bool AutoOn => HasRun(App_); public static bool Auto(bool on, string station) => SetRun(App_, on, $"--kiosk \"--station={station}\"");
    public static bool HasRun(string name) { if (!OperatingSystem.IsWindows()) return false; try { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue(name) != null; } catch { return false; } }
    /// <summary>الفتح مع ويندوز (HKCU — مش محتاج أدمن).</summary>
    public static bool SetRun(string name, bool on, string args)
    {
        if (!OperatingSystem.IsWindows()) return false; try { using var k = Registry.CurrentUser.CreateSubKey(RunKey); if (on) k.SetValue(name, $"\"{Environment.ProcessPath}\" {args}"); else k.DeleteValue(name, false); return true; } catch { return false; }
    }
}
