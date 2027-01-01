using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;

namespace VeneziaErp;

public partial class MainWindow : Window
{
    // تعريف شاشة: أعمدتها (من البايثون) + مصدر بياناتها
    private record Col(string Title, string Width);
    private record ScreenDef(string Name, Col[] Columns, Func<List<string[]>>? Data);

    // الدورات وشاشاتها — الأسماء والأعمدة من مصدر البايثون (RTL: الكود يمين)
    private readonly Dictionary<string, ScreenDef[]> _cycles = new();
    internal event Action? LoggedIn;
    private string _activeCycle = HomeCycle;
    private string _activeScreen = "فواتير المبيعات المحلية";

    private static Col[] InvoiceCols() => new[]
    {
        new Col("كود","90"), new Col("اسم العميل","*"), new Col("التاريخ","120"),
        new Col("عدد الأصناف","120"), new Col("الإجمالي (ج.م)","150"), new Col("الحالة","130")
    };

    public MainWindow()
    {
        AvaloniaXamlLoader.Load(this);
        Title = AppInfo.Title;
        // الشاشة الصغيرة: أسماء الشاشات صفين بس (وبسكرول) والباقي للجدول؛ وأقل من المقاس المقروء يطلع سكرول للنافذة كلها
        MinWidth = 640; MinHeight = 420; var tabs = this.FindControl<ScrollViewer>("TabScroll")!; var body = this.FindControl<DockPanel>("Body")!;
        _mark = new Border { Padding = new Avalonia.Thickness(0, 170, 0, 0), IsHitTestVisible = false, Child = Ui.Watermark() }; Content = null; var zoom = new LayoutTransformControl { Child = body }; Content = new Panel { Children = { Fit.Scroll(zoom, 940, 560), _mark } };
        // شاشة صغيرة (زي 1024×768): الكل بيتصغّر سنة والترويسة والكروت بترفع، عشان الجدول ياخد المساحة (طلب المستخدم 1-1-2027)
        SizeChanged += (_, e) => { double w = e.NewSize.Width, h = e.NewSize.Height, s = Math.Clamp(Math.Min(w / 1240, h / 860), .88, 1); zoom.LayoutTransform = s < .995 ? new Avalonia.Media.ScaleTransform(s, s) : null; h /= s; tabs.MaxHeight = h < 600 ? 66 : h < 860 ? 128 : 190; if (_prow != null) _prow.IsVisible = w / s >= 1330; foreach (var b in this.FindControl<WrapPanel>("CycleBar")!.Children.OfType<Button>()) { bool nr = w / s < 1260; b.Padding = nr ? new Avalonia.Thickness(8, 5) : new Avalonia.Thickness(13, 6); b.FontSize = nr ? 12.5 : 13.5; } bool c = h < 860; if (Ui.Compact != c) { Ui.Compact = c; Ui.CompactChanged?.Invoke(); } };
        // لو الاتصال فشل (SQL Server مش موصول/بيانات غلط) → نفتح شاشة الاتصال بدل ما البرنامج يقع.
        try
        {
            Data.Db.Init();
            Data.Db.SeedCatalog();   // الداتا الحقيقية (12,933 صنف + GS1 + 116 عميل) أول تشغيل — المعاملات تبدأ فاضية زي الأصل
        }
        catch (Exception ex)
        {
            _dbError = ex.Message.Length > 220 ? ex.Message[..220] : ex.Message;
            Opened += async (_, _) =>
            {
                var dlg = new ConnectionDialog();
                await dlg.ShowDialog(this);
            };
            Console.WriteLine("DB init failed: " + ex.Message);
        }
        BuildRegistry();
        BuildCycles(); BuildClock();
        ShowCycle(_activeCycle);

        // شاشة الاتصال مابتظهرش لحد (طلب المستخدم 1-1-2027): أول تشغيل بس، أو لوحدها لو السيرفر مش متوصل، أو من «الإعدادات» للمدير
        // F2 → تركيز البحث · F9 → شاشة الاتصال (لو القاعدة مش موصولة بس — غير كده من «الإعدادات»)
        KeyDown += async (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.F2) { if (IsFin(_activeCycle)) { if (this.FindControl<Panel>("TableHost")!.Children.OfType<FinPage>().FirstOrDefault() is { Tables.Count: > 0 } fp) fp.PickRows(); } }
            else if (e.Key == Avalonia.Input.Key.F9 && _dbError != "") await new ConnectionDialog().ShowDialog(this);
        };

