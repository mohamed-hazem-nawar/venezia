using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using VeneziaErp.Data;

namespace VeneziaErp;

/// <summary>عناصر واجهة المالية: أزرار/بانر/كروت/فترة/حقول/شبكة بنود/نوافذ — نظير cycle_widgets + theme.</summary>
public static class Ui
{
    public static IBrush C(string hex) => new SolidColorBrush(Color.Parse(hex));
    /// <summary>الأرقام السالبة لازم علامة اتجاه عشان الناقص يبان على الشمال وسط النص العربي.</summary>
    public static string Money(double v) => v < 0 ? "\u200E" + Fin.M(v) : Fin.M(v);
    public static string Qty(double v) => v == 0 ? "0" : (v < 0 ? "\u200E" : "") + v.ToString("#,##0.##", CultureInfo.InvariantCulture);
    /// <summary>الأمتار المربعة: 3 خانات (القيمة الدقيقة) — #204.</summary>
    public static string Qty3(double v) => v == 0 ? "0" : (v < 0 ? "\u200E" : "") + v.ToString("#,##0.###", CultureInfo.InvariantCulture);

    public static Button Btn(string text, string kind, Action run)
    {
        var (bg, fg, br) = kind switch { "primary" => ("#2B6CFF", "#FFFFFF", "#2B6CFF"), "green" => ("#15803D", "#FFFFFF", "#15803D"), "blue" => ("#1D4ED8", "#FFFFFF", "#1D4ED8"), "danger" => ("#C0392B", "#FFFFFF", "#C0392B"), "amber" => ("#B45309", "#FFFFFF", "#B45309"), "excel" => ("#F0FDF4", "#166534", "#BBF7D0"), _ => ("#FFFFFF", "#334155", "#CBD5E1") };
        var b = new Button { Content = text, Background = C(bg), Foreground = C(fg), BorderBrush = C(br), BorderThickness = new Thickness(1), Padding = new Thickness(13, 8), CornerRadius = new CornerRadius(8), FontWeight = FontWeight.SemiBold, FontSize = 13, Margin = new Thickness(0, 0, 7, 7) };
        foreach (var st in new[] { "PointerOver", "Pressed" }) { b.Resources["ButtonBackground" + st] = C(bg == "#FFFFFF" ? "#EEF2F7" : bg); b.Resources["ButtonForeground" + st] = C(fg); b.Resources["ButtonBorderBrush" + st] = C(fg == "#FFFFFF" ? "#0F172A" : fg); }      // الماوس فوق الزرار: نفس لونه بإطار أغمق
        b.Click += (_, _) => run(); return b;
    }
    public static TextBlock Text(string t, double size = 13, string color = "#1C2635", bool bold = false) => new() { Text = t, FontSize = size, Foreground = C(color), FontWeight = bold ? FontWeight.Bold : FontWeight.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    public static TextBlock Hint(string t) => Text(t, 12.5, "#475569");

    /// <summary>شاشة صغيرة: ترويسة رفيعة وكروت مضغوطة.</summary>
    public static bool Compact; public static Action? CompactChanged;
    public static void Squeeze(StackPanel head) { bool c = Compact; head.Spacing = c ? 5 : 11; foreach (var x in head.Children) { if (x is Border { Child: Grid } b && b.Background != null) b.Padding = c ? new Thickness(14, 1) : new Thickness(16, 7); if (x is Grid g) foreach (var k in g.Children.OfType<Border>()) if (k.Child is DockPanel d && d.Children.LastOrDefault() is StackPanel s) Card(s); } }
    static void Card(StackPanel s) { s.Margin = Compact ? new Thickness(9, 1) : new Thickness(11, 4); for (int i = 0; i < s.Children.Count; i++) if (s.Children[i] is TextBlock t) { t.FontSize = i == 0 ? Compact ? 14.5 : 16.5 : Compact ? 11 : 12.5; if (i > 0) { t.TextWrapping = TextWrapping.Wrap; t.MaxLines = Compact ? 2 : 0; t.LineHeight = Compact ? 13 : double.NaN; ToolTip.SetTip(t, Compact ? t.Text : null); } } }
    public static Control Banner(string title, string sub, string color, IEnumerable<Button> btns)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") }; var bar = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 900 }; foreach (var b in btns) { b.Margin = new Thickness(7, 3, 0, 3); bar.Children.Add(b); }
        g.Children.Add(new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center, Children = { Text(title, 17, "#FFFFFF", true), Text(sub, 12.5, "#E2E8F0") } }); Grid.SetColumn(bar, 1); g.Children.Add(bar);
        return new Border { Background = C(color), CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 7), Child = g };
    }
    public static void Kpis(Grid host, params (string Label, string Value, string Color)[] items)
    {
        host.Children.Clear(); host.ColumnDefinitions.Clear(); int i = 0;
        foreach (var (l, v, c0) in items)
        {
            string c = v.TrimStart('\u200E').StartsWith('-') ? "#B91C1C" : c0;      // الرقم السالب أحمر دايمًا
            host.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            var b = new Border { Background = Brushes.White, BorderBrush = C("#E3E8EF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(11), Margin = new Thickness(i == 0 ? 0 : 5, 0, i == items.Length - 1 ? 0 : 5, 0), ClipToBounds = true,
                Child = new DockPanel { Children = { new Border { Width = 5, Background = C(c), [DockPanel.DockProperty] = Dock.Left }, new StackPanel { Margin = new Thickness(11, 4), Children = { Text(v, 16.5, c, true), Text(l, 12.5, "#64748B") } } } } };
            if (Compact) Card((StackPanel)((DockPanel)b.Child!).Children[1]); Grid.SetColumn(b, i++); host.Children.Add(b);
        }
    }

    /// <summary>خانة تكتب فيها أو تختار (QComboBox editable): اقتراحات + زرار قايمة ببحث.</summary>
    public sealed class Combo : Grid
    {
        public readonly AutoCompleteBox Box; readonly Button _b; Func<IEnumerable<string>> _items; public event Action? Changed;
        public Combo(Func<IEnumerable<string>> items, string value = "", string watermark = "اختار من القايمة أو اكتب", string title = "اختيار")
        {
            _items = items; ColumnDefinitions = new ColumnDefinitions("*,Auto"); Box = new AutoCompleteBox { Text = value, Watermark = watermark, FilterMode = AutoCompleteFilterMode.Custom, TextFilter = (q, item) => item.Hit(q), MinimumPrefixLength = 1, ItemsSource = items().ToList(), MinWidth = 60, HorizontalAlignment = HorizontalAlignment.Stretch };
            Box.TextChanged += (_, _) => Changed?.Invoke(); _b = new Button { Content = "▾", Padding = new Thickness(9, 6), Margin = new Thickness(4, 0, 0, 0), Background = C("#EEF2FB"), VerticalAlignment = VerticalAlignment.Stretch }; ToolTip.SetTip(_b, "القايمة (F2)"); _b.Click += (_, _) => Open(title);
            KeyDown += (_, e) => { if (e.Key == Key.F2 && _b.IsEnabled) { e.Handled = true; Open(title); } }; AddHandler(KeyDownEvent, (_, e) => { if (e.Key == Key.Enter && Enter(title)) e.Handled = true; }, Avalonia.Interactivity.RoutingStrategies.Tunnel); Children.Add(Box); SetColumn(_b, 1); Children.Add(_b);
        }
        public string Value { get => (Box.Text ?? "").Trim(); set => Box.Text = value; }
        public void SetItems(Func<IEnumerable<string>> f) { _items = f; Box.ItemsSource = f().ToList(); }
        List<string> All => (Box.ItemsSource as IEnumerable<string>)?.ToList() ?? new();
        /// <summary>اللي الكلام المكتوب بيدل عليه: سطر كامل، أو كود كامل، أو جزء من الكود/الاسم مابينطبقش غير على واحد.</summary>
        string? Match()
        {
            string q = Value; if (q == "") return null; var l = All; if (l.Contains(q)) return q; var code = l.Where(x => x.StartsWith(q + " — ", StringComparison.OrdinalIgnoreCase)).Distinct().Take(2).ToList(); if (code.Count == 1) return code[0];
            var hit = q.Length < 2 ? new() : l.Where(x => x.Hit(q)).Distinct().Take(2).ToList(); return hit.Count == 1 ? hit[0] : null;
        }
        /// <summary>للبحث في الشاشات: القيمة المقصودة من غير ما يختار من القايمة ولا يدوس Enter.</summary>
        public string Pick => Match() ?? Value;
        Action? _live; Avalonia.Threading.DispatcherTimer? _lt;
        /// <summary>بحث لحظي: الشاشة بتتحدّث وهو بيكتب (300 مللي بعد آخر حرف)، و Enter بيحدّثها فوراً — طلب المستخدم 1-1-2027.</summary>
        public void Live(Action a) { _live = a; _lt = new() { Interval = TimeSpan.FromMilliseconds(300) }; _lt.Tick += (_, _) => { _lt.Stop(); string v = Value; if (v != "" && All.Any(x => x.StartsWith(v + " — ", StringComparison.OrdinalIgnoreCase))) Box.IsDropDownOpen = false; a(); }; Changed += () => { _lt.Stop(); _lt.Start(); }; }
        public void Flush() { if (_lt is { IsEnabled: true }) { _lt.Stop(); _live!(); } }
        /// <summary>Enter: واحد بس مطابق = بيتكتب كامل؛ أكتر من واحد = القايمة بتفتح على اللي كتبه؛ قيمة كاملة أصلاً = Enter بيعدّي للفورم (حفظ).</summary>
        bool Enter(string title)
        {
            if (Box.IsDropDownOpen && Box.SelectedItem != null && _live == null) return false; string v = Value; if (v != "" && !All.Contains(v)) { if (Match() is { } m) { Box.Text = m; Box.IsDropDownOpen = false; if (_live == null) return true; } else if (All.Count(x => x.Hit(v)) > 1 && All.Any(x => x.Contains(" — "))) { Box.IsDropDownOpen = false; Open(title, v); return true; } }
            if (_live == null) return false; _lt!.Stop(); Box.IsDropDownOpen = false; _live(); return true;
        }
        void Open(string title, string find = "") { if (TopLevel.GetTopLevel(this) is Window w) { var p = new Picker(title, _items().Where(x => x != "").Distinct().Select(x => (x, false)).ToList(), false) { Find = find }; p.Done += r => { if (r.Count > 0) Box.Text = r[0]; }; _ = p.ShowDialog(w); } }
    }

    /// <summary>علامة V خفيفة فوق الشاشة كلها: مابتاخدش ضغطة ماوس ولا بتغطي على الكلام.</summary>
    public static Control Watermark(double size = 380) { Avalonia.Controls.Shapes.Path P(string d, string c) => new() { Data = Geometry.Parse(d), Fill = C(c) }; return new Viewbox { Width = size, Height = size, Opacity = .05, IsHitTestVisible = false, Focusable = false, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = new Canvas { Width = 200, Height = 200, Children = { P("M8,20 H60 L100,128 V188 H78 Z", "#0F766E"), P("M192,20 H140 L100,128 V188 H122 Z", "#B45309") } } }; }
    /// <summary>خانة عرض في مربع زي خانات الكتابة — الجدول كله مربعات حتى الخانة الفاضية.</summary>
    public static Border Box(TextBlock t, bool alt = false) { t.VerticalAlignment = VerticalAlignment.Center; return new() { Child = t, Margin = new Thickness(1), MinHeight = 31, BorderThickness = new Thickness(1), BorderBrush = C("#94A3B8"), CornerRadius = new CornerRadius(3), Background = C(alt ? "#EEF2F7" : "#FFFFFF") }; }
    public static CalendarDatePicker DateBox(DateOnly? v) => new() { SelectedDate = (v ?? Fin.Today).ToDateTime(TimeOnly.MinValue), SelectedDateFormat = CalendarDatePickerFormat.Custom, CustomDateFormatString = "yyyy-MM-dd", FirstDayOfWeek = DayOfWeek.Saturday, MinWidth = 135, HorizontalAlignment = HorizontalAlignment.Stretch };
    public static DateOnly Val(this CalendarDatePicker d) => d.SelectedDate is DateTime t ? DateOnly.FromDateTime(t) : Fin.Today;
    public static NumericUpDown Num(double v = 0, double min = 0, double max = 1e12, string fmt = "N2") { var n = new NumericUpDown { Value = (decimal)v, Minimum = -1000000000000m, Maximum = 1000000000000m, Tag = (min, max), FormatString = fmt, NumberFormat = CultureInfo.InvariantCulture.NumberFormat, ShowButtonSpinner = false, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Stretch, MinWidth = 70 }; n.ValueChanged += (_, _) => { bool bad = n.Val() < min - 1e-9 || n.Val() > max + 1e-9; if (bad) n.BorderBrush = C("#DC2626"); else n.ClearValue(Avalonia.Controls.Primitives.TemplatedControl.BorderBrushProperty); ToolTip.SetTip(n, bad ? $"المسموح من {min:#,0.###} لـ {max:#,0.###}" : null); }; return n; }
    public static double Val(this NumericUpDown n) => (double)(n.Value ?? 0);
    /// <summary>رقم بره الحدود: الخانة بتحمرّ والحفظ بيقف برسالة — قبل كده كانت بتاكل الأرقام في صمت (200 بقت 20).</summary>
    public static void CheckNums(Control root) { foreach (var n in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<NumericUpDown>()) if (n.IsEnabled && n.Tag is (double a, double b) && (n.Val() < a - 1e-9 || n.Val() > b + 1e-9)) { n.Focus(); throw new FinError(n.Val() > b ? $"الرقم {n.Val():#,0.###} أكبر من المسموح ({b:#,0.###})" : $"الرقم {n.Val():#,0.###} أقل من المسموح ({a:#,0.###})"); } }
    /// <summary>من غير رموز (بتظهر مربعات) واتجاهه يمين حتى لو فيه إنجليزي أو أرقام.</summary>
    public static string WinTitle(string t) => "\u202B" + new string(t.Where(c => !char.IsSurrogate(c)).ToArray()).Trim() + "\u202C";
    /// <summary>النافذة لما تتكبّر: تملى الشاشة، والجداول اللي جواها تاخد المساحة الفاضية.</summary>
    public static void Grow(Window w, Control body)
    {
        // الجدول والتابات والرسم بارتفاع ثابت، والقوايم الطويلة (ScrollViewer) بأقصى ارتفاع — كله بياخد المساحة الفاضية لما النافذة تتكبّر أو تتشد بالماوس
        var h0 = new Dictionary<Control, double>(); var st = w.SizeToContent; bool busy = false; static double Get(Control t) => t is ScrollViewer && double.IsNaN(t.Height) ? t.MaxHeight : t.Height; static void Set(Control t, double h) { if (t is ScrollViewer && double.IsNaN(t.Height)) t.MaxHeight = h; else t.Height = h; }
        void Fit()
        {
            if (busy) return; busy = true; try
            {
                var l = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(body).OfType<Control>().Where(t => h0.ContainsKey(t) || t is FilterTable or TabControl or ChartBox.Plot && !double.IsNaN(t.Height) || t is ScrollViewer { TemplatedParent: null } && (!double.IsNaN(t.Height) || t.MaxHeight is >= 200 and < 5000)).ToList(); l.RemoveAll(t => l.Any(x => x != t && Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(x, t)));
                foreach (var t in l) { if (!h0.ContainsKey(t)) h0[t] = Get(t); Set(t, h0[t]); } if (w.SizeToContent != SizeToContent.Manual || l.Count == 0 || w.Content is not Control c) return; w.UpdateLayout(); if (c is not ScrollViewer) c.Measure(new Size(w.ClientSize.Width, double.PositiveInfinity)); double need = c is ScrollViewer { Content: Control ic } ? ic.DesiredSize.Height : c.DesiredSize.Height, free = w.ClientSize.Height - need - 6; if (free > 0) foreach (var t in l) Set(t, h0[t] + free / l.Count);
            }
            finally { busy = false; }
        }
        void Later() => Avalonia.Threading.Dispatcher.UIThread.Post(Fit, Avalonia.Threading.DispatcherPriority.Background);
        w.PropertyChanged += (_, e) => { if (e.Property == Window.WindowStateProperty) { w.SizeToContent = w.WindowState == WindowState.Maximized ? SizeToContent.Manual : st; Later(); } }; w.SizeChanged += (_, _) => { if (w.SizeToContent == SizeToContent.Manual) Later(); };
    }

}

