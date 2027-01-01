using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using VeneziaErp.Data;
using Adm = VeneziaErp.Data.Fin.Adm;
using Hm = VeneziaErp.Data.Fin.Home;

namespace VeneziaErp;

/// <summary>شريط الساعة والتاريخ والهجري ورمضان والصلاة (topbar.py) + صفحة «الرئيسية» (Dashboard في main_window.py) — لكل المستخدمين.</summary>
public partial class MainWindow
{
    public const string HomeCycle = "الرئيسية";
    static readonly string[] SalesDash = { "inv_view", "inv_edit", "permits", "permit_approve", "cash_sales", "export_sales", "invoice_issue", "delivery_review", "reports", "warehouse_issue", "price_bulk" };
    List<(string Name, string[] Perms, Func<Control> Build)> HomeScreens() => new() { (HomeCycle, Array.Empty<string>(), HomeScreen) };

    // ------------------------------------------------------------------ الشريط العلوي
    Control? _clock; readonly Dictionary<string, TextBlock> _ck = new(); readonly List<TextBlock> _pray = new(); Control? _ram, _nextp, _prow; DateOnly? _ckDay; int _ckTick;
    public string ClockText => string.Join(" | ", _ck.Select(x => $"{x.Key}: {x.Value.Text}")) + " | " + string.Join(" · ", _pray.Select(x => x.Text));
    void BuildClock()
    {
        var w = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        Border Chip(string k, string icon, string title, string tint, string color, double min)
        {
            var v = Ui.Text("—", 12.5, color, true); v.MinWidth = min; v.TextWrapping = TextWrapping.NoWrap; _ck[k] = v; var b = new Border { Background = Ui.C(tint), BorderBrush = Ui.C("#33" + color[1..]), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 2), Margin = new Thickness(3, 1), Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { Ui.Text(icon, 12.5), Ui.Text(title, 11, "#64748B"), v } } }; w.Children.Add(b); return b;
        }
        Chip("clock", "🕐", "", "#FDF2F4", "#7A1026", 76); Chip("date", "📅", "", "#EEF2FF", "#4338CA", 0); Chip("hijri", "🌙", "", "#ECFDF5", "#047857", 0); _ram = Chip("ram", "🕌", "باقي على رمضان", "#FFFBEB", "#B45309", 62); _nextp = Chip("next", "🤲", "الصلاة الجاية", "#FAF5FF", "#7C3AED", 120); _nextp.IsVisible = false;
        var pr = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var n in Islamic.Prayers) { var t = Ui.Text(n, 11.5, "#334155", true); t.TextWrapping = TextWrapping.NoWrap; _pray.Add(t); pr.Children.Add(new Border { Background = Ui.C("#F8FAFC"), BorderBrush = Ui.C("#E3E8EF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 2), Margin = new Thickness(2, 1), Child = t }); } w.Children.Add(_prow = pr);
        _clock = new Border { Background = Brushes.White, BorderBrush = Ui.C("#E3E8EF"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(6, 2), Child = w, [DockPanel.DockProperty] = Dock.Top }; this.FindControl<DockPanel>("Body")!.Children.Insert(0, _clock);
        TickClock(DateTime.Now); var tm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; tm.Tick += (_, _) => { TickClock(DateTime.Now); if (++_ckTick % 5 == 0) { bool r = _ram!.IsVisible; _ram.IsVisible = !r; _nextp!.IsVisible = r; } }; tm.Start();   // رمضان والصلاة الجاية بيتبادلوا كل 5 ثواني زي البايثون
    }
    public void TickClock(DateTime now)
    {
        _ck["clock"].Text = $"{(now.Hour % 12 == 0 ? 12 : now.Hour % 12)}:{now:mm:ss} {(now.Hour < 12 ? "ص" : "م")}"; var d = DateOnly.FromDateTime(now);
        if (_ckDay != d) { if (_ckDay != default && _activeScreen == "الرئيسية" && Session.Current != null) Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (_activeScreen == "الرئيسية") ShowScreen(_activeScreen); }); /* نص الليل: الرئيسية تتحدّث لليوم الجديد */ _ckDay = d; _ck["date"].Text = Islamic.DateText(d); _ck["hijri"].Text = Islamic.HijriText(d); _ck["ram"].Text = Islamic.RamadanText(d); var l = Islamic.Times(d); for (int i = 0; i < 5; i++) _pray[i].Text = $"{Islamic.Prayers[i]} {Islamic.T12(l[i])}"; ToolTip.SetTip(_nextp!, string.Join("\n", _pray.Select(x => x.Text))); }
        var (n, left) = Islamic.Next(now); _ck["next"].Text = $"{n} بعد {(int)left.TotalHours:00}:{left.Minutes:00}:{left.Seconds:00}";
    }

    // ------------------------------------------------------------------ الرئيسية
    static Border HCard(Control c) => new() { Background = Brushes.White, BorderBrush = Ui.C("#E3E8EF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 12), Child = c };
    static Grid Cols(int n, IEnumerable<Control> items) { var g = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(",", Enumerable.Repeat("*", n))) }; int i = 0; foreach (var c in items) { if (i % n == 0) g.RowDefinitions.Add(new RowDefinition(GridLength.Auto)); Grid.SetColumn(c, i % n); Grid.SetRow(c, i++ / n); c.Margin = new Thickness(5); g.Children.Add(c); } return g; }
    string CycleOf(string screen) => AllScreens().FirstOrDefault(x => x.Screen == screen).Cycle ?? "";
    Control HomeScreen()
    {
        var me = Adm.Me(); string full = me.S("full") != "" ? me.S("full") : me.S("username"), job = me.S("job") != "" ? me.S("job") : me.B("admin") ? "مدير النظام" : "موظف"; var today = Fin.Today; var root = new StackPanel { Spacing = 10, Margin = new Thickness(2, 0, 12, 12) };
        // ---- الترحيب: صورة/حروف + اسم + تاريخ + رمضان
        Control av; try { if (me.S("photo") == "") throw new FormatException(); av = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(28), Background = new ImageBrush(new Bitmap(new MemoryStream(Convert.FromBase64String(me.S("photo"))))) { Stretch = Stretch.UniformToFill } }; }
        catch { var ini = Ui.Text(string.Concat(full.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(x => x[0])), 20, "#115E59", true); ini.HorizontalAlignment = HorizontalAlignment.Center; av = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(28), Background = Ui.C("#CCFBF1"), Child = ini }; }
        var hi = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0), Children = { Ui.Text($"{(DateTime.Now.Hour < 12 ? "صباح الخير" : "مساء الخير")} يا {full} 👋", 19, "#0F172A", true), Ui.Text(job, 13, "#0F766E", true) } };
        var dt = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Text($"📅 {Islamic.DateText(today)}   ·   🌙 {Islamic.HijriText(today)}", 13.5, "#475569"), Ui.Text("🕌 " + (Islamic.InRamadan(today) ? "نحن في رمضان المبارك" : $"باقي على رمضان {Islamic.DaysToRamadan(today)} يوم"), 13.5, "#B45309", true) } };
        var hd = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") }; hd.Children.Add(av); Grid.SetColumn(hi, 1); hd.Children.Add(hi); Grid.SetColumn(dt, 2); hd.Children.Add(dt); root.Children.Add(HCard(hd));
        // ---- الشغل اللي مستنيك
        var todo = new StackPanel { Spacing = 4 }; root.Children.Add(HCard(new StackPanel { Spacing = 6, Children = { Ui.Text("🔔 الشغل اللي مستنيك", 15.5, "#0F172A", true), todo } }));
        bool sales = Session.Has(SalesDash); var body = new StackPanel { Spacing = 10 }; root.Children.Add(body); ChartBox? act = null, ch = null; string mode = "سنوي"; var kp = new StackPanel(); var top = new StackPanel { Spacing = 6 }; FilterTable? rec = null; var recId = new Dictionary<string, long>();
        static Control Two(Control a, Control b) { var g = new Grid(); g.Children.Add(a); g.Children.Add(b); bool? w = null; void L(bool two) { if (w == two) return; w = two; g.ColumnDefinitions = new ColumnDefinitions(two ? "2*,*" : "*"); g.RowDefinitions = new RowDefinitions("Auto,Auto"); Grid.SetColumn(b, two ? 1 : 0); Grid.SetRow(b, two ? 0 : 1); b.Margin = two ? new Thickness(10, 6, 0, 6) : new Thickness(0, 6); } L(true); g.SizeChanged += (_, e) => L(e.NewSize.Width >= 900); return g; }
        if (!sales) body.Children.Add(act = new ChartBox("نشاطك آخر 14 يوم", "عدد العمليات اللي سجّلتها في البرنامج", new[] { ChartBox.Kind.Column, ChartBox.Kind.Line, ChartBox.Kind.Bar }, 260, v => v.ToString("0")));
        else
        {
            body.Children.Add(kp); ch = new ChartBox("المبيعات", $"بالجنيه المصري · {today.Year} (بعد المرتجعات)", new[] { ChartBox.Kind.Column, ChartBox.Kind.Line, ChartBox.Kind.Area, ChartBox.Kind.Cumulative }, 250); var seg = new WrapPanel { Margin = new Thickness(6, 0) };
            void Seg() { seg.Children.Clear(); foreach (var m in new[] { "سنوي", "ربع سنوي", "شهري" }) { string k = m; seg.Children.Add(Ui.Btn(k, k == mode ? "primary" : "", () => { mode = k; Seg(); ch!.Set(Hm.Series(mode), ChartBox.Blue, "المبيعات"); })); } seg.Children.Add(Ui.Btn("تصدير Excel", "excel", () => ExportTable($"المبيعات {mode}", new[] { "الفترة", "صافي المبيعات (ج.م)" }, Hm.Series(mode).Select(x => new[] { x.Item1, Ui.Money(x.Item2) }).ToList(), new[] { false, true }))); } Seg();
            var tc = HCard(new StackPanel { Spacing = 8, Children = { Ui.Text("الأصناف الأكثر مبيعًا الشهر ده", 15.5, "#0F172A", true), top, Ui.Btn("تصدير Excel", "excel", () => ExportTable("الأصناف الأكثر مبيعًا", new[] { "الصنف", "الكمية م²" }, Adm.TopItems(50, new(today.Year, today.Month, 1)).Select(x => new[] { x.Item1, Ui.Money(x.Item2) }).ToList(), new[] { false, true })) } }); tc.VerticalAlignment = VerticalAlignment.Top;
            body.Children.Add(Two(new StackPanel { Children = { ch, seg } }, tc));
            rec = new FilterTable(new List<FilterTable.Col> { new("رقم الفاتورة", 120), new("العميل", 260), new("التاريخ", 110), new("النوع", 90), new("الدفع", 80), new("الإجمالي", 150), new("حالة الضرائب", 150) }) { Height = 300, ShowSearch = false }; rec.NumericColumns.Add(5); rec.RowActivated += c => { if (recId.TryGetValue(c[0], out var id)) Safe(async () => { await new InvoiceForm(id, true, this).ShowDialog(this); }); };
            body.Children.Add(HCard(new StackPanel { Spacing = 8, Children = { Ui.Text("آخر الفواتير", 15.5, "#0F172A", true), rec, Ui.Hint("دوسة مرتين على الفاتورة تفتحها للمعاينة.") } }));
        }
        Control Kpi(string t, string v, string sub, string sc, string c) => HCard(new StackPanel { Spacing = 3, Children = { Ui.Text(t, 13, "#475569"), Ui.Text(v, 21, c, true), Ui.Text(sub, 12.5, sc, true) } });
        void Load()
        {
            try
            {
                todo.Children.Clear(); var al = Hm.Alerts(FinVisible); if (al.Count == 0) todo.Children.Add(Ui.Text("✓ مفيش حاجة مستنياك دلوقتي — كل الشغل ماشي", 13.5, Green, true));
                else { todo.Children.Add(Ui.Hint("دوس على أي كارت يفتحلك الشاشة بتاعته")); todo.Children.Add(Cols(3, al.Select(a => { var n = Ui.Text(a.Count.ToString("N0"), 21, a.Color, true); var t = Ui.Text($"{a.Icon}  {a.Title}", 13, "#1E293B", true); Grid.SetColumn(n, 1); n.Margin = new Thickness(10, 0, 0, 0); var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { t, n } }; var b = Ui.Btn("", "", () => OpenScreen(CycleOf(a.Page), a.Page)); b.Content = g; b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.MinHeight = 56; b.BorderBrush = Ui.C("#59" + a.Color[1..]); b.Background = Ui.C("#14" + a.Color[1..]); return (Control)b; }))); }
                if (act != null) act.Set(Hm.Activity(Session.Name), ChartBox.Blue, "العمليات");
                if (!sales) return; var s = Hm.Load(); kp.Children.Clear();
                kp.Children.Add(Cols(4, new[] { Kpi("مبيعات النهارده", Ui.Money(s.Today) + " ج.م", s.Pct is { } p ? $"{(p >= 0 ? "▲" : "▼")} {Math.Abs(p):0}% عن امبارح" : "—", (s.Pct ?? 0) >= 0 ? Green : Red, "#0F766E"), Kpi("فواتير النهارده", $"{s.Inv:N0} فاتورة", $"{s.Sent:N0} مرسلة للضرائب" + (s.Pending > 0 ? $" · {s.Pending:N0} في الانتظار" : ""), "#475569", "#2563EB"), Kpi("عملاء اتعاملوا الشهر ده", $"{s.Cust:N0} عميل", $"{(s.CustDiff >= 0 ? "▲" : "▼")} {Math.Abs(s.CustDiff):N0} عن الشهر اللي فات", s.CustDiff >= 0 ? Green : Red, "#7C3AED"), Kpi("أصناف قاربت على النفاد", $"{s.Low:N0} صنف", $"رصيد أقل من {s.LowLimit} م²", "#B45309", "#C2410C") }));
                ch!.Set(Hm.Series(mode), ChartBox.Blue, "المبيعات"); top.Children.Clear(); var ti = Adm.TopItems(5, new(today.Year, today.Month, 1)); double mx = Math.Max(1, ti.Select(x => x.Item2).DefaultIfEmpty().Max()); if (ti.Length == 0) top.Children.Add(Ui.Hint("لسه مفيش مبيعات الشهر ده"));
                foreach (var (n, q) in ti) { var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") }; var a = Ui.Text(n, 12.5, bold: true); var v = Ui.Text(Ui.Money(q) + " م²", 12.5, "#64748B"); Grid.SetColumn(v, 1); g.Children.Add(a); g.Children.Add(v); top.Children.Add(g); top.Children.Add(new ProgressBar { Minimum = 0, Maximum = mx, Value = Math.Max(0, q), Height = 7 }); }
                var l = Hm.Recent(); recId.Clear(); foreach (var r in l) recId[r.S("number")] = r.L("id"); rec!.SetData(l.Select(r => new[] { r.S("number"), r.S("cust"), r.S("date"), r.S("kind") == "return" ? "مرتجع" : r.S("cur") == "USD" ? "تصدير" : "محلية", r.S("pay"), (r.S("cur") == "USD" ? "$ " : "") + Ui.Money(r.D("total")), r.S("status") == "ملغاة" ? "ملغاة" : r.S("eta") == "" ? "لم ترسل" : r.S("eta") }).ToList());
            }
            catch (Exception e) { AppInfo.LogError(e); todo.Children.Clear(); todo.Children.Add(Ui.Text("تعذّر تحميل الأرقام: " + e.Message, 13, "#B91C1C", true)); }
        }
        Load(); var tm = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) }; tm.Tick += (_, _) => Load(); var sv = new ScrollViewer { Content = root }; sv.AttachedToVisualTree += (_, _) => tm.Start(); sv.DetachedFromVisualTree += (_, _) => tm.Stop(); return sv;
    }
}