        // خروج تلقائي لو الجهاز ساب من غير شغل — المدة من الإعدادات زي البايثون (idle_logout_min، الافتراضي ساعتين (طلب المستخدم 1-1-2027)، 0 = مقفول)
        // الحركة بتتحسب من أي شاشة في البرنامج (النوافذ الفرعية كمان)، عشان اللي بيكتب في تصريح ميتقفلش عليه
        var lastActive = System.DateTime.Now; void Touch() => lastActive = System.DateTime.Now;
        PointerMovedEvent.AddClassHandler<TopLevel>((_, _) => Touch(), Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, true);
        PointerPressedEvent.AddClassHandler<TopLevel>((_, _) => Touch(), Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, true);
        PointerWheelChangedEvent.AddClassHandler<TopLevel>((_, _) => Touch(), Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, true);
        KeyDownEvent.AddClassHandler<TopLevel>((_, _) => Touch(), Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, true);
        var idleTimer = new Avalonia.Threading.DispatcherTimer { Interval = System.TimeSpan.FromSeconds(30) };
        idleTimer.Tick += (_, _) => { if (Session.Current == null || KioskWindow.Open > 0) return; if (!Session.StillActive()) { SignOut("المدير أوقف الحساب ده"); return; } int mins = Data.Fin.IdleMinutes(); if (mins > 0 && (System.DateTime.Now - lastActive).TotalMinutes > mins) SignOut($"خروج أوتوماتيك بعد {mins} دقيقة من غير شغل"); };
        idleTimer.Start();
        // نسخة احتياطية أوتوماتيك: بعد الفتح بشوية وبعدين كل ساعة (زي البايثون)، في الخلفية عشان الشاشة ماتقفش
        void Backup() { if (Session.Current == null) return; string who = Session.Name; System.Threading.Tasks.Task.Run(() => Data.AutoBackup.Tick(who)); }
        var bkTimer = new Avalonia.Threading.DispatcherTimer { Interval = System.TimeSpan.FromHours(1) }; bkTimer.Tick += (_, _) => Backup(); bkTimer.Start(); LoggedIn += () => Avalonia.Threading.DispatcherTimer.RunOnce(Backup, System.TimeSpan.FromSeconds(8));
    }

    /// <summary>فتح شاشة معيّنة (للمعاينة): يختار الدورة والشاشة.</summary>
    public List<string> FinTabs() => this.FindControl<WrapPanel>("TabBar")!.Children.OfType<Button>().Select(b => b.Content as string ?? "").ToList();
    public IEnumerable<(string Cycle, string Screen)> AllScreens() => CycleOrder.Where(_cycles.ContainsKey).SelectMany(c => _cycles[c].Select(d => (c, d.Name)));
    public void OpenScreen(string cycle, string screen)
    {
        if (_cycles.ContainsKey(cycle)) { ShowCycle(cycle); ShowScreen(screen); }
    }

    private void BuildRegistry()
    {
        // المبيعات المحلية والنقدية والتصدير (Finance/MainWindow.Sales*.cs)
        foreach (var (cy, l) in new[] { (LocalCycle, LocalScreens()), (CashCycle, CashScreens()), (ExportCycle, ExportScreens()) }) _cycles[cy] = l.Select(x => new ScreenDef(x.Name, Array.Empty<Col>(), null)).ToArray();
        _cycles[HomeCycle] = HomeScreens().Select(s => new ScreenDef(s.Name, Array.Empty<Col>(), null)).ToArray();
        // المخازن
        _cycles[WhCycle] = WhScreens().Select(s => new ScreenDef(s.Name, Array.Empty<Col>(), null)).ToArray();
        // المالية — 32 شاشة (Finance/MainWindow.Finance.cs)
        _cycles[AdminCycle] = AdminScreens().Select(s => new ScreenDef(s.Name, Array.Empty<Col>(), null)).ToArray();
        _cycles[FinCycle] = FinScreens().Select(s => new ScreenDef(s.Name, Array.Empty<Col>(), null)).ToArray();
        // التكاليف — بالمنطق المتحقّق
        _cycles[CostCycle] = CostScreens().Select(s => new ScreenDef(s.Name, Array.Empty<Col>(), null)).ToArray();
        // الشؤون والعيادة والعهد والبوابة (Finance/MainWindow.Hr*.cs)
        foreach (var (cy, l) in new[] { (HrCycle, HrScreens()), (ItCycle, ItScreens()), (ClinicCycle, ClinicScreens()), (GateCycle, GateScreens()), (TaxCycle, TaxScreens()) })
            _cycles[cy] = l.Select(s => new ScreenDef(s.Name, Array.Empty<Col>(), null)).ToArray();
    }

    private static readonly string[] CycleOrder =
        { HomeCycle, "المبيعات المحلية","النقدية","التصدير","المخازن","المالية","التكاليف", HrCycle, ItCycle, ClinicCycle, GateCycle, TaxCycle, AdminCycle };

    private void BuildCycles()
    {
        var bar = this.FindControl<WrapPanel>("CycleBar")!;
        bar.Children.Clear();
        foreach (var name in CycleOrder)
        {
            var b = new Button { Content = name };
            b.Classes.Add("cyc");
            if (name == _activeCycle) b.Classes.Add("on");
            var cycleName = name;
            b.Click += (_, _) => ShowCycle(cycleName);
            bar.Children.Add(b);
        }
    }

    /// <summary>القاعدة مش موصولة: بنقول كده بوضوح ونسيب زرار «الاتصال» شغّال، بدل ما البرنامج يقفل لوحده.</summary>
    string _dbError = ""; Control? _mark;
    private void ShowCycle(string cycle)
    {
        _activeCycle = cycle;
        if (_dbError != "")
        {
            var host = this.FindControl<Panel>("TableHost")!; host.Children.Clear();
            var cb = Ui.Btn("⚙ إعدادات الاتصال (F9)", "primary", async () => await new ConnectionDialog().ShowDialog(this));
            host.Children.Add(LoginArt(new Border { Width = 560, Background = Brushes.White, CornerRadius = new Avalonia.CornerRadius(18), Padding = new Avalonia.Thickness(28), Child = new StackPanel { Spacing = 12, Children = { Ui.Text("⚠ البرنامج مش قادر يوصل لقاعدة البيانات", 19, "#B91C1C", true), Ui.Text(_dbError, 13, "#4A5568"), Ui.Text("راجع بيانات السيرفر من زرار الاتصال، احفظ، وبعدها اقفل البرنامج وافتحه تاني.", 14, bold: true), cb } } }));
            Bare(true);
            return;
        }
        // تحديث تمييز الدورة
        foreach (var child in this.FindControl<WrapPanel>("CycleBar")!.Children)
            if (child is Button b) { b.Classes.Remove("on"); if ((string)b.Content! == cycle) b.Classes.Add("on"); }
        var screens = _cycles.TryGetValue(cycle, out var s) ? s : Array.Empty<ScreenDef>();
        if (IsFin(cycle))      // الشاشات المسموحة للمستخدم بس
        {
            Data.Fin.EnsureWarehouses();
            screens = screens.Where(s => FinVisible(s.Name)).ToArray();
        }
        _activeScreen = screens.Length > 0 ? screens[0].Name : "";
        BuildTabs(screens);
        ShowScreen(_activeScreen); Bare(Session.Current == null && IsFin(cycle));
    }

    private void BuildTabs(ScreenDef[] screens)
    {
        var bar = this.FindControl<WrapPanel>("TabBar")!;
        bar.Children.Clear();
        foreach (var sc in screens)
        {
            if (sc.Name == "سجل الموردين الموحّد") bar.Children.Add(new TextBlock { Text = FinSub + " ‹", FontWeight = FontWeight.Bold, FontSize = 12.5, Foreground = new SolidColorBrush(Color.Parse("#92400E")), VerticalAlignment = VerticalAlignment.Center, Margin = new Avalonia.Thickness(6, 0, 6, 6) });
            if (_activeCycle == CostCycle && CostList().FirstOrDefault(x => x.Name == sc.Name) is { Sub: { Length: > 0 } sub }) bar.Children.Add(new TextBlock { Text = sub + " ‹", FontWeight = FontWeight.Bold, FontSize = 12.5, Foreground = new SolidColorBrush(Color.Parse("#9D174D")), VerticalAlignment = VerticalAlignment.Center, Margin = new Avalonia.Thickness(6, 0, 6, 6) });
            var b = new Button { Content = sc.Name, Margin = new Avalonia.Thickness(0, 0, 6, 6) };
            b.Classes.Add("tab");
            if (sc.Name == _activeScreen) b.Classes.Add("on");
            var scName = sc.Name;
            b.Click += (_, _) => ShowScreen(scName);
            bar.Children.Add(b);
        }
        if (Session.Current != null)
        {
            var u = new Button { Content = $"👤 {(Session.Current.FullName != "" ? Session.Current.FullName : Session.Name)} — خروج ↩", Margin = new Avalonia.Thickness(0, 0, 6, 6) };
            u.Classes.Add("tab"); u.Click += async (_, _) => { if (await ConfirmAsync("تسجيل خروج", "متأكد إنك عايز تخرج من حسابك؟")) SignOut("خروج"); }; bar.Children.Add(u);
        }
    }

    /// <summary>خروج: يتسجل في سجل الحركات، ويقفل أي نافذة مفتوحة تبع المستخدم ده.</summary>
    internal void SignOut(string why)
    {
        if (Session.Current == null) return;
        Data.Fin.Audit("تسجيل خروج", "", why, Session.Name);
        foreach (var w in OwnedWindows.ToList()) w.Close();
        Session.Current = null; ShowCycle(_activeCycle);
    }

    private void ShowScreen(string screen)
    {
        _activeScreen = screen;
        foreach (var child in this.FindControl<WrapPanel>("TabBar")!.Children)
            if (child is Button b) { b.Classes.Remove("on"); if ((string)b.Content! == screen) { b.Classes.Add("on"); Avalonia.Threading.Dispatcher.UIThread.Post(() => b.BringIntoView(), Avalonia.Threading.DispatcherPriority.Background); } }

        // كل الأقسام: شاشات كاملة (بانر/كروت/فلاتر/أدوات/جدول) بالدخول والصلاحيات
        var fh = this.FindControl<Panel>("TableHost")!; fh.Children.Clear(); fh.Children.Add(screen == "" && Session.Current != null ? Ui.Text("🔒 مالكش صلاحية على شاشات القسم ده — كلّم مدير النظام.", 16, "#92400E", true) : BuildFinance(screen)); Bell();
    }

    // ======================= شجرة التوجيه الحسابي (نقل AccountTreePage) =======================
    private record AcctTag(long Id, string Name, bool Active, bool IsMain, long ParentId);

    private async Task<string?> PromptText(string title, string label, string initial = "")
    {
        var tb = new TextBox { Text = initial, MinWidth = 320 };
        string? result = null;
        var dlg = new Window { Title = title, Width = 420, SizeToContent = SizeToContent.Height, FlowDirection = FlowDirection.RightToLeft, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var ok = new Button { Content = "موافق", Background = new SolidColorBrush(Color.Parse("#16A34A")), Foreground = Brushes.White };
        var cancel = new Button { Content = "إلغاء", Margin = new Thickness(8, 0, 0, 0) };
        ok.Click += (_, _) => { result = tb.Text; dlg.Close(); };
        cancel.Click += (_, _) => { result = null; dlg.Close(); };
        var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        btns.Children.Add(ok); btns.Children.Add(cancel);
        dlg.Content = new StackPanel { Margin = new Thickness(20), Children = { new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 8) }, tb, btns } };
        ok.IsDefault = true; cancel.IsCancel = true; dlg.Opened += (_, _) => { tb.Focus(); tb.SelectAll(); };   // المؤشر في الخانة على طول، وEnter = موافق وEsc = إلغاء
        await dlg.ShowDialog(this);
        return result;
    }

    private async Task<bool> ConfirmAsync(string title, string msg, string yesText = "نعم", string noText = "إلغاء", string color = "#C0392B")
    {
        bool yes = false;
        var dlg = new Window { Title = title, Width = 440, SizeToContent = SizeToContent.Height, FlowDirection = FlowDirection.RightToLeft, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var ok = new Button { Content = yesText, Background = new SolidColorBrush(Color.Parse(color)), Foreground = Brushes.White };
        var cancel = new Button { Content = noText, Margin = new Thickness(8, 0, 0, 0) };
        ok.Click += (_, _) => { yes = true; dlg.Close(); };
        cancel.Click += (_, _) => { yes = false; dlg.Close(); }; cancel.IsCancel = true;
        // Enter = نعم (طلب المستخدم). في الحذف والإلغاء المؤشر على «إلغاء» عشان Enter بالغلط مايمسحش حاجة
        bool risky = System.Text.RegularExpressions.Regex.IsMatch(title + " " + msg, "حذف|تحذف|هيتحذف|مسح|تمسح|هيتمسح|إلغاء|تلغي|هيتلغي"); var opened = System.DateTime.MaxValue; dlg.Opened += (_, _) => { opened = System.DateTime.Now; (risky ? cancel : ok).Focus(); };
        dlg.AddHandler(KeyDownEvent, (_, e) => { if (e.Key == Avalonia.Input.Key.Enter && (System.DateTime.Now - opened).TotalMilliseconds < 250) e.Handled = true; }, Avalonia.Interactivity.RoutingStrategies.Tunnel);   // نفس الدوسة اللي فتحت الرسالة ماتردش عليها
        var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        btns.Children.Add(ok); btns.Children.Add(cancel);
        dlg.Content = new StackPanel { Margin = new Thickness(20), Children = { new TextBlock { Text = msg, TextWrapping = TextWrapping.Wrap }, btns } };
        await dlg.ShowDialog(this);
        return yes;
    }

    private async Task InfoAsync(string msg)
    {
        var dlg = new Window { Title = "تنبيه", Width = 400, SizeToContent = SizeToContent.Height, FlowDirection = FlowDirection.RightToLeft, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var ok = new Button { Content = "تمام", Margin = new Thickness(0, 12, 0, 0) };
        ok.Click += (_, _) => dlg.Close(); ok.IsDefault = ok.IsCancel = true; dlg.Opened += (_, _) => ok.Focus();
        dlg.Content = new StackPanel { Margin = new Thickness(20), Children = { new TextBlock { Text = msg, TextWrapping = TextWrapping.Wrap }, ok } };
        await dlg.ShowDialog(this);
    }

    private static void OpenFile(string path)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }

}