/// <summary>cw.DateRange: من/إلى + كل التواريخ + السابق/أول أمس/أمس/التالي.</summary>
public sealed class DateRange : WrapPanel
{
    readonly CalendarDatePicker _a, _b; readonly CheckBox _all; bool _mute; readonly Action _go;
    public DateRange(int back, bool all, Action onChange)
    {
        // خانة التاريخ بتنده «اتغيّر» وهي بترسم نفسها أول مرة، فكانت كل شاشة بتواريخ بتحمّل بياناتها 3 مرات — بنحدّث بس لو الفترة اتغيّرت فعلاً
        (DateOnly?, DateOnly?) last = default; _go = () => { if (_mute || last == (D1, D2)) return; last = (D1, D2); onChange(); }; _a = Ui.DateBox(Fin.Today.AddDays(-back)); _b = Ui.DateBox(Fin.Today); _all = new CheckBox { Content = "كل التواريخ", IsChecked = all, Margin = new Thickness(8, 0) };
        void Sync() => _a.IsEnabled = _b.IsEnabled = _all.IsChecked != true; Sync();
        foreach (var c in new Control[] { Ui.Text("من ", bold: true), _a, Ui.Text("  إلى ", bold: true), _b, _all }) { c.VerticalAlignment = VerticalAlignment.Center; Children.Add(c); }
        void B(string t, Action f) { var b = Ui.Btn(t, "", f); b.Padding = new Thickness(9, 6); b.FontSize = 12; b.Margin = new Thickness(0, 0, 5, 0); Children.Add(b); }
        B("◀ السابق", () => Shift(-1)); B("أول أمس", () => Day(-2)); B("أمس", () => Day(-1)); B("التالي ▶", () => Shift(1));
        _a.SelectedDateChanged += (_, _) => _go(); _b.SelectedDateChanged += (_, _) => _go(); _all.IsCheckedChanged += (_, _) => { Sync(); _go(); }; last = (D1, D2);
    }
    public DateOnly? D1 => _all.IsChecked == true ? null : _a.Val(); public DateOnly? D2 => _all.IsChecked == true ? null : _b.Val();
    void Set(DateOnly a, DateOnly b) { _mute = true; _all.IsChecked = false; _a.SelectedDate = a.ToDateTime(TimeOnly.MinValue); _b.SelectedDate = b.ToDateTime(TimeOnly.MinValue); _mute = false; _go(); }
    public void Day(int off) { var d = Fin.Today.AddDays(off); Set(d, d); }
    public void All() => _all.IsChecked = true;
    void Shift(int dir) { if (_all.IsChecked == true) { _all.IsChecked = false; return; } int n = Math.Max(1, _b.Val().DayNumber - _a.Val().DayNumber + 1) * dir; Set(_a.Val().AddDays(n), _b.Val().AddDays(n)); }
}

