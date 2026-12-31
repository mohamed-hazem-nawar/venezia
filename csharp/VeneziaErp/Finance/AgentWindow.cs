using System.Text;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using VeneziaErp.Data;
using Eta = VeneziaErp.Data.Fin.Eta;

namespace VeneziaErp;

/// <summary>وسيط التوقيع (agent_window.py): على جهاز التوكن بس — بيلقط الطابور كل 30 ثانية، يمضي ويبعت ويحدّث الحالة. الشركة والبيئة من شاشة «الفواتير الإلكترونية».</summary>
public sealed class AgentWindow : Window
{
    static AgentWindow? _one; public static AgentWindow Open() { if (_one == null) { _one = new AgentWindow(false, false); _one.Show(); } else { _one.Show(); _one.WindowState = WindowState.Normal; _one.Activate(); } return _one; }
    readonly TextBlock _state = Ui.Text("", 15, bold: true), _acc = Ui.Text("", 13), _cnt = Ui.Text("", 13, "#475569"); readonly TextBox _log = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 240 }; readonly Button _run; readonly CheckBox _win; readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromSeconds(30) }; readonly bool _alone; bool _busy, _quit; TrayIcon? _tray; public bool Running { get; private set; } string? _pin; public string LogText => _log.Text ?? "";
    public AgentWindow(bool alone, bool minimized)
    {
        _alone = alone; Title = "وسيط التوقيع — الفاتورة الإلكترونية"; Width = 760; Height = 620; FlowDirection = FlowDirection.RightToLeft; Background = Ui.C("#F1F5F9"); WindowStartupLocation = WindowStartupLocation.CenterScreen; _run = Ui.Btn("▶ تشغيل", "green", () => { if (Running) Stop(); else Start(); }); _win = new CheckBox { Content = "يشتغل لوحده أول ما ويندوز يقوم (جهاز التوكن)", IsChecked = KioskWindow.HasRun("VeneziaErpAgent"), IsVisible = OperatingSystem.IsWindows() }; _win.IsCheckedChanged += (_, _) => Log(KioskWindow.SetRun("VeneziaErpAgent", _win.IsChecked == true, "--agent --minimized") ? _win.IsChecked == true ? "هيشتغل مع ويندوز ✓" : "اتلغى الفتح التلقائي" : "ويندوز رفض تسجيل الفتح التلقائي");
        var b = new WrapPanel(); foreach (var x in new Control[] { _run, Ui.Btn("فحص دلوقتي", "", () => _ = Tick(true)), Ui.Btn("🔑 باسورد التوكن", "", async () => { if (await AskPin() is { } w) { _pin = w; Log("اتسجّل باسورد التوكن"); Paint(); } }), Ui.Btn("فحص التوكن", "", async () => { try { var s = Prof(); Log(await Task.Run(() => Eta.CheckToken(s))); } catch (Exception e) { Log("⚠ " + e.Message); } }) }) { x.Margin = new Thickness(0, 0, 8, 6); b.Children.Add(x); }
        Content = new ScrollViewer { Content = new StackPanel { Margin = new Thickness(20), Spacing = 10, Children = { Ui.Text("وسيط التوقيع", 20, bold: true), Ui.Hint("بيلقط الفواتير والمرتجعات اللي اتدوس لها «إرسال للضرائب» من أي جهاز، يمضيها بالتوكن اللي في الجهاز ده، ويبعتها، ويحدّث حالتها. شغّله على جهاز التوكن بس."), new Border { Background = Brushes.White, CornerRadius = new CornerRadius(10), Padding = new Thickness(14), Child = _acc }, _state, b, _cnt, _log, _win } } };
        _t.Tick += (_, _) => _ = Tick(false); Closing += (_, e) => { if (Running && !_quit) { e.Cancel = true; if (_tray != null) Hide(); else WindowState = WindowState.Minimized; Log("لسه شغال في الخلفية"); } }; Closed += (_, _) => { _t.Stop(); _tray?.Dispose(); if (_one == this) _one = null; }; Opened += (_, _) => Boot(minimized);
    }
    void Boot(bool min)
    {
        if (_alone) try { Db.Init(); using (new Fin.Sess()) { } } catch (Exception e) { Log("مفيش اتصال بقاعدة البيانات — بيعيد المحاولة… " + e.Message); DispatcherTimer.RunOnce(() => Boot(min), TimeSpan.FromSeconds(10)); return; }
        try { _tray = new TrayIcon { ToolTipText = "وسيط التوقيع", Icon = Icon ?? new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://VeneziaErp/assets/venezia_v.ico"))) }; var m = new NativeMenu(); var o = new NativeMenuItem("فتح"); o.Click += (_, _) => { Show(); Activate(); }; var q = new NativeMenuItem("خروج"); q.Click += (_, _) => Quit(); m.Add(o); m.Add(q); _tray.Menu = m; _tray.Clicked += (_, _) => { Show(); Activate(); }; _tray.IsVisible = true; } catch (Exception e) { Console.WriteLine("tray: " + e.Message); _tray = null; }
        Paint(); if (_alone) Start(); if (min) { if (_tray != null) Hide(); else WindowState = WindowState.Minimized; }
    }
    public void Quit() { _quit = true; Stop(); Close(); }
    static Eta.Acc Prof() { var t = Eta.Target(); if (t.Company == "") throw new FinError("اختار الشركة من شاشة «الفواتير الإلكترونية» الأول"); return Eta.Profile(t.Company, t.Env); }
    void Paint()
    {
        try { var s = Prof(); _acc.Text = $"{s.Name}\nالمُصدر: {s["issuer_name"]} — {s["issuer_rin"]} — نشاط {s["activity_code"]}\nClient ID: {(s["client_id"] != "" ? "✓ محفوظ" : "✗ مش موجود")} — Secret: {(s["secret_enc"] != "" ? "✓ محفوظ" : "✗ مش موجود")} — باسورد التوكن: {(s["pin_enc"] != "" || _pin != null ? "✓" : "هيتسأل عنه")}"; _acc.Foreground = Ui.C(s.Ready ? "#15803D" : "#B91C1C"); _state.Text = Running ? $"شغال ✓ — {(s.Prod ? "🔴 فعلي" : "🧪 تجريبي")} — بيفحص كل 30 ثانية" : "متوقف"; } catch (Exception e) { _acc.Text = e.Message; _acc.Foreground = Ui.C("#B91C1C"); _state.Text = Running ? "شغال ✓" : "متوقف"; }
        _state.Foreground = Ui.C(Running ? "#15803D" : "#B91C1C"); _run.Content = Running ? "⏹ إيقاف" : "▶ تشغيل"; try { _cnt.Text = $"في الانتظار أو مستنية رد: {Eta.Pending()}"; } catch { }
    }
    public void Start() { Running = true; _t.Start(); Log("الوسيط اشتغل"); Paint(); _ = Tick(false); } public void Stop() { if (!Running) return; Running = false; _t.Stop(); Log("الوسيط وقف"); Paint(); }
    void Log(string m) { string s = LogText + $"[{DateTime.Now:HH:mm:ss}] {m}\n"; _log.Text = s.Length > 40000 ? s[^30000..] : s; _log.CaretIndex = _log.Text.Length; }
    async Task<string?> AskPin()
    {
        if (!IsVisible) { Show(); Activate(); } var f = new Fields(1); f.Text("p", "باسورد التوكن", pass: true); f.Check("s", "احفظه مشفّر على الجهاز ده (عشان الوسيط يشتغل لوحده)", false); var d = new Form("باسورد التوكن", 440, "تمام", () => f.S("p") == "" ? throw new FinError("اكتب الباسورد") : Task.CompletedTask); d.Body.Children.Add(Ui.Hint("اكتبه بحرص — كذا محاولة غلط بتقفل التوكن.")); d.Body.Children.Add(f); if (!await d.Ask(this)) return null; string w = f.S("p"); if (f.B("s")) { var s = Prof(); s.Pin = w; Eta.Save(s); } return w;
    }
    public async Task Tick(bool manual)
    {
        if (_busy) return; _busy = true; try
        {
            Eta.Acc s; try { if (Eta.Pending() == 0) { if (manual) Log("مفيش حاجة في الانتظار"); return; } s = Prof(); } catch (Exception e) { Log("⚠ " + e.Message); return; }
            string? pin = _pin ?? (s["pin_enc"] != "" ? s.Pin : null); if (pin == null) { pin = await AskPin(); if (pin == null) { Log("اتلغى — مفيش باسورد توكن"); Stop(); return; } _pin = pin; }
            void L(string m) => Dispatcher.UIThread.Post(() => Log(m)); try { await Task.Run(() => { Eta.SendQueued(s, pin, L); Eta.Refresh(s, L); }); }
            catch (Eta.PinError e) { _pin = null; var c = Eta.Get(s.Name); c.Pin = ""; Eta.Save(c); Stop(); Log("⚠ " + e.Message + "\nالوسيط وقف عشان التوكن مايتقفلش. اكتب الباسورد الصح من «باسورد التوكن» وشغّله تاني."); } catch (Exception e) { Log("⚠ " + e.Message); }
        }
        finally { _busy = false; Paint(); }
    }
}
