using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using VeneziaErp.Data;

namespace VeneziaErp;

/// <summary>هيكل شاشة مالية: بانر + كروت + (نموذج إدخال) + فلاتر + أدوات + جدول — نفس ترتيب cw.page_layout.</summary>
public sealed class FinPage : UserControl
{
    public sealed record Col(string Title, double Width, Func<Row, string> Get, string Kind = "");
    public static Col M(string t, double w, string k) => new(t, w, r => Ui.Money(r.D(k)), "m"); public static Col N(string t, double w, string k) => new(t, w, r => Ui.Qty(r.D(k)), "m");
    public static Col Q3(string t, double w, string k) => new(t, w, r => Ui.Qty3(r.D(k)), "m"); // الأمتار م² بـ3 خانات — #204
    public static Col S(string t, double w, string k, string kind = "") => new(t, w, r => r.S(k), kind); public static Col F(string t, double w, Func<Row, string> f, string kind = "") => new(t, w, f, kind);

    public readonly StackPanel Root = new() { Spacing = 11, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top /* ارتفاعه الحقيقي مش ارتفاع الشاشة: عليه بيتحسب مقاس الجدول لما الشاشة تكبر */ }; public readonly Grid Kpi = new(); public readonly WrapPanel Filter = new(), Tools = new(); public readonly TextBlock Sum = Ui.Text("", 13, "#334155", true), Warn = Ui.Text("", 13, "#92400E", true);
    public bool NoRec; public TextBox? Q; public DateRange? Dr; public Action Reload = () => { }; public string ExportTitle; readonly MainWindow _w; readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromMilliseconds(250) };
    public sealed class Tbl { public FilterTable T = null!; public Col[] Cols = null!; public readonly Dictionary<string[], Row> Map = new(ReferenceEqualityComparer.Instance as IEqualityComparer<string[]>); public Control Host = null!; /** جدول السجلات اللي صفوفه منه (لو مختلف عن جدول الشاشة) */ public string RecTable = ""; public string? State, PKey; }
    public readonly List<Tbl> Tables = new(); TabControl? _tabs; StackPanel? _head; readonly WrapPanel _bottomBar = new() { VerticalAlignment = VerticalAlignment.Center }; Button? _toolsBtn; public int ActiveIx; public void ShowTab(int i) { if (_tabs != null) _tabs.SelectedIndex = i; } public Tbl Active => Tables[_tabs?.SelectedIndex is int i and >= 0 ? i : ActiveIx];

    public FinPage(MainWindow w, string title, string sub, string color, string exportTitle, params Button[] btns)
    {
        // #209: الشرح (السطر التوضيحي) يتشال من كل الشاشات إلا القوائم المالية والدفتر اليومية
        string[] keepSub = { "قائمة الدخل", "المركز المالي", "ميزان المراجعة", "الأستاذ العام", "قيود اليومية" };
        if (!keepSub.Any(k => title.Contains(k))) sub = "";
        _w = w; ExportTitle = exportTitle; Warn.IsVisible = false;
        // الترويسة (البانر + الكروت + الفلاتر) تتثبّت فوق، والجدول ياخد باقي الارتفاع ويسكرول جوّاه — عشان الجدول يبان من غير سكرول مهما كان مقاس الشاشة
        _head = new StackPanel { Spacing = 11, Margin = new Thickness(0, 0, 14, 0) };
        _head.Children.Add(Ui.Banner(title, sub, color, btns)); _head.Children.Add(Warn); _head.Children.Add(Kpi);
        // شريط الأدوات السفلي يتثبّت أسفل الشاشة دايماً (مايتقطعش تحت)، والجدول في النص بيسكرول
        var _scroll = new ScrollViewer { Content = Root, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, AllowAutoHide = false };
        Tools.Margin = new Thickness(0, 6, 14, 2);
        Tools.IsVisible = false;   // الأدوات مطويّة افتراضيًا عشان الجدول ياخد الشاشة بالكامل — تظهر/تختفي بزرار «الأدوات»
        _toolsBtn = Ui.Btn("⚙ الأدوات ▲", "", () => { Tools.IsVisible = !Tools.IsVisible; if (_toolsBtn != null) _toolsBtn.Content = Tools.IsVisible ? "⚙ الأدوات ▼" : "⚙ الأدوات ▲"; });
        _toolsBtn.FontSize = 12.5; _toolsBtn.Padding = new Thickness(12, 6);
        // شريط سفلي دايم رفيع: زرار إظهار/إخفاء الأدوات + الملخص + العداد (يفضلوا ظاهرين حتى والأدوات مطويّة)
        _bottomBar.Margin = new Thickness(0, 2, 14, 2); _bottomBar.Children.Add(_toolsBtn);
        DockPanel.SetDock(_bottomBar, Dock.Bottom);
        DockPanel.SetDock(Tools, Dock.Bottom);
        DockPanel.SetDock(_head, Dock.Top);
        var outer = new DockPanel { LastChildFill = true };
        outer.Children.Add(_bottomBar);  // الشريط الدايم تحت
        outer.Children.Add(Tools);       // الأدوات (تتطوى) فوق الشريط
        outer.Children.Add(_head);       // الترويسة مثبّتة فوق
        outer.Children.Add(_scroll);     // الجدول ياخد باقي الارتفاع ويسكرول
        Content = outer; void Sq() => Ui.Squeeze(_head); Sq(); AttachedToVisualTree += (_, _) => { Ui.CompactChanged += Sq; Sq(); }; DetachedFromVisualTree += (_, _) => Ui.CompactChanged -= Sq;
        // الجدول بياخد أغلب ارتفاع الشاشة مهما كان مقاسها، والباقي بالسكرول
        _scroll.SizeChanged += (_, _) => Dispatcher.UIThread.Post(() => FitTables(_scroll), DispatcherPriority.Background); Kpi.SizeChanged += (_, _) => Dispatcher.UIThread.Post(() => FitTables(_scroll), DispatcherPriority.Background);
        _t.Tick += (_, _) => { _t.Stop(); _typing = true; try { Reload(); } finally { _typing = false; } };
    }
    double _rest;
    /// <summary>الجدول بياخد بالظبط المساحة الباقية: سكرول واحد جوّه الجدول، والعناوين والسكرول الأفقي ظاهرين دايمًا.</summary>
    void FitTables(ScrollViewer sv)
    {
        double h = sv.Bounds.Height; if (h < 60) return; bool one = Tables.Count == 1 || _tabs != null && Tables.All(t => t.Host.Parent is TabItem || t.Host.Parent is not Panel);
        foreach (var b in Tables) { if (!one && Tables.Count(t => t.Host.IsVisible && t.Host.Parent == Root) > 1) { b.T.Height = Math.Clamp(h * .74, 220, 900); continue; } if (b.Host.IsEffectivelyVisible && b.T.Bounds.Height > 0) _rest = Root.Bounds.Height - b.T.Bounds.Height; b.T.Height = Math.Max(h < 260 ? 130 : 200, h - _rest - 2); }
    }
    public string Query => (Q?.Text ?? "").Trim(); public DateOnly? D1 => Dr?.D1; public DateOnly? D2 => Dr?.D2;
    public FinPage Search(string ph) { Q = new TextBox { Watermark = "🔍 " + ph, Width = 330, Margin = new Thickness(0, 0, 10, 7) }; Q.TextChanged += (_, _) => { _t.Stop(); _t.Start(); }; Q.KeyDown += (_, e) => { if (e.Key != Avalonia.Input.Key.Enter) return; e.Handled = true; _t.Stop(); _typing = true; try { Reload(); } finally { _typing = false; } }; Filter.Children.Add(Q); return this; }
    public FinPage Dates(int back, bool all = false) { Dr = new DateRange(back, all, () => Reload()); Dr.Margin = new Thickness(0, 0, 0, 7); Filter.Children.Add(Dr); return this; }
    public T AddFilter<T>(string label, T c) where T : Control { if (label == "") { c.Margin = new Thickness(0, 0, 10, 7); Filter.Children.Add(c); return c; } var l = Ui.Text(label + " ", bold: true); l.Margin = new Thickness(0, 0, 4, 0); l.VerticalAlignment = VerticalAlignment.Center; Filter.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 7), Children = { l, c } }); return c; }   // الاسم مع خانته: مايتفصلوش على سطرين
    public FinPage FilterRow() { (_head ?? Root).Children.Add(Filter); return this; }
    /// <summary>شريط يتثبّت أعلى الترويسة (زي أشرطة الـsub-tabs في الشؤون/المخازن) — بدل Root.Children.Insert(0,…) عشان يفضل ثابت فوق مع الترويسة.</summary>
    public void TopBar(Control c) => (_head ?? Root).Children.Insert(0, c);
    public Control TopControl => (_head ?? Root).Children[0];

    FilterTable Make(Col[] cols, bool actions, List<(string, string, string, Action<Row>)>? acts, Tbl b)
    {
        var fc = cols.Select(c => new FilterTable.Col(c.Title, c.Width)).ToList(); if (actions) fc.Add(new("إجراءات", 60 + 34 * (acts!.Count - 1) + 30));
        var t = new FilterTable(fc, true) { Height = 430, StatusColumn = Array.FindIndex(cols, c => c.Kind == "s"), ShowSearch = false }; for (int i = 0; i < cols.Length; i++) if (cols[i].Kind is "m" or "c") t.NumericColumns.Add(i);
        if (actions) { t.ActionsColumn = cols.Length; t.RowButtons = acts!.Select(a => (a.Item1, a.Item2, a.Item3, (Action<string[]>)(c => { if (b.Map.TryGetValue(c, out var r)) a.Item4(r); }))).ToList(); t.ClearFilters(); } return t;
    }
    public Tbl Table(Col[] cols, List<(string, string, string, Action<Row>)>? acts = null, Func<Row, (string?, string?, bool)>? style = null, string? tab = null, Action<Row>? open = null)
    {
        var b = new Tbl { Cols = cols }; var t = b.T = Make(cols, acts != null, acts, b); if (style != null) t.RowStyle = c => b.Map.TryGetValue(c, out var r) ? style(r) : (null, null, false); if (open != null) t.RowActivated += c => { if (b.Map.TryGetValue(c, out var r)) open(r); };
        t.CountChanged += Count; t.MarksChanged += Count; var sv = new Border { Child = t }; b.Host = sv; Tables.Add(b);
        if (tab == null) Root.Children.Add(sv); else { if (_tabs == null) { _tabs = new TabControl { Padding = new Thickness(0) }; _tabs.SelectionChanged += (_, _) => { if (Tables.Count > 0) Count(); }; Root.Children.Add(_tabs); } _tabs.Items.Add(new TabItem { Header = tab, FontSize = 14, Content = sv }); } return b;
    }
    /// <summary>حالة البحث والفلاتر فوق الجدول: لو اتغيّرت بين تحميلين يبقى المستخدم بيفلتر (التحديد يفضل)، ولو زي ما هي يبقى فيه حاجة اتحفظت أو اتمسحت.</summary>
    string FilterState() => string.Join("|", Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(Filter).Select(c => c switch { TextBox t => t.Text, ComboBox x => x.SelectedIndex.ToString(), CheckBox k => k.IsChecked.ToString(), CalendarDatePicker d => d.SelectedDate?.ToString("yyyyMMdd"), _ => null }).Where(x => x != null));
    public void Fill(Tbl b, IEnumerable<Row> rows)
    {
        string? pk = PeriodKey?.Invoke(); bool same = b.PKey == null || b.PKey == pk; b.PKey = pk; string st = FilterState(); bool keep = same && (_typing || b.State != null && b.State != st); b.State = st; var held = b.T.CheckedRows.Where(b.Map.ContainsKey).Select(c => (c, b.Map[c])).ToList(); b.Map.Clear(); if (keep) foreach (var (c, r) in held) b.Map[c] = r;
        var data = new List<string[]>(); var ids = new HashSet<string>(); bool uniq = true; foreach (var r in rows) { var c = b.Cols.Select(x => x.Get(r)).ToArray(); if (b.T.ActionsColumn >= 0) c = c.Append("").ToArray(); b.Map[c] = r; data.Add(c); string k = Kid(r); uniq &= k is not ("" or "0") && ids.Add(k); }
        b.T.Key = uniq ? c => b.Map.TryGetValue(c, out var r) ? Kid(r) : null : null; b.T.SetData(data, keep && uniq);
    }
    /// <summary>الصف اللي اتداس زرار الإجراءات بتاعه (بيسبق التحديد).</summary>
    public Row? Forced; bool _typing;
    /// <summary>رقم السجل كنص: فيه شاشات رقمها مركّب زي «C12» (إيصالات الصندوق).</summary>
    static string Kid(Row r) => Convert.ToString(r.GetValueOrDefault("id"), System.Globalization.CultureInfo.InvariantCulture) ?? "";
    public static long IdOf(Row r) => long.TryParse(Kid(r), out var x) ? x : 0;
    /// <summary>الشهر/الكشف المفتوح: لما يتغيّر التحديد القديم بيتشال — سطور شهر تاني ماينفعش تفضل متعلّمة.</summary>
    public Func<string>? PeriodKey;
    public Row? Cur => Active.T.SelectedRow is { } c && Active.Map.TryGetValue(c, out var r) ? r : null;
    void Count() { if (Tables.Count == 0) return; var t = Active.T; _cnt.Text = t.CountText; _mk.IsVisible = t.MarkCount > 0; _mk.Content = $"☑ محدد {t.MarkCount:N0}" + (t.HiddenMarks > 0 ? $" (منهم {t.HiddenMarks:N0} مخفيين بالتصفية)" : "") + "  ✕"; }
    readonly Button _mk = new() { IsVisible = false, FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = Ui.C("#1D4ED8"), Background = Ui.C("#DBEAFE"), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 4), Margin = new Thickness(8, 0, 4, 0) };
    readonly TextBlock _cnt = Ui.Text("", 12.5, "#64748B");

    /// <summary>cw.view_tools: بحث F2 + تحديد الكل + إلغاء التصفية (+ باقي الأدوات + تصدير).</summary>
    public FinPage View(params Button[] extra)
    {
        Tools.Children.Add(Ui.Btn("🔍 بحث (F2)", "blue", PickRows)); Tools.Children.Add(Ui.Btn("☑ تحديد الكل", "", () => Active.T.ToggleAllChecks())); Tools.Children.Add(Ui.Btn("🧹 إلغاء التصفية", "", () => { foreach (var t in Tables) t.T.ClearFilters(); if (Q != null) Q.Text = ""; }));
        foreach (var b in extra) Tools.Children.Add(b); Tools.Children.Add(Ui.Btn("تصدير Excel", "excel", Export)); _mk.Click += (_, _) => Active.T.ClearMarks(); ToolTip.SetTip(_mk, "إلغاء التحديد"); _bottomBar.Children.Add(_mk); foreach (var x in new[] { Sum, _cnt }) { x.Margin = new Thickness(8, 0, 4, 0); _bottomBar.Children.Add(x); } return this;
    }
    public void Print(string sub) { var rows = Clean(); if (rows.Count == 0) { _w.Say("مفيش بيانات تتطبع"); return; } _w.OpenDoc(FinPrint.Table(TitleNow, sub, Heads(), rows)); }
    public Button PrintBtn(string text = "طباعة", Func<string>? sub = null) => Ui.Btn(text, "", () => { var rows = Clean(); if (rows.Count == 0) { _w.Say("مفيش بيانات تتطبع"); return; } _w.OpenDoc(FinPrint.Table(TitleNow, sub?.Invoke() ?? "", Heads(), rows)); });
    string[] Heads() => Active.Cols.Select(c => c.Title).ToArray();
    /// <summary>الظاهر بس بعد التصفية، من غير علامات الاتجاه وعمود الإجراءات.</summary>
    public List<string[]> Clean() => Active.T.VisibleRows.Select(r => r.Take(Active.Cols.Length).Select(c => c.Replace("\u200E", "")).ToArray()).ToList();
    /// <summary>عنوان الطباعة/التصدير = الشاشة + التبويب المفتوح.</summary>
    string TitleNow => ExportTitle + (_tabs?.SelectedItem is TabItem { Header: string h } ? $" - {h}" : "");
    void Export() => _w.ExportTable(TitleNow, Heads(), Clean(), Active.Cols.Select(c => c.Kind == "m").ToArray());
    public async void PickRows()
    {
        var t = Active.T; var rows = t.VisibleRows; if (rows.Count == 0) { _w.Say("مفيش بيانات تختار منها"); return; } var on = t.CheckedRows.ToHashSet(ReferenceEqualityComparer.Instance as IEqualityComparer<string[]>); var p = new Picker("بحث واختيار", Heads(), rows.Select(r => (r, on.Contains(r))).ToList(), true); bool done = false; p.Done += _ => done = true; await p.ShowDialog(_w);
        if (!done) return; var set = new HashSet<string[]>(p.Chosen.Select(i => rows[i]), ReferenceEqualityComparer.Instance as IEqualityComparer<string[]>); t.CheckRows(set); if (set.Count == 1) t.Select(set.First());
    }
}