/// <summary>TablePicker / PickFromList — بحث واختيار (F2)، واحد أو أكتر.</summary>
public sealed class Picker : Window
{
    public string Find { set { _q.Text = value; _q.CaretIndex = value.Length; } }
    public event Action<List<string>>? Done; readonly TextBox _q = new() { Watermark = "🔍 ابحث بأي حاجة…" }; readonly StackPanel _list = new() { Spacing = 1 }; readonly List<(string T, bool On)> _items; readonly HashSet<int> _on = new(); readonly bool _multi; readonly string[]? _headers; readonly List<string[]>? _cells;
    public Picker(string title, List<(string, bool)> items, bool multi) : this(title, null, null, items, multi) { }
    /// <summary>نسخة بأعمدة وصفوف: عناوين أعمدة + خلايا كل صف (بدل سطر واحد مدموج بـ |).</summary>
    public Picker(string title, string[] headers, List<(string[] Cells, bool On)> items, bool multi) : this(title, headers, items.Select(x => x.Cells).ToList(), items.Select(x => (string.Join(" | ", x.Cells.Where(c => !string.IsNullOrEmpty(c))), x.On)).ToList(), multi) { }
    Picker(string title, string[]? headers, List<string[]>? cells, List<(string, bool)> items, bool multi)
    {
        _items = items; _multi = multi; _headers = headers; _cells = cells; for (int i = 0; i < items.Count; i++) if (items[i].Item2) _on.Add(i); Title = title; Width = headers != null ? 920 : 640; Height = 560; FlowDirection = FlowDirection.RightToLeft; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var all = new CheckBox { Content = "(تحديد الكل)", IsVisible = multi }; all.IsCheckedChanged += (_, _) => { foreach (int i in Hits()) if (all.IsChecked == true) _on.Add(i); else _on.Remove(i); Draw(); }; _q.TextChanged += (_, _) => Draw(); _q.KeyDown += (_, e) => { if (e.Key == Key.Enter) Ok(); };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) }; if (multi) bar.Children.Add(Ui.Btn("موافق", "primary", Ok)); bar.Children.Add(Ui.Btn("إلغاء", "", Close));
        var top = new StackPanel { Spacing = 6 }; top.Children.Add(Ui.Text(title, 16, bold: true)); top.Children.Add(_q); top.Children.Add(all); if (_headers != null) top.Children.Add(HeaderRow());
        var d = new DockPanel { Margin = new Thickness(16) }; DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(bar, Dock.Bottom); d.Children.Add(top); d.Children.Add(bar); d.Children.Add(new ScrollViewer { Content = _list, Margin = new Thickness(0, 8, 0, 0) }); Content = d; Draw(); Opened += (_, _) => _q.Focus(); KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }
    Grid Cols() { var g = new Grid(); if (_multi) g.ColumnDefinitions.Add(new ColumnDefinition(34, GridUnitType.Pixel)); foreach (var _ in _headers!) g.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star)); return g; }
    Control HeaderRow() { var g = Cols(); g.Background = Ui.C("#334155"); int off = _multi ? 1 : 0; for (int c = 0; c < _headers!.Length; c++) { var t = Ui.Text(_headers[c], 12, "#FFFFFF", true); t.Margin = new Thickness(6, 6); t.TextAlignment = TextAlignment.Center; Grid.SetColumn(t, c + off); g.Children.Add(t); } return new Border { CornerRadius = new CornerRadius(6, 6, 0, 0), Child = g }; }
    IEnumerable<int> Hits() { string w = FilterTable.Fold(_q.Text); return Enumerable.Range(0, _items.Count).Where(i => FilterTable.Fold(_items[i].T).Contains(w, StringComparison.Ordinal)); }
    void Draw()
    {
        _list.Children.Clear(); var h = Hits().ToList();
        foreach (int i in h.Take(600))
        {
            int idx = i;
            if (_cells != null)
            {
                var g = Cols(); g.Margin = new Thickness(0, 1); int off = _multi ? 1 : 0; var cells = _cells[i];
                for (int c = 0; c < _headers!.Length; c++) { var t = new TextBlock { Text = c < cells.Length ? cells[c] : "", FontSize = 12.5, Margin = new Thickness(6, 5), TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(t, c + off); g.Children.Add(t); }
                if (_multi) { var cb = new CheckBox { IsChecked = _on.Contains(i), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0) }; cb.IsCheckedChanged += (_, _) => { if (cb.IsChecked == true) _on.Add(idx); else _on.Remove(idx); }; Grid.SetColumn(cb, 0); g.Children.Add(cb); _list.Children.Add(new Border { Background = i % 2 == 0 ? Brushes.White : Ui.C("#F8FAFC"), Child = g }); }
                else { var b = new Border { Background = Brushes.White, Child = g, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) }; b.PointerPressed += (_, _) => Finish(new() { idx }); _list.Children.Add(b); }
            }
            else if (_multi) { var c = new CheckBox { Content = _items[i].T, IsChecked = _on.Contains(i) }; c.IsCheckedChanged += (_, _) => { if (c.IsChecked == true) _on.Add(idx); else _on.Remove(idx); }; _list.Children.Add(c); }
            else { var b = new Button { Content = _items[i].T, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.White, Padding = new Thickness(10, 7) }; b.Click += (_, _) => Finish(new() { idx }); _list.Children.Add(b); }
        }
        if (h.Count > 600) _list.Children.Add(Ui.Hint($"ظاهر أول 600 من {h.Count} — اكتب في البحث عشان تضيّق."));
    }
    public List<int> Chosen { get; private set; } = new();
    void Ok() { if (_multi) Finish(_on.OrderBy(x => x).ToList()); else { var h = Hits().Take(1).ToList(); if (h.Count > 0) Finish(h); } }
    void Finish(List<int> ix) { Chosen = ix; Done?.Invoke(ix.Select(i => _items[i].T).ToList()); Close(); }
}

