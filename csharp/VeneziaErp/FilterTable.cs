using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace VeneziaErp;

/// <summary>
/// جدول بفلترة إكسل على كل عمود + بحث + إلغاء الفلترة + تشيك بوكس — نقل ColFilterProxy/‏_ViewHeader.
/// افتراضي (ListBox) عشان يستحمل عشرات الآلاف من الصفوف (زي QTableView في بايثون): بيعرض الظاهر بس.
/// </summary>
public class FilterTable : Border
{
    public readonly record struct Col(string Title, double Width);

    static IBrush B(string key) => (Application.Current!.FindResource(key) as IBrush)!;

    /// <summary>صف: الخلايا + حالة التعليم (في الموديل عشان الـ virtualization يشتغل صح).</summary>
    public sealed class RowVM : INotifyPropertyChanged
    {
        public string[] Cells { get; }
        public bool Even { get; set; }       // لتظليل الصفوف المتبادل (zebra)
        public string Id => Cells.Length > 0 ? Cells[0] : "";
        bool _checked;
        public bool Checked { get => _checked; set { if (_checked != value) { _checked = value; PropertyChanged?.Invoke(this, new(nameof(Checked))); } } }
        public RowVM(string[] cells) => Cells = cells;
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    // عرض عمود قابل للتغيير بالسحب — الهيدر وكل الصفوف بيتربطوا بيه فيتحدّثوا لحظيًا
    sealed class ColW : INotifyPropertyChanged
    {
        double _v;
        public double Value { get => _v; set { if (_v != value) { _v = value; PropertyChanged?.Invoke(this, new(nameof(Value))); } } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    readonly List<Col> _cols;
    readonly List<ColW> _colW;
    readonly bool _checkable;
    List<string[]> _rows = new();
    readonly Dictionary<int, HashSet<string>> _colAllow = new();
    readonly TextBox _search = new();
    readonly ListBox _list = new();
    readonly StackPanel _headerCells = new() { Orientation = Orientation.Horizontal, Spacing = 0 };
    readonly CheckBox _allChk = new() { Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _count = new() { Foreground = B("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };

    public event Action<string[]>? RowActivated;
    public int StatusColumn = -1;
    public int KindColumn = -1;   // عمود النوع: شارة ملوّنة (ديكور/أرضيات/حوائط)
    public int SortColumn = -1;   // عمود الفرز: شارة ملوّنة (أول/ثاني/تجاري/رابع)
    public readonly HashSet<int> NumericColumns = new();   // أعمدة أرقام: محاذاة توسيط
    public int TagColumn = -1;        // عمود فيه علامة (نقطة) قبل النص — زي مواصفات التسعير في الويب
    public int ActionsColumn = -1;    // عمود العمليات: معاينة 👁 / تعديل ✎ / حذف 🗑
    public event Action<string[]>? RowPreview;   // معاينة الصف
    public event Action<string[]>? RowEdit;      // تعديل الصف
    public event Action<string[]>? RowDelete;    // حذف الصف

    static readonly IBrush SepBrush = new SolidColorBrush(Color.Parse("#A3AEBE"));          // خطوط الفواصل (شبكة زي الإكسل)
    static readonly IBrush ZebraOdd = new SolidColorBrush(Color.Parse("#FAFBFD"));          // تظليل الصف الفردي
    static readonly FuncValueConverter<bool, IBrush> ZebraBg = new(even => even ? Brushes.White : ZebraOdd);
    public string[]? SelectedRow { get; private set; }
    public event Action<string[]?>? SelectionChanged;

    public IReadOnlyList<string> CheckedIds => (_list.ItemsSource as IEnumerable<RowVM>)?.Where(r => r.Checked).Select(r => r.Id).ToList() ?? new();
    public string? SelectedId => SelectedRow is { Length: > 0 } ? SelectedRow[0] : null;

    public void FocusSearch() => _search.Focus();

    public FilterTable(IEnumerable<Col> cols, bool checkable = false)
    {
        _cols = cols.ToList(); _checkable = checkable;
        _colW = _cols.Select(c => new ColW { Value = c.Width }).ToList();
        Background = B("CardBrush"); CornerRadius = new CornerRadius(12);
        BorderBrush = B("LineBrush"); BorderThickness = new Thickness(1); Padding = new Thickness(0);

        var root = new DockPanel { LastChildFill = true };

        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(12, 12, 12, 8) };
        _search.Watermark = "بحث… (كود/اسم/أي عمود)";
        _search.GetObservable(TextBox.TextProperty).Subscribe(new Obs(_ => Rebuild()));
        Grid.SetColumn(_search, 0); top.Children.Add(_search);
        Grid.SetColumn(_count, 1); top.Children.Add(_count);
        var clear = new Button { Content = "✕ إلغاء كل الفلاتر", Margin = new Thickness(8, 0, 0, 0) };
        StyleBtn(clear); clear.Click += (_, _) => { _colAllow.Clear(); BuildHeader(); Rebuild(); };
        Grid.SetColumn(clear, 2); top.Children.Add(clear);
        DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);

        var headerWrap = new Border { Background = B("SoftBrush"), Padding = new Thickness(6, 0, 6, 0) };
        var hrow = new StackPanel { Orientation = Orientation.Horizontal };
        if (_checkable) { _allChk.IsCheckedChanged += (_, _) => ToggleAll(_allChk.IsChecked == true); hrow.Children.Add(_allChk); }
        hrow.Children.Add(_headerCells);
        headerWrap.Child = hrow;
        DockPanel.SetDock(headerWrap, Dock.Top); root.Children.Add(headerWrap);

        _list.SelectionMode = SelectionMode.Single;
        _list.ItemTemplate = new FuncDataTemplate<RowVM>((_, _) => BuildRow(), true);
        _list.SelectionChanged += (_, _) => { SelectedRow = (_list.SelectedItem as RowVM)?.Cells; SelectionChanged?.Invoke(SelectedRow); };
        _list.DoubleTapped += (_, _) => { if (_list.SelectedItem is RowVM r) RowActivated?.Invoke(r.Cells); };
        _list.Padding = new Thickness(0);
        root.Children.Add(_list);

        Child = root;
        BuildHeader();
    }

    void BuildHeader()
    {
        _headerCells.Children.Clear();
        for (int i = 0; i < _cols.Count; i++)
        {
            int col = i;
            bool filtered = _colAllow.ContainsKey(col);
            bool noFilter = col == ActionsColumn;   // عمود العمليات: عنوان بس من غير فلتر
            var btn = new Button
            {
                Content = new TextBlock { Text = noFilter ? _cols[i].Title : (filtered ? "🔽 " : "") + _cols[i].Title + (filtered ? "" : " ▾"), FontWeight = FontWeight.Bold, Foreground = B("InkBrush"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right },
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Padding = new Thickness(6, 8, 6, 8), HorizontalContentAlignment = noFilter ? HorizontalAlignment.Center : HorizontalAlignment.Right, HorizontalAlignment = HorizontalAlignment.Stretch
            };
            if (!noFilter) btn.Click += (_, _) => OpenColumnFilter(btn, col);

            // مقبض السحب لتكبير/تصغير العمود (زي بايثون QHeaderView.Interactive)
            var grip = new Border { Width = 7, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.SizeWestEast), VerticalAlignment = VerticalAlignment.Stretch };
            double startW = 0, startX = 0; bool dragging = false;
            grip.PointerPressed += (_, e) => { dragging = true; startW = _colW[col].Value; startX = e.GetPosition(this).X; e.Pointer.Capture(grip); e.Handled = true; };
            grip.PointerMoved += (_, e) => { if (dragging) _colW[col].Value = Math.Clamp(startW + (startX - e.GetPosition(this).X), 45, 650); };
            grip.PointerReleased += (_, e) => { if (dragging) { dragging = false; e.Pointer.Capture(null); e.Handled = true; } };

            var cellG = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            Grid.SetColumn(btn, 0); Grid.SetColumn(grip, 1);
            cellG.Children.Add(btn); cellG.Children.Add(grip);
            var cellBox = new Border { BorderBrush = SepBrush, BorderThickness = new Thickness(0, 0, 1, 1), Child = cellG };   // خطوط الهيدر (عمودي + تحتي)
            cellBox.Bind(WidthProperty, new Binding(nameof(ColW.Value)) { Source = _colW[col] });
            _headerCells.Children.Add(cellBox);
        }
    }

    // صف واحد (قالب): تشيك بوكس (binding على Checked) + خلايا (binding على Cells[i]) — virtualization-safe
    Control BuildRow()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (_checkable)
        {
            var cb = new CheckBox { Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            cb.Bind(CheckBox.IsCheckedProperty, new Binding(nameof(RowVM.Checked)) { Mode = BindingMode.TwoWay });
            row.Children.Add(new Border { BorderBrush = SepBrush, BorderThickness = new Thickness(0, 0, 1, 1), Child = cb });
        }
        for (int i = 0; i < _cols.Count; i++)
        {
            Control inner;
            if (i == StatusColumn || i == KindColumn || i == SortColumn)
            {
                bool status = i == StatusColumn, kind = i == KindColumn;
                var badge = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(11, 3), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var txt = new TextBlock { FontSize = 12, FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center };
                txt.Bind(TextBlock.TextProperty, new Binding($"Cells[{i}]"));
                txt.Bind(TextBlock.ForegroundProperty, new Binding($"Cells[{i}]") { Converter = status ? StatusFg : kind ? KindFg : SortFg });
                badge.Bind(Border.BackgroundProperty, new Binding($"Cells[{i}]") { Converter = status ? StatusBg : kind ? KindBg : SortBg });
                badge.Child = txt; inner = badge;
            }
            else if (i == ActionsColumn)
            {
                var ops = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                ops.Children.Add(OpButton("👁", "#0EA5A4", c => RowPreview?.Invoke(c)));
                ops.Children.Add(OpButton("✎", "#2B6CFF", c => RowEdit?.Invoke(c)));
                ops.Children.Add(OpButton("🗑", "#EF4444", c => RowDelete?.Invoke(c)));
                inner = ops;
            }
            else if (i == TagColumn)
            {
                var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.Parse("#14B8A6")), VerticalAlignment = VerticalAlignment.Center });
                var tg = new TextBlock { Foreground = B("InkBrush"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                tg.Bind(TextBlock.TextProperty, new Binding($"Cells[{i}]"));
                sp.Children.Add(tg); inner = sp;
            }
            else
            {
                bool numeric = NumericColumns.Contains(i);
                var tb = new TextBlock { Foreground = B("InkBrush"), TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center, TextAlignment = numeric ? TextAlignment.Center : TextAlignment.Start };
                tb.Bind(TextBlock.TextProperty, new Binding($"Cells[{i}]"));
                inner = tb;
            }
            var cell = new Border { Padding = new Thickness(8, 9, 8, 9),
                BorderBrush = SepBrush, BorderThickness = new Thickness(0, 0, 1, 1), Child = inner };   // يمين + تحت = شبكة كاملة لكل خلية
            cell.Bind(WidthProperty, new Binding(nameof(ColW.Value)) { Source = _colW[i] });
            row.Children.Add(cell);
        }
        var outer = new Border { Child = row };   // الخلفية للتظليل المتبادل؛ الخطوط من إطار كل خلية
        outer.Bind(Border.BackgroundProperty, new Binding(nameof(RowVM.Even)) { Converter = ZebraBg });
        return outer;
    }

    // زرار عملية صغير (أيقونة) — بياخد صفوف الـRowVM من الـDataContext وقت الضغط
    static Button OpButton(string glyph, string bg, Action<string[]> ev)
    {
        var b = new Button { Content = glyph, Width = 30, Height = 27, Padding = new Thickness(0),
            CornerRadius = new CornerRadius(7), Background = new SolidColorBrush(Color.Parse(bg)), Foreground = Brushes.White,
            FontSize = 13, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(0) };
        b.Click += (s, e) => { if ((s as Control)?.DataContext is RowVM rv) ev(rv.Cells); e.Handled = true; };
        return b;
    }

    static bool IsGreen(object? v) => v is string s && s is "نهائية" or "معتمد" or "خرجت" or "معتمد للفوترة" or "تمت الفوترة" or "مصروف بالكامل" or "نشط";
    static readonly FuncValueConverter<object?, IBrush> StatusBg = new(v => v is string { Length: > 0 } ? (IsGreen(v) ? new SolidColorBrush(Color.Parse("#E6F7EC")) : new SolidColorBrush(Color.Parse("#FFF4E6"))) : Brushes.Transparent);
    static readonly FuncValueConverter<object?, IBrush> StatusFg = new(v => IsGreen(v) ? new SolidColorBrush(Color.Parse("#1F9D55")) : new SolidColorBrush(Color.Parse("#C77700")));

    // ألوان شارات النوع/الفرز — منقولة من _KIND_BADGE/_SORT_BADGE في بايثون (خلفية فاتحة، لون خط)
    static readonly Dictionary<string, (string bg, string fg)> KindTable = new()
        { ["ديكور"] = ("#EDE9FE", "#6D28D9"), ["أرضيات"] = ("#DBEAFE", "#1D4ED8"), ["حوائط"] = ("#FFEDD5", "#C2410C") };
    static readonly Dictionary<string, (string bg, string fg)> SortTable = new()
        { ["أول"] = ("#DBEAFE", "#1D4ED8"), ["ثاني"] = ("#FFEDD5", "#C2410C"), ["تجاري"] = ("#DCFCE7", "#166534"),
          ["تالت"] = ("#FEF9C3", "#A16207"), ["ثالث"] = ("#FEF9C3", "#A16207"), ["رابع"] = ("#FEE2E2", "#B91C1C") };
    static (string bg, string fg)? BadgeColor(string? v, bool kind)
    {
        if (string.IsNullOrEmpty(v)) return null;
        var table = kind ? KindTable : SortTable;
        if (table.TryGetValue(v, out var pair)) return pair;
        foreach (var kv in table) if (v.Contains(kv.Key)) return kv.Value;   // مطابقة جزئية (مثلاً «فرز تجاري»)
        return null;
    }
    static IBrush BadgeBg(object? v, bool kind) { var c = BadgeColor(v as string, kind); return c == null ? Brushes.Transparent : new SolidColorBrush(Color.Parse(c.Value.bg)); }
    static IBrush BadgeFg(object? v, bool kind) { var c = BadgeColor(v as string, kind); return c == null ? B("InkBrush") : new SolidColorBrush(Color.Parse(c.Value.fg)); }
    static readonly FuncValueConverter<object?, IBrush> KindBg = new(v => BadgeBg(v, true));
    static readonly FuncValueConverter<object?, IBrush> KindFg = new(v => BadgeFg(v, true));
    static readonly FuncValueConverter<object?, IBrush> SortBg = new(v => BadgeBg(v, false));
    static readonly FuncValueConverter<object?, IBrush> SortFg = new(v => BadgeFg(v, false));

    void OpenColumnFilter(Control anchor, int col)
    {
        var distinct = _rows.Select(r => col < r.Length ? (r[col] ?? "") : "").Distinct().OrderBy(x => x).ToList();
        if (distinct.Count <= 1) return;
        var cur = _colAllow.TryGetValue(col, out var a) ? a : null;

        var panel = new StackPanel { Spacing = 6, Margin = new Thickness(10), MinWidth = 220 };
        panel.Children.Add(new TextBlock { Text = "تصفية: " + _cols[col].Title, FontWeight = FontWeight.Bold, Foreground = B("InkBrush") });
        var all = new CheckBox { Content = "تحديد الكل", IsChecked = cur == null };
        panel.Children.Add(all);
        var boxes = new List<(string Val, CheckBox Cb)>();
        var listSp = new StackPanel { Spacing = 2 };
        foreach (var v in distinct) { var cb = new CheckBox { Content = v.Length == 0 ? "(فارغ)" : v, IsChecked = cur == null || cur.Contains(v) }; boxes.Add((v, cb)); listSp.Children.Add(cb); }
        all.IsCheckedChanged += (_, _) => { foreach (var (_, cb) in boxes) cb.IsChecked = all.IsChecked == true; };
        panel.Children.Add(new ScrollViewer { Content = listSp, MaxHeight = 260 });

        var flyout = new Flyout();
        var btns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        var apply = new Button { Content = "تطبيق" }; StyleBtn(apply, true);
        var clearCol = new Button { Content = "إلغاء فلتر العمود" }; StyleBtn(clearCol);
        apply.Click += (_, _) =>
        {
            var chosen = boxes.Where(bx => bx.Cb.IsChecked == true).Select(bx => bx.Val).ToHashSet();
            if (chosen.Count == boxes.Count) _colAllow.Remove(col); else _colAllow[col] = chosen;
            BuildHeader(); Rebuild(); flyout.Hide();
        };
        clearCol.Click += (_, _) => { _colAllow.Remove(col); BuildHeader(); Rebuild(); flyout.Hide(); };
        btns.Children.Add(apply); btns.Children.Add(clearCol);
        panel.Children.Add(btns);
        flyout.Content = panel;
        FlyoutBase.SetAttachedFlyout(anchor, flyout);
        flyout.ShowAt(anchor);
    }

    public void SetData(List<string[]> rows)
    {
        _rows = rows ?? new();
        _allChk.IsChecked = false; SelectedRow = null;
        Rebuild();
    }

    IEnumerable<string[]> VisibleRaw()
    {
        string q = (_search.Text ?? "").Trim();
        foreach (var r in _rows)
        {
            if (q.Length > 0 && !r.Any(c => (c ?? "").Contains(q, StringComparison.OrdinalIgnoreCase))) continue;
            bool ok = true;
            foreach (var (col, allow) in _colAllow)
                if (!allow.Contains(col < r.Length ? (r[col] ?? "") : "")) { ok = false; break; }
            if (ok) yield return r;
        }
    }

    void Rebuild()
    {
        var vis = VisibleRaw().Select((r, idx) => new RowVM(r) { Even = idx % 2 == 0 }).ToList();
        _list.ItemsSource = vis;
        _count.Text = $"{vis.Count:N0} صف";
    }

    void ToggleAll(bool on)
    {
        if (_list.ItemsSource is IEnumerable<RowVM> items)
            foreach (var r in items) r.Checked = on;
    }

    static void StyleBtn(Button b, bool primary = false)
    {
        b.Padding = new Thickness(14, 8, 14, 8); b.CornerRadius = new CornerRadius(8);
        b.FontWeight = FontWeight.SemiBold; b.BorderThickness = new Thickness(0);
        b.Foreground = primary ? Brushes.White : B("InkBrush");
        b.Background = primary ? B("BlueBrush") : B("SoftBrush");
    }

    sealed class Obs : IObserver<string?>
    {
        readonly Action<string?> _a; public Obs(Action<string?> a) => _a = a;
        public void OnCompleted() { } public void OnError(Exception e) { } public void OnNext(string? v) => _a(v);
    }
}
