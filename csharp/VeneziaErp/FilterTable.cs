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
        readonly Action<RowVM>? _changed;
        public bool Checked { get => _checked; set { if (_checked != value) { _checked = value; PropertyChanged?.Invoke(this, new(nameof(Checked))); _changed?.Invoke(this); } } }
        public RowVM(string[] cells, bool on = false, Action<RowVM>? changed = null) { Cells = cells; _checked = on; _changed = changed; }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>عنصر في قايمة فلتر العمود — الحالة في الموديل عشان الـ virtualization يشتغل صح مع عشرات الآلاف.</summary>
    sealed class FilterItem : INotifyPropertyChanged
    {
        public string Val { get; }
        public string Display { get; }
        bool _on;
        public bool On { get => _on; set { if (_on != value) { _on = value; PropertyChanged?.Invoke(this, new(nameof(On))); } } }
        public FilterItem(string val, bool on, int n) { Val = val; Display = $"{(val.Length == 0 ? "(فارغ)" : val)}  ({n:N0})"; _on = on; }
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
    const double ChkW = 40; readonly CheckBox _allChk = new() { HorizontalAlignment = HorizontalAlignment.Center, MinWidth = 0, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
    /// <summary>المقاس 60*120 كان بيتعرض 120*60 في الجدول العربي — العرض بس، القيمة نفسها مابتتغيّرش.</summary>
    static readonly FuncValueConverter<string?, string?> SizeDir = new(s => s != null && s.Length < 24 && System.Text.RegularExpressions.Regex.IsMatch(s, @"^\d[\d.]*(\s*[*xX×]\s*\d[\d.]*)+$") ? "\u200E" + s : s);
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
    static readonly IBrush HeadBg = new SolidColorBrush(Color.Parse("#E4EBF3"));           // شريط العناوين: أغمق من الصفوف عشان يبان
    static readonly IBrush ZebraOdd = new SolidColorBrush(Color.Parse("#FAFBFD"));          // تظليل الصف الفردي
    static readonly FuncValueConverter<bool, IBrush> ZebraBg = new(even => even ? Brushes.White : ZebraOdd);
    /// <summary>أزرار صف مخصّصة (بدل معاينة/تعديل/حذف): الرمز، اللون، التلميح، الفعل.</summary>
    public List<(string Glyph, string Color, string Tip, Action<string[]> Run)>? RowButtons;
    /// <summary>عمود «إجراءات» بيتضاف أو يتكمّل بعد بناء الجدول (معاينة/تعديل/مسح على كل صف).</summary>
    public void SetActions(List<(string Glyph, string Color, string Tip, Action<string[]> Run)> l)
    {
        if (l.Count == 0) return; RowButtons = l;
        if (ActionsColumn < 0) { _cols.Add(new("إجراءات", 60)); _colW.Add(new ColW { Value = 60 }); ActionsColumn = _cols.Count - 1; }
        _list.ItemTemplate = new FuncDataTemplate<RowVM>((_, _) => BuildRow(), true); BuildHeader(); Rebuild();
    }
    // عمود الإجراءات ثابت قدام المستخدم مهما الجدول كان عريض (بيتحرك مع السكرول الأفقي)
    readonly TranslateTransform _pin = new();
    void Pin(Control c, bool head) { c.RenderTransform = _pin; c.ZIndex = 5; if (c is Border b) { b.BorderThickness = new Thickness(1, 0, 1, 1); if (head) b.Background = HeadBg; } }
    /// <summary>لون/سُمك خاص لصفوف معيّنة (ملغاة بالأحمر، إجماليات...).</summary>
    public Func<string[], (string? Fg, string? Bg, bool Bold)>? RowStyle;
    public bool ShowSearch { set => _top.IsVisible = value; }
    public string CountText => _count.Text ?? "";
    public event Action? CountChanged;
    public List<string[]> VisibleRows => VisibleRaw().ToList();
    public IReadOnlyList<string> Titles => _cols.Select(c => c.Title).ToList();
    // ---- التحديد: محفوظ برقم السجل (مش بالصف المعروض)، فمابيضيعش لما تبحث أو تفلتر — نقل model.checked في البايثون
    readonly Dictionary<object, string[]> _marks = new();
    /// <summary>رقم السجل بتاع الصف (null = الصف نفسه).</summary>
    public Func<string[], object?>? Key;
    object K(string[] c) => Key?.Invoke(c) ?? c;
    bool _quiet; IEnumerable<RowVM> Vms => _list.ItemsSource as IEnumerable<RowVM> ?? Array.Empty<RowVM>();
    void Marked(RowVM r) { if (r.Checked) _marks[K(r.Cells)] = r.Cells; else _marks.Remove(K(r.Cells)); if (!_quiet) MarksDone(); }
    void MarksDone()
    {
        int vis = 0, on = 0; foreach (var r in Vms) { vis++; if (r.Checked) on++; } HiddenMarks = _marks.Count - on;
        _quiet = true; _allChk.IsChecked = on == 0 ? false : on == vis ? true : null; _quiet = false; MarksChanged?.Invoke();
    }
    public event Action? MarksChanged; public int MarkCount => _marks.Count; public int HiddenMarks { get; private set; }
    /// <summary>كل المحدَّد: الظاهر بترتيب الجدول، وبعده اللي متحدد ومخفي بالبحث أو التصفية.</summary>
    public List<string[]> CheckedRows { get { var l = Vms.Where(r => r.Checked).Select(r => r.Cells).ToList(); if (l.Count == _marks.Count) return l; var seen = l.Select(K).ToHashSet(); l.AddRange(_marks.Where(m => !seen.Contains(m.Key)).Select(m => m.Value)); return l; } }
    /// <summary>يحدد من الظاهر الصفوف دي بس (المخفي بيفضل زي ما هو).</summary>
    public void CheckRows(HashSet<string[]> rows) { _quiet = true; foreach (var r in Vms) r.Checked = rows.Contains(r.Cells); _quiet = false; MarksDone(); }
    public void ClearMarks() { _marks.Clear(); _quiet = true; foreach (var r in Vms) r.Checked = false; _quiet = false; MarksDone(); }
    public void Select(string[] cells) { if (_list.ItemsSource is IEnumerable<RowVM> items && items.FirstOrDefault(r => ReferenceEquals(r.Cells, cells)) is { } vm) { _list.SelectedItem = vm; _list.ScrollIntoView(vm); } }
    public void ToggleAllChecks() => ToggleAll(!Vms.Any() || Vms.Any(r => !r.Checked));
    public void ClearFilters() { _colAllow.Clear(); _search.Text = ""; BuildHeader(); Rebuild(); }
    // ---- أعمدة متناسقة: كل عمود على قد أطول كلمة فيه، والمساحة الزيادة بترفع الأعمدة الأصغر لحد ما يتساووا؛ أقل من كده يبقى سكرول أفقي
    bool _userSized; double _avail; const double Side = 17;
    /// <summary>قياس عرض النص غالي وبيتكرر مع كل تغيير مقاس — فبيتحفظ (كان سبب تأخير فتح «تعديل أسعار الأصناف»).</summary>
    static readonly Dictionary<(string, bool), double> _wide = new();
    static double Measure(string s, bool bold = false)
    {
        if (string.IsNullOrEmpty(s)) return 0; if (s.Length > 90) s = s[..90]; if (_wide.TryGetValue((s, bold), out var hit)) return hit; if (_wide.Count > 30000) _wide.Clear();
        return _wide[(s, bold)] = new FormattedText(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.RightToLeft, new Typeface("Cairo, Tahoma, Segoe UI", FontStyle.Normal, bold ? FontWeight.Bold : FontWeight.Normal), 14, Brushes.Black).WidthIncludingTrailingWhitespace;
    }
    /// <summary>أقل عرض للعمود: العنوان كامل على سطر واحد، و«إجراءات» بكل أزراره — فمفيش عنوان بيتقص ولا زرار بيختفي مهما المستخدم ضيّق.</summary>
    double MinW(int i) => i == ActionsColumn ? Math.Max(Measure(_cols[i].Title, true) + 34, RowButtons != null ? RowButtons.Count * 35 + 26 : 131) : Math.Max(62, Measure("🔽 " + _cols[i].Title, true) + 30);
    double[] Natural()
    {
        var w = new double[_cols.Count];
        for (int i = 0; i < w.Length; i++)
        {
            double head = MinW(i); if (i == ActionsColumn) { w[i] = head; continue; }
            double m = 0; foreach (var r in _rows.Take(80).Concat(Vms.Take(60).Select(v => v.Cells))) if (i < r.Length) m = Math.Max(m, Measure(r[i] ?? "")); if (i == StatusColumn || i == KindColumn || i == SortColumn) m += 24; else if (i == TagColumn) m += 16;
            w[i] = Math.Max(Math.Max(head, 62), Math.Min(m + 20, 360));
        }
        return w;
    }
    void FitColumns()
    {
        double room = _avail - (_checkable ? ChkW : 0) - 14; if (_avail < 60) return;
        if (!_userSized)
        {
            var w = Natural(); double extra = room - w.Sum(); var ix = Enumerable.Range(0, w.Length).Where(i => i != ActionsColumn).OrderBy(i => w[i]).ToList();
            for (int k = 0; k < ix.Count && extra > .5; k++)
            {
                double step = k + 1 < ix.Count ? Math.Min(w[ix[k + 1]] - w[ix[k]], extra / (k + 1)) : extra / (k + 1);
                for (int n = 0; n <= k; n++) w[ix[n]] += step; extra -= step * (k + 1);
            }
            for (int i = 0; i < w.Length; i++) _colW[i].Value = w[i];
        }
        _body.Width = Math.Max(_avail, _colW.Sum(c => c.Value) + (_checkable ? ChkW : 0) + 14);
    }
    /// <summary>العرض اتغيّر وسط الرسم: أول صف كان بيفضل على مقاسه القديم ومايبقاش تحت العناوين — بنقيس الصفوف الظاهرة تاني.</summary>
    void Realign() { foreach (var c in _list.GetRealizedContainers()) { foreach (var d in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(c).OfType<Layoutable>()) d.InvalidateMeasure(); c.InvalidateMeasure(); } }
    readonly DockPanel _body = new() { LastChildFill = true };
    readonly ScrollBar _vbar = new() { Orientation = Orientation.Vertical, AllowAutoHide = false, Width = Side, Visibility = ScrollBarVisibility.Visible };
    /// <summary>سكرول رأسي ظاهر دايماً على طرف الجدول حتى لو الأعمدة أعرض من الشاشة.</summary>
    void HookBar()
    {
        bool busy = false; ScrollViewer? sv = null;
        void Sync() { if (sv == null || busy) return; busy = true; double max = Math.Max(0, sv.Extent.Height - sv.Viewport.Height); _vbar.Maximum = max; _vbar.ViewportSize = sv.Viewport.Height; _vbar.LargeChange = sv.Viewport.Height; _vbar.SmallChange = 40; _vbar.Value = Math.Min(sv.Offset.Y, max); _vbar.IsVisible = max > 1; busy = false; }
        _list.TemplateApplied += (_, e) => { sv = e.NameScope.Find<ScrollViewer>("PART_ScrollViewer"); if (sv == null) return; sv.ScrollChanged += (_, _) => Sync(); sv.LayoutUpdated += (_, _) => Sync(); };
        _vbar.ValueChanged += (_, _) => { if (sv == null || busy) return; busy = true; sv.Offset = new Vector(sv.Offset.X, _vbar.Value); busy = false; };
    }
    readonly Grid _top = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(12, 12, 12, 8) };
    public string[]? SelectedRow { get; private set; }
    public event Action<string[]?>? SelectionChanged;

    public IReadOnlyList<string> CheckedIds => CheckedRows.Select(c => c.Length > 0 ? c[0] : "").ToList();
    public string? SelectedId => SelectedRow is { Length: > 0 } ? SelectedRow[0] : null;

    public void FocusSearch() => _search.Focus(); public void Find(string text) => _search.Text = text;

    public FilterTable(IEnumerable<Col> cols, bool checkable = false)
    {
        _cols = cols.ToList(); _checkable = checkable;
        _colW = _cols.Select(c => new ColW { Value = c.Width }).ToList();
        Background = B("CardBrush"); CornerRadius = new CornerRadius(12);
        BorderBrush = B("LineBrush"); BorderThickness = new Thickness(1); Padding = new Thickness(0);

        var root = new DockPanel { LastChildFill = true };

        var top = _top;
        _search.Watermark = "بحث… (كود/اسم/أي عمود)";
        _search.GetObservable(TextBox.TextProperty).Subscribe(new Obs(_ => Rebuild()));
        Grid.SetColumn(_search, 0); top.Children.Add(_search);
        Grid.SetColumn(_count, 1); top.Children.Add(_count);
        var clear = new Button { Content = "✕ إلغاء كل الفلاتر", Margin = new Thickness(8, 0, 0, 0) };
        StyleBtn(clear); clear.Click += (_, _) => { _colAllow.Clear(); BuildHeader(); Rebuild(); };
        Grid.SetColumn(clear, 2); top.Children.Add(clear);
        DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);

        var headerWrap = new Border { Background = HeadBg, Padding = new Thickness(6, 0, 6, 0) };
        var hrow = new StackPanel { Orientation = Orientation.Horizontal };
        if (_checkable) { _allChk.IsCheckedChanged += (_, _) => { if (!_quiet) ToggleAll(_allChk.IsChecked == true); }; hrow.Children.Add(new Border { Width = ChkW, BorderBrush = SepBrush, BorderThickness = new Thickness(0, 0, 1, 1), Child = _allChk }); }
        hrow.Children.Add(_headerCells);
        headerWrap.Child = hrow;
        DockPanel.SetDock(headerWrap, Dock.Top); _body.Children.Add(headerWrap);

        _list.SelectionMode = SelectionMode.Single;
        _list.ItemTemplate = new FuncDataTemplate<RowVM>((_, _) => BuildRow(), true);
        _list.SelectionChanged += (_, _) => { SelectedRow = (_list.SelectedItem as RowVM)?.Cells; SelectionChanged?.Invoke(SelectedRow); };
        _list.DoubleTapped += (_, _) => { if (_list.SelectedItem is RowVM r) RowActivated?.Invoke(r.Cells); };
        _list.Padding = new Thickness(0);
        // من غير حشو حوالين الصف: الصفوف تلزق في بعض زي الإكسل والأعمدة تيجي تحت عناوينها بالظبط
        _list.Styles.Add(new Avalonia.Styling.Style(x => Avalonia.Styling.Selectors.OfType<ListBoxItem>(x)) { Setters = { new Avalonia.Styling.Setter(ListBoxItem.PaddingProperty, new Thickness(6, 0)), new Avalonia.Styling.Setter(ListBoxItem.MinHeightProperty, 0.0) } });
        _list.Background = Brushes.White;
        ScrollViewer.SetVerticalScrollBarVisibility(_list, ScrollBarVisibility.Hidden); ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        _body.Children.Add(_list);
        var hsv = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, AllowAutoHide = false, Content = _body };
        hsv.SizeChanged += (_, e) => { if (Math.Abs(e.NewSize.Width - _avail) < 1) return; _avail = e.NewSize.Width; FitColumns(); Avalonia.Threading.Dispatcher.UIThread.Post(Realign, Avalonia.Threading.DispatcherPriority.Loaded); };
        void Slide() { double r = Math.Max(0, hsv.Extent.Width - hsv.Viewport.Width - hsv.Offset.X); double tail = _headerCells.TranslatePoint(new Point(_headerCells.Bounds.Width, 0), _body) is { } q ? _body.Bounds.Width - q.X : 8; _pin.X = -Math.Max(0, r - tail); /* لازق في حافة الجدول بالظبط: لا خطه يستخبى ولا عمود تاني يبان من وراه */ } hsv.ScrollChanged += (_, _) => Slide(); hsv.LayoutUpdated += (_, _) => Slide();
        HookBar(); DockPanel.SetDock(_vbar, Dock.Right); root.Children.Add(_vbar); root.Children.Add(hsv); MinHeight = 130;

        Child = root;
        BuildHeader();
    }

    /// <summary>مقبض تكبير/تصغير: which = العمود اللي بيتغيّر، dir = 1 لو السحب لجوّه الشمال بيكبّر و −1 لو بيصغّر.</summary>
    Border Grip(Func<int> which, Func<int> dir)
    {
        var g = new Border { Width = 11, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.SizeWestEast), VerticalAlignment = VerticalAlignment.Stretch }; double w0 = 0, x0 = 0; int c = 0, d = 1; bool on = false;
        g.PointerPressed += (_, e) => { on = true; c = which(); d = dir(); w0 = _colW[c].Value; x0 = e.GetPosition(this).X; e.Pointer.Capture(g); e.Handled = true; };
        g.PointerMoved += (_, e) => { if (on) { _userSized = true; double mn = MinW(c); _colW[c].Value = Math.Clamp(w0 + d * (e.GetPosition(this).X - x0), mn, Math.Max(mn, 650)); FitColumns(); } };
        g.PointerReleased += (_, e) => { if (on) { on = false; e.Pointer.Capture(null); e.Handled = true; } }; return g;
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
                Content = new TextBlock { Text = noFilter ? _cols[i].Title : (filtered ? "🔽 " : "") + _cols[i].Title + (filtered ? "" : " ▾"), FontWeight = FontWeight.Bold, Foreground = B("InkBrush"), TextWrapping = TextWrapping.NoWrap, TextAlignment = TextAlignment.Center },
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Padding = new Thickness(0, 8, 0, 8), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch
            };
            if (!noFilter) btn.Click += (_, _) => OpenColumnFilter(btn, col);

            // مقبض السحب لتكبير/تصغير العمود (زي بايثون QHeaderView.Interactive)
            // «إجراءات» ليه مقبضين: خطه الشمال وخطه اليمين. وهو مثبّت قدام المستخدم خطه اليمين بيوسّعه هو، ولما يبقى في مكانه الطبيعي الخط اليمين هو حدّ العمود اللي قبله.
            var grip = Grip(() => col, () => 1); var cellG = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            Grid.SetColumn(btn, 1); Grid.SetColumn(grip, 2); cellG.Children.Add(btn); cellG.Children.Add(grip);
            if (noFilter && col > 0) cellG.Children.Add(Grip(() => _pin.X < -1 ? col : col - 1, () => _pin.X < -1 ? -1 : 1)); else cellG.Children.Add(new Border { Width = 11 });   // نفس المساحة على الناحيتين عشان العنوان ييجي في النص بالظبط
            var cellBox = new Border { BorderBrush = SepBrush, BorderThickness = new Thickness(0, 0, 1, 1), Child = cellG };   // خطوط الهيدر (عمودي + تحتي)
            cellBox.Bind(WidthProperty, new Binding(nameof(ColW.Value)) { Source = _colW[col] });
            if (noFilter) Pin(cellBox, true);
            _headerCells.Children.Add(cellBox);
        }
    }

    // صف واحد (قالب): تشيك بوكس (binding على Checked) + خلايا (binding على Cells[i]) — virtualization-safe
    Control BuildRow()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (_checkable)
        {
            var cb = new CheckBox { HorizontalAlignment = HorizontalAlignment.Center, MinWidth = 0, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
            cb.Bind(CheckBox.IsCheckedProperty, new Binding(nameof(RowVM.Checked)) { Mode = BindingMode.TwoWay });
            row.Children.Add(new Border { Width = ChkW, BorderBrush = SepBrush, BorderThickness = new Thickness(0, 0, 1, 1), Child = cb });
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
                if (RowButtons != null) foreach (var b in RowButtons) { var ob = OpButton(b.Glyph, b.Color, b.Run); ToolTip.SetTip(ob, b.Tip); ops.Children.Add(ob); }
                else {
                ops.Children.Add(OpButton("👁", "#0EA5A4", c => RowPreview?.Invoke(c)));
                ops.Children.Add(OpButton("✎", "#2B6CFF", c => RowEdit?.Invoke(c)));
                ops.Children.Add(OpButton("🗑", "#EF4444", c => RowDelete?.Invoke(c))); }
                inner = ops;
            }
            else if (i == TagColumn)
            {
                var sp = new DockPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                sp.Children.Add(new Border { [DockPanel.DockProperty] = Dock.Left, Margin = new Thickness(0, 0, 6, 0), Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.Parse("#14B8A6")), VerticalAlignment = VerticalAlignment.Center });
                var tg = new CellText { Foreground = B("InkBrush"), VerticalAlignment = VerticalAlignment.Center };
                tg.Bind(TextBlock.TextProperty, new Binding($"Cells[{i}]"));
                sp.Children.Add(tg); inner = sp;
            }
            else
            {
                var tb = new CellText { Foreground = B("InkBrush"),
                    VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
                tb.Bind(TextBlock.TextProperty, new Binding($"Cells[{i}]") { Converter = SizeDir });
                inner = tb;
            }
            var cell = new Border { Padding = new Thickness(8, 9, 8, 9),
                BorderBrush = SepBrush, BorderThickness = new Thickness(0, 0, 1, 1), Child = inner };   // يمين + تحت = شبكة كاملة لكل خلية
            cell.Bind(WidthProperty, new Binding(nameof(ColW.Value)) { Source = _colW[i] });
            if (i == ActionsColumn) { Pin(cell, false); cell.Bind(Border.BackgroundProperty, new Binding(nameof(RowVM.Even)) { Converter = ZebraBg }); }
            row.Children.Add(cell);
        }
        var outer = new Border { Child = row };   // الخلفية للتظليل المتبادل؛ الخطوط من إطار كل خلية
        outer.Bind(Border.BackgroundProperty, new Binding(nameof(RowVM.Even)) { Converter = ZebraBg });
        if (RowStyle is { } rs)
        {
            outer.Bind(Border.BackgroundProperty, new Binding(nameof(RowVM.Cells)) { Converter = new FuncValueConverter<string[]?, IBrush>(c => c != null && rs(c).Bg is string g ? new SolidColorBrush(Color.Parse(g)) : Brushes.White) });
            foreach (var tb in row.Children.OfType<Border>().Select(b => b.Child).OfType<TextBlock>())
            {
                tb.Bind(TextBlock.ForegroundProperty, new Binding(nameof(RowVM.Cells)) { Converter = new FuncValueConverter<string[]?, IBrush>(c => c != null && rs(c).Fg is string g ? new SolidColorBrush(Color.Parse(g)) : B("InkBrush")) });
                tb.Bind(TextBlock.FontWeightProperty, new Binding(nameof(RowVM.Cells)) { Converter = new FuncValueConverter<string[]?, FontWeight>(c => c != null && rs(c).Bold ? FontWeight.Bold : FontWeight.Normal) });
            }
        }
        return outer;
    }

    // زرار عملية صغير (أيقونة) — بياخد صفوف الـRowVM من الـDataContext وقت الضغط
    static Button OpButton(string glyph, string bg, Action<string[]> ev)
    {
        var b = new Button { Content = glyph, Width = 30, Height = 27, Padding = new Thickness(0),
            CornerRadius = new CornerRadius(7), Background = new SolidColorBrush(Color.Parse(bg)), Foreground = Brushes.White,
            FontSize = 13, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(0) }; b.Classes.Add("op");
        b.Click += (s, e) => { if ((s as Control)?.DataContext is RowVM rv) ev(rv.Cells); e.Handled = true; };
        return b;
    }

    static bool IsGreen(object? v) => v is string s && s is "اتفوترت ✓" or "تمت المراجعة ✓" or "نهائية" or "Valid" or "معتمد" or "خرجت" or "معتمد للفوترة" or "تمت الفوترة" or "مصروف بالكامل" or "نشط" or "معتمد ✓" or "موجّه ✓" or "محصّل" or "مسجلة" or "مفعّل" or "مسدّد" or "دائن له" or "على رأس العمل" or "بالداخل" or "حضور" or "✓ خرج" or "مرتجعة" or "بدون تأخير" or "متوفر" or "مكتمل" or "مسعّر" or "مطابق ✓" or "سارية";
    static bool IsRed(object? v) => v is "Invalid" or "Rejected" or "Error" or "مرفوض" or "مرتد" or "ملغي" or "ملغاة" or "موقوف" or "مدين عليه" or "ملغى" or "سالب" or "نافد" or "مفقودة";
    static readonly FuncValueConverter<object?, IBrush> StatusBg = new(v => v is string { Length: > 0 } ? (IsRed(v) ? new SolidColorBrush(Color.Parse("#FEE2E2")) : IsGreen(v) ? new SolidColorBrush(Color.Parse("#E6F7EC")) : new SolidColorBrush(Color.Parse("#FFF4E6"))) : Brushes.Transparent);
    static readonly FuncValueConverter<object?, IBrush> StatusFg = new(v => IsRed(v) ? new SolidColorBrush(Color.Parse("#B91C1C")) : IsGreen(v) ? new SolidColorBrush(Color.Parse("#1F9D55")) : new SolidColorBrush(Color.Parse("#C77700")));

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

    // ---- البحث: أ/إ/آ = ا، ى = ي، ة = ه، والأرقام العربي = الإنجليزي، والمسافات الزيادة مالهاش لازمة
    public static string Fold(string? s)
    {
        if (string.IsNullOrEmpty(s)) return ""; var b = new System.Text.StringBuilder(s.Length); bool sp = true;
        foreach (char c0 in s)
        {
            char c = c0 switch { 'أ' or 'إ' or 'آ' or 'ٱ' => 'ا', 'ى' => 'ي', 'ة' => 'ه', >= '٠' and <= '٩' => (char)('0' + (c0 - '٠')), _ => c0 };
            if (c == 'ـ' || c is >= '\u064B' and <= '\u0652' || c is '\u200E' or '\u200F') continue;
            if (char.IsWhiteSpace(c)) { if (!sp) b.Append(' '); sp = true; } else { b.Append(char.ToLowerInvariant(c)); sp = false; }
        }
        return b.ToString().TrimEnd();
    }
    string[]? _foldC; string[] _fold => _foldC ??= _rows.Select(r => string.Join('\u0001', r.Select(Fold))).ToArray();   // بيتجهّز أول ما حد يبحث بس
    static string Cell(string[] r, int col) => col < r.Length ? r[col] ?? "" : "";
    /// <summary>الصفوف اللي عدّت البحث وفلاتر الأعمدة (skip = عمود مايتحسبش).</summary>
    IEnumerable<string[]> Pass(int skip = -1)
    {
        string q = Fold(_search.Text);
        for (int n = 0; n < _rows.Count; n++)
        {
            if (q.Length > 0 && !_fold[n].Contains(q, StringComparison.Ordinal)) continue; bool ok = true;
            foreach (var (col, allow) in _colAllow) if (col != skip && !allow.Contains(Cell(_rows[n], col))) { ok = false; break; }
            if (ok) yield return _rows[n];
        }
    }
    /// <summary>«يوم/شهر/سنة [ساعة]» ← مفتاح فرز زمني.</summary>
    static string DKey(string s) { var m = System.Text.RegularExpressions.Regex.Match(s, @"^\s*(\d{2})/(\d{2})/(\d{4})(.*)$"); return m.Success ? m.Groups[3].Value + m.Groups[2].Value + m.Groups[1].Value + m.Groups[4].Value : s; }
    static double? Num(string s) { s = s.Replace("\u200E", "").Replace(",", "").Replace("$", "").Replace("%", "").Trim(); return s.Length > 0 && s.Length < 16 && double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null; }

    /// <summary>فلتر عمود زي الإكسل — نقل _FilterDialog: بحث، تحديد الكل للظاهر بس، فرز القيم، وعدد كل قيمة. القيم من الصفوف اللي عدّت باقي الفلاتر.</summary>
    void OpenColumnFilter(Control anchor, int col)
    {
        var count = Pass(col).GroupBy(r => Cell(r, col)).ToDictionary(g => g.Key, g => g.Count()); if (count.Count == 0) return;
        var cur = _colAllow.TryGetValue(col, out var a) ? a : null; bool nums = count.Keys.Where(k => k != "").All(k => Num(k) != null), desc = false;
        var items = count.Keys.Select(v => new FilterItem(v, cur == null || cur.Contains(v), count[v])).ToList();
        string[] gr = { "أول", "ثاني", "تجاري", "تالت", "ثالث", "رابع", "خامس" }; bool grades = !nums && count.Keys.All(k => k == "" || gr.Contains(k));
        IEnumerable<FilterItem> Sorted(IEnumerable<FilterItem> l) { if (grades) { var z = l.OrderBy(i => i.Val == ""); return desc ? z.ThenByDescending(i => Array.IndexOf(gr, i.Val)) : z.ThenBy(i => Array.IndexOf(gr, i.Val)); } var o = l.OrderBy(i => i.Val == ""); return nums ? desc ? o.ThenByDescending(i => Num(i.Val) ?? 0) : o.ThenBy(i => Num(i.Val) ?? 0) : desc ? o.ThenByDescending(i => DKey(i.Val), StringComparer.CurrentCulture) : o.ThenBy(i => DKey(i.Val), StringComparer.CurrentCulture); }

        var panel = new StackPanel { Spacing = 6, Margin = new Thickness(10), MinWidth = 270, FlowDirection = FlowDirection.RightToLeft };
        panel.Children.Add(new TextBlock { Text = "تصفية: " + _cols[col].Title, FontWeight = FontWeight.Bold, Foreground = B("InkBrush") });
        var sb = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 }; var up = new Button { Content = "⬆ تصاعدي" }; var dn = new Button { Content = "⬇ تنازلي" }; StyleBtn(up); StyleBtn(dn); sb.Children.Add(up); sb.Children.Add(dn); panel.Children.Add(sb);
        var search = new TextBox { Watermark = "🔍 بحث في القيم…" }; panel.Children.Add(search);
        var all = new CheckBox { Content = "(تحديد الكل)", IsThreeState = false }; panel.Children.Add(all);
        var note = new TextBlock { FontSize = 12, Foreground = B("MutedBrush") };
        var list = new ListBox { MaxHeight = 250, SelectionMode = SelectionMode.Single, ItemTemplate = new FuncDataTemplate<FilterItem>((it, _) => { var cb = new CheckBox { Content = it.Display }; cb.Bind(CheckBox.IsCheckedProperty, new Binding(nameof(FilterItem.On)) { Mode = BindingMode.TwoWay, Source = it }); return cb; }, true) };
        panel.Children.Add(list); panel.Children.Add(note);
        var flyout = new Flyout(); var apply = new Button { Content = "تطبيق" }; StyleBtn(apply, true); var one = new Button { Content = "إلغاء فلتر العمود", IsEnabled = cur != null }; StyleBtn(one); var allF = new Button { Content = "🧹 إلغاء كل التصفية", IsEnabled = _colAllow.Count > 0 }; StyleBtn(allF);

        List<FilterItem> shown = items; bool quiet = false;
        void Sync() { if (quiet) return; quiet = true; int on = shown.Count(i => i.On), tot = items.Count(i => i.On); all.IsChecked = shown.Count > 0 && on == shown.Count ? true : on == 0 ? false : null; note.Text = $"محدد {tot:N0} من {items.Count:N0} قيمة" + (shown.Count < items.Count ? $" — ظاهر {shown.Count:N0}" : ""); apply.IsEnabled = (Fold(search.Text) == "" ? tot : on) > 0; quiet = false; }
        void Draw() { string q = Fold(search.Text); shown = Sorted(q == "" ? items : items.Where(i => Fold(i.Val == "" ? "(فارغ)" : i.Val).Contains(q, StringComparison.Ordinal))).ToList(); list.ItemsSource = shown; Sync(); }
        foreach (var it in items) it.PropertyChanged += (_, _) => Sync();
        search.TextChanged += (_, _) => Draw(); up.Click += (_, _) => { desc = false; Draw(); }; dn.Click += (_, _) => { desc = true; Draw(); };
        all.IsCheckedChanged += (_, _) => { if (quiet) return; bool on = all.IsChecked == true; quiet = true; foreach (var it in shown) it.On = on; quiet = false; Sync(); };      // بيأثر على اللي ظاهر في البحث بس
        /* زي الإكسل: لو فيه بحث مكتوب، بيتطبق اللي ظاهر ومتعلّم بس */ void Apply() { var chosen = (Fold(search.Text) == "" ? items : shown).Where(i => i.On).Select(i => i.Val).ToHashSet(); if (chosen.Count == 0) return; if (chosen.Count == items.Count) _colAllow.Remove(col); else _colAllow[col] = chosen; BuildHeader(); Rebuild(); flyout.Hide(); }
        apply.Click += (_, _) => Apply(); panel.AddHandler(KeyDownEvent, (_, e) => { if (e.Key == Avalonia.Input.Key.Enter && e.Source is not Button { IsFocused: true } or CheckBox) { e.Handled = true; Apply(); } }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        one.Click += (_, _) => { _colAllow.Remove(col); BuildHeader(); Rebuild(); flyout.Hide(); };
        allF.Click += (_, _) => { _colAllow.Clear(); BuildHeader(); Rebuild(); flyout.Hide(); };
        panel.Children.Add(new WrapPanel { Margin = new Thickness(0, 6, 0, 0), Children = { apply, one, allF } }); foreach (var b in new[] { apply, one, allF }) b.Margin = new Thickness(0, 0, 6, 6);
        Draw(); flyout.Content = panel; flyout.Opened += (_, _) => search.Focus(); FlyoutBase.SetAttachedFlyout(anchor, flyout); flyout.ShowAt(anchor); FilterPanel = panel;
    }
    /// <summary>للاختبار: محتوى آخر فلتر اتفتح.</summary>
    public Control? FilterPanel; public void OpenFilter(int col) => OpenColumnFilter(_headerCells.Children[col], col);
    public int FilterCount => _colAllow.Count;

    /// <summary>keepHidden: المحدد اللي مش في البيانات الجديدة بيفضل محدد (بحث/فلتر)، غير كده بيتشال (اتمسح أو اتغيّر).</summary>
    public void SetData(List<string[]> rows, bool keepHidden = false)
    {
        _rows = rows ?? new(); _foldC = null;
        if (_marks.Count > 0)
        {
            var now = new Dictionary<object, string[]>(); foreach (var r in _rows) now[K(r)] = r;
            foreach (var k in _marks.Keys.ToList()) if (now.TryGetValue(k, out var c)) _marks[k] = c; else if (!keepHidden) _marks.Remove(k);
        }
        SelectedRow = null; Rebuild();
    }

    IEnumerable<string[]> VisibleRaw() => Pass();

    void Rebuild()
    {
        var vis = Pass().Select((r, idx) => new RowVM(r, _marks.Count > 0 && _marks.ContainsKey(K(r)), Marked) { Even = idx % 2 == 0 }).ToList();
        _list.ItemsSource = vis; FitColumns(); MarksDone(); Avalonia.Threading.Dispatcher.UIThread.Post(Realign, Avalonia.Threading.DispatcherPriority.Loaded);
        _count.Text = vis.Count == _rows.Count ? $"{vis.Count:N0} صف" : $"{vis.Count:N0} من {_rows.Count:N0} صف"; CountChanged?.Invoke();
    }

    /// <summary>تحديد الكل = الظاهر بس (زي البايثون)، والإلغاء بيشيل كل المحدد حتى المخفي.</summary>
    void ToggleAll(bool on) { _quiet = true; _marks.Clear(); foreach (var r in Vms) { r.Checked = on; if (on) _marks[K(r.Cells)] = r.Cells; } _quiet = false; MarksDone(); }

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

public static class SearchExt
{
    /// <summary>بحث نصي زي ما المستخدم بيكتب: من غير فرق بين أ/ا، ة/ه، ى/ي، والأرقام العربي والإنجليزي.</summary>
    public static bool Hit(this string? text, string? q) { string f = FilterTable.Fold(q); return f == "" || FilterTable.Fold(text).Contains(f, StringComparison.Ordinal); }
}