/// <summary>مجموعة حقول بعمودين — QFormLayout.</summary>
public sealed class Fields : Grid
{
    readonly Dictionary<string, Func<object?>> _get = new(); public readonly Dictionary<string, Control> Ctl = new(); int _n; readonly int _cols;
    public Fields(int cols = 2) { _cols = cols; for (int i = 0; i < cols; i++) ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star)); }
    public T Add<T>(string key, string label, T c, Func<object?> get, bool wide = false) where T : Control
    {
        if (wide && _n % _cols != 0) _n += _cols - _n % _cols; int r = _n / _cols, k = _n % _cols; while (RowDefinitions.Count <= r) RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var sp = new StackPanel { Spacing = 3, Margin = new Thickness(k == 0 ? 0 : 7, 0, k == _cols - 1 || wide ? 0 : 7, 9) }; if (label != "") sp.Children.Add(Ui.Text(label, 12.5, "#334155", true)); sp.Children.Add(c); SetRow(sp, r); SetColumn(sp, k); if (wide) SetColumnSpan(sp, _cols); Children.Add(sp); _n += wide ? _cols : 1; Ctl[key] = c; _get[key] = get; return c;
    }
    public TextBox Text(string key, string label, string v = "", string ph = "", bool pass = false, bool wide = false) { var t = new TextBox { Text = v, Watermark = ph }; if (pass) t.PasswordChar = '●'; return Add(key, label, t, () => (t.Text ?? "").Trim(), wide); }
    public NumericUpDown Money(string key, string label, double v = 0, double min = 0, double max = 1e12, string fmt = "N2") { var n = Ui.Num(v, min, max, fmt); return Add(key, label, n, () => n.Val()); }
    public CalendarDatePicker Date(string key, string label, DateOnly? v = null) { var d = Ui.DateBox(v); return Add(key, label, d, () => d.Val()); }
    public ComboBox Select(string key, string label, IEnumerable<string> opts, string? v = null) { var l = opts.ToList(); if (!string.IsNullOrEmpty(v) && !l.Contains(v)) l.Add(v); var c = new ComboBox { ItemsSource = l, SelectedItem = v ?? l.FirstOrDefault(), HorizontalAlignment = HorizontalAlignment.Stretch }; return Add(key, label, c, () => c.SelectedItem as string ?? ""); }
    public Ui.Combo Combo(string key, string label, Func<IEnumerable<string>> items, string v = "", string ph = "اختار من القايمة أو اكتب") { var c = new Ui.Combo(items, v, ph, label); return Add(key, label, c, () => c.Value); }
    public CheckBox Check(string key, string label, bool v) { var c = new CheckBox { Content = label, IsChecked = v }; return Add(key, "", c, () => c.IsChecked == true); }
    public string S(string k) => _get[k]() as string ?? ""; public double N(string k) => (double)(_get[k]() ?? 0.0); public DateOnly D(string k) => (DateOnly)_get[k]()!; public bool B(string k) => (bool)_get[k]()!;
    public void AddCustom(string entity, Dictionary<string, string>? vals = null) { foreach (var d in Fin.CfDefs(entity)) { string v = vals?.GetValueOrDefault(d.Label) ?? ""; if (d.IsList) Select("cf:" + d.Label, d.Label, d.Choices.Prepend(""), v); else Text("cf:" + d.Label, d.Label, v); } }
    public Dictionary<string, string> Custom() => _get.Where(x => x.Key.StartsWith("cf:")).ToDictionary(x => x.Key[3..], x => x.Value() as string ?? "");
}

/// <summary>نافذة إدخال: عناصر + رسالة خطأ جواها (الداتا ماتضيعش) + حفظ/إلغاء.</summary>
public sealed class Form : Window
{
    public readonly StackPanel Body = new() { Spacing = 9 }; readonly TextBlock _err = Ui.Text("", 13, "#B91C1C", true); public bool Ok { get; private set; } public Button? SaveBtn { get; }
    public Form(string title, double width, string save, Func<Task>? onSave, string cancel = "إلغاء")
    {
        Title = Ui.WinTitle(title); Width = width; SizeToContent = SizeToContent.Height; FlowDirection = FlowDirection.RightToLeft; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Ui.C("#F8F9FC"); FontFamily = new FontFamily("Cairo, Tahoma, Segoe UI"); var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        if (onSave != null) { SaveBtn = Ui.Btn(save, "primary", async () => { _err.Text = ""; SaveBtn!.IsEnabled = false; try { Ui.CheckNums(Body); await onSave(); Ok = true; Close(); } catch (FinError e) { _err.Text = e.Message; } catch (Exception e) { _err.Text = "حصل خطأ ومفيش حاجة اتحفظت: " + e.Message; } finally { SaveBtn.IsEnabled = true; } }); bar.Children.Add(SaveBtn); }
        bar.Children.Add(Ui.Btn(onSave == null ? "إغلاق" : cancel, "", Close)); Content = new ScrollViewer { MaxHeight = 785, Content = new StackPanel { Margin = new Thickness(20), Spacing = 9, Children = { Ui.Text(title, 17, bold: true), Body, _err, bar } } }; KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); else if (e.Key == Key.Enter) OnEnter(e); };
        AddHandler(TextBox.TextChangedEvent, (_, e) => { if (e.Source is Control { IsKeyboardFocusWithin: true }) _err.Text = ""; }, Avalonia.Interactivity.RoutingStrategies.Bubble, true); AddHandler(Avalonia.Controls.Primitives.SelectingItemsControl.SelectionChangedEvent, (_, e) => { if (e.Source is Control { IsKeyboardFocusWithin: true }) _err.Text = ""; }, Avalonia.Interactivity.RoutingStrategies.Bubble, true); Ui.Grow(this, Body);
        Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (IsKeyboardFocusWithin && FocusManager?.GetFocusedElement() is TextBox) return; var t = Body.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(x => x.IsEffectivelyEnabled && x.IsEffectivelyVisible && !x.IsReadOnly); if (t != null && SaveBtn != null) { t.Focus(); t.SelectAll(); } }, Avalonia.Threading.DispatcherPriority.Background);   // المؤشر في أول خانة على طول
    }
    /// <summary>Enter (طلب المستخدم 1-1-2027): بينقل للخانة اللي بعدها، وفي آخر خانة بيدوس زرار الحفظ/المتابعة على طول. في نافذة الباسوردات بيكمّل أول ما الخانات تتملي.</summary>
    void OnEnter(KeyEventArgs e)
    {
        if (e.Handled || SaveBtn is not { IsEnabled: true } sv || e.Source is not Control src || src is Button || src is TextBox { AcceptsReturn: true } || src.FindAncestorOfType<LinesGrid>() != null || src.FindAncestorOfType<FilterTable>() != null || src.FindAncestorOfType<ComboBox>(true) is { IsDropDownOpen: true }) return; e.Handled = true;
        var l = Body.GetVisualDescendants().OfType<TextBox>().Where(t => t.IsEffectivelyEnabled && t.IsEffectivelyVisible && !t.IsReadOnly && t.FindAncestorOfType<LinesGrid>() == null).ToList(); int i = src is TextBox b ? l.IndexOf(b) : -1;
        var next = l.Count > 0 && l.All(t => t.PasswordChar != default) ? l.FirstOrDefault(t => string.IsNullOrEmpty(t.Text)) : i >= 0 && i < l.Count - 1 ? l[i + 1] : null;
        if (next != null && next != src) { next.Focus(); next.SelectAll(); } else if (i >= 0 || l.Count == 0) sv.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }
    public string Error => _err.Text ?? ""; public async Task<bool> Ask(Window owner) { await ShowDialog(owner); return Ok; }
}

/// <summary>شبكة بنود قابلة للإدخال — VoucherGrid / RoutingGrid / JournalGrid / بنود المشتريات.</summary>
public sealed class LinesGrid : StackPanel
{
    public sealed record Col(string Key, string Title, string Type, double W);   // text / num / main / ledger / sub / code / net
    sealed class RowUi { public Grid G = null!; public Dictionary<string, Func<object>> Get = new(); public Dictionary<string, Action<object>> Set = new(); public TextBlock? Net; public Ui.Combo? Sub; public string Main = ""; }
    readonly Col[] _cols; readonly List<RowUi> _rows = new(); readonly StackPanel _body = new(); readonly bool _clamp; readonly int _min; bool _busy; RowUi? _last; readonly Dictionary<string, List<string>> _acc; public Action? Changed;
    public LinesGrid(Col[] cols, bool clamp = false, int min = 0, bool readOnly = false)
    {
        _cols = cols; _clamp = clamp; _min = min; IsEnabled = !readOnly; _acc = Db.AccountTree().GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.SelectMany(x => x.Subs).Select(x => x.Name).ToList()); var h = Row(); h.Background = Ui.C("#334155"); for (int i = 0; i < cols.Length; i++) { var t = Ui.Text(cols[i].Title, 12.5, "#FFFFFF", true); t.Margin = new Thickness(6, 7); t.TextAlignment = TextAlignment.Center; Grid.SetColumn(t, i); h.Children.Add(t); }
        Children.Add(new Border { BorderBrush = Ui.C("#CBD5E1"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Background = Brushes.White, ClipToBounds = true, Child = new StackPanel { Children = { h, _body } } });
    }
    Grid Row() { var g = new Grid(); foreach (var c in _cols) g.ColumnDefinitions.Add(new ColumnDefinition(c.W, GridUnitType.Star)); g.ColumnDefinitions.Add(new ColumnDefinition(38, GridUnitType.Pixel)); return g; }
    public int Count => _rows.Count;
    public void AddLine(Dictionary<string, object>? d = null)
    {
        var r = new RowUi { G = Row() }; r.G.Margin = new Thickness(0, 1);
        for (int i = 0; i < _cols.Length; i++)
        {
            var c = _cols[i]; Control x; object? v = d?.GetValueOrDefault(c.Key);
            if (c.Type == "num") { var n = Ui.Num(Convert.ToDouble(v ?? 0.0)); n.ValueChanged += (_, _) => Calc(); r.Get[c.Key] = () => n.Val(); r.Set[c.Key] = o => n.Value = Convert.ToDecimal(o); x = n; }
            else if (c.Type == "net") { r.Net = Ui.Text("0.00", bold: true); r.Net.TextAlignment = TextAlignment.Center; x = r.Net; }
            else if (c.Type is "main" or "sub" or "ledger")
            {
                Func<IEnumerable<string>> src = c.Type == "main" ? () => _acc.Keys : c.Type == "ledger" ? Fin.LedgerAccountNames : () => _acc.GetValueOrDefault(r.Main) ?? new(); var k = new Ui.Combo(src, v as string ?? "", "", c.Title);
                if (c.Type == "sub") r.Sub = k; else k.Changed += () => { r.Main = k.Value; r.Sub?.SetItems(() => _acc.GetValueOrDefault(r.Main) ?? new()); Calc(); }; if (c.Type != "sub") r.Main = v as string ?? ""; r.Get[c.Key] = () => k.Value; r.Set[c.Key] = o => k.Value = (string)o; x = k;
            }
            else { var t = new TextBox { Text = v as string ?? "" }; t.TextChanged += (_, _) => Calc(); t.GotFocus += (_, _) => _last = r; r.Get[c.Key] = () => (t.Text ?? "").Trim(); r.Set[c.Key] = o => t.Text = (string)o; x = t; }
            x.Margin = new Thickness(2, 1); Grid.SetColumn(x, i); r.G.Children.Add(x);
        }
        var del = new Button { Content = "✕", Padding = new Thickness(8, 5), Background = Brushes.Transparent }; ToolTip.SetTip(del, "حذف السطر"); del.Click += (_, _) => Remove(r); Grid.SetColumn(del, _cols.Length); r.G.Children.Add(del); _rows.Add(r); _body.Children.Add(r.G); Calc();
    }
    void Remove(RowUi r) { if (_rows.Count <= _min) return; _rows.Remove(r); _body.Children.Remove(r.G); Calc(); }
    public void RemoveLast() { if (_rows.Count > 0) Remove(_rows[^1]); }
    public void Reset(int blanks, IEnumerable<Dictionary<string, object>>? data = null) { _busy = true; _rows.Clear(); _body.Children.Clear(); foreach (var d in data ?? Array.Empty<Dictionary<string, object>>()) AddLine(d); while (_rows.Count < blanks) AddLine(); _busy = false; Calc(); }
    public void Put(int row, string key, object v) => _rows[row].Set[key](v);
    public void PutCode(string code) { var r = _last != null && _rows.Contains(_last) && S(_last, "code") == "" ? _last : _rows.FirstOrDefault(x => S(x, "code") == ""); if (r == null) { AddLine(); r = _rows[^1]; } r.Set["code"](code); _last = null; }
    static string S(RowUi r, string k) => r.Get.TryGetValue(k, out var f) ? f() as string ?? "" : ""; static double N(RowUi r, string k) => r.Get.TryGetValue(k, out var f) ? (double)f() : 0;
    public List<(Func<string, string> S, Func<string, double> N)> Lines() => _rows.Select(r => ((Func<string, string>)(k => S(r, k)), (Func<string, double>)(k => N(r, k)))).ToList();
    public double Sum(string key) => Fin.R(_rows.Sum(r => N(r, key))); public double NetOf(double a, double d) => _clamp ? Math.Max(0, Fin.R(a - d)) : Fin.R(a - d); public double Net => Fin.R(_rows.Sum(r => NetOf(N(r, "amount"), N(r, "discount"))));
    void Calc() { if (_busy) return; foreach (var r in _rows) if (r.Net != null) r.Net.Text = Ui.Money(NetOf(N(r, "amount"), N(r, "discount"))); Changed?.Invoke(); }

    public static LinesGrid Voucher() => new(new Col[] { new("notes", "البيان", "text", 1.7), new("amount", "المبلغ", "num", 1), new("est_bayan", "بيان الاستقطاعات", "text", 1.4), new("discount", "قيمة الاستقطاع", "num", 1), new("main", "ح رئيسي", "main", 1.6), new("sub", "ح فرعي", "sub", 1.4), new("net", "الصافي", "net", .9) });
    public static LinesGrid Routing(bool ro = false) => new(new Col[] { new("main", "الحساب الرئيسي", "main", 1.7), new("sub", "الحساب الفرعي / مركز التكلفة", "sub", 1.7), new("amount", "المبلغ", "num", 1), new("discount", "خصم / استقطاع", "num", 1), new("net", "الصافي", "net", .9) }, true, 0, ro);
    public static LinesGrid Journal() => new(new Col[] { new("account", "الحساب", "ledger", 1.7), new("sub", "حساب فرعي / مركز تكلفة", "sub", 1.5), new("debit", "مدين", "num", 1), new("credit", "دائن", "num", 1), new("notes", "بيان", "text", 1.6) }, false, 2);
    public static LinesGrid Purchase() => new(new Col[] { new("code", "كود الصنف (F2 أو فاضي)", "text", 1.4), new("name", "البيان", "text", 1.8), new("qty", "الكمية", "num", 1), new("unit_cost", "سعر الوحدة", "num", 1) });
    public List<Fin.Route> Routes() => Lines().Where(l => l.S("main") != "" || l.S("sub") != "" || l.N("amount") != 0).Select(l => new Fin.Route(l.S("main"), l.S("sub"), l.N("amount"), l.N("discount"), NetOf(l.N("amount"), l.N("discount")))).ToList();
}
