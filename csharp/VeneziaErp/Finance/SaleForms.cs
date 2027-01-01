using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using VeneziaErp.Data;
using VeneziaErp.Logic;
using Sa = VeneziaErp.Data.Fin.Sa;

namespace VeneziaErp;

/// <summary>جدول أصناف التصريح والفاتورة: كود/باركود/F2 باختيار كذا صنف، والأمتار والإجماليات بتتحسب مع الكتابة — نقل PermitEditor/InvoiceEditor.</summary>
public sealed class SaleGrid : StackPanel
{
    sealed class R { public Grid G = null!; public TextBox Code = null!, Tone = null!, Boxes = null!, Qty = null!, Price = null!, Disc = null!; public TextBlock No = null!, Name = null!, Size = null!, Sort = null!, Color = null!, Mpb = null!, Net = null!, Vat = null!, Tot = null!; public Sa.Line L = new(); public bool Busy; }
    readonly List<R> _rows = new(); readonly StackPanel _body = new(); readonly bool _export, _inv, _ro, _canPrice; readonly double _vat; readonly Window _w; R? _cur; readonly TextBox _scan = new() { Watermark = "امسح الباركود أو اكتب كود الصنف… (F2 للبحث)", MinWidth = 320 }; readonly TextBlock _title = Ui.Text("الأصناف", 15, bold: true);
    ScrollViewer _sv = null!; public void Room(double h) => _sv.MaxHeight = Math.Max(380, h);
    public Action? Changed; public Action<string>? Warn; static string N(double v, int d = 2) => v == 0 ? "" : v.ToString(d == 3 ? "0.###" : "0.00##", CultureInfo.InvariantCulture); static double V(TextBox t) => Fin.ToNumber(t.Text);
    static readonly (string T, double W)[] PC = { ("م", .35), ("الكود", 1.5), ("الصنف", 2.3), ("المقاس", .8), ("الفرز", .65), ("اللون", .85), ("التون", .8), ("م/كرتونة", .75), ("الكراتين", .85), ("الأمتار م2", .95), ("السعر", .95), ("خصم %", .65), ("الإجمالي", 1.15) }, IC = { ("م", .35), ("كود الصنف", 1.5), ("اسم الصنف", 2.4), ("المقاس", .8), ("الفرز", .65), ("اللون", .85), ("الكراتين", .85), ("المتر م2", .95), ("السعر", .95), ("خصم %", .65), ("الصافي", 1.05), ("الضريبة", .95), ("الإجمالي", 1.15) };
    (string T, double W)[] Cs => _inv ? IC : PC;
    readonly bool _lock;
    /// <summary>lockQty: فاتورة تبع إذن صرف — الأصناف مقفولة، والكمية والسعر والخصم مفتوحين لحد الاعتماد.</summary>
    public SaleGrid(Window w, bool export, bool invoice, double vat, bool readOnly, bool lockQty = false)
    {
        _w = w; _lock = lockQty; _export = export; _inv = invoice; _vat = vat; _ro = readOnly; _canPrice = Session.Has("price_edit") || export; Spacing = 7; if (export) _scan.MinWidth = 210; var bar = new WrapPanel(); bar.Children.Add(_title); _title.Margin = new Thickness(0, 0, 18, 0);
        if (!_ro && !_lock) { bar.Children.Add(_scan); foreach (var b in new[] { Ui.Btn(export ? "📦 أصناف التصدير (F2)" : "🔍 بحث عن صنف (F2)", "blue", () => _ = Find("")), export ? Ui.Btn("🔍 فرز تالت ورابع وخامس", "amber", () => _ = Find("", true)) : null, Ui.Btn("+ سطر", "", () => Add().Code.Focus()), Ui.Btn("حذف السطر", "danger", () => { if (_cur != null) Del(_cur); else Warn?.Invoke("دوس على السطر اللي عايز تحذفه الأول"); }) }.OfType<Button>()) { b.Margin = new Thickness(7, 0, 0, 0); bar.Children.Add(b); } Live(_scan, id => { Fill(Free(), id); _scan.Text = ""; _scan.Focus(); }, () => true); _scan.KeyDown += (_, e) => { if (e.Key == Key.Enter && !e.Handled) { e.Handled = true; _ = Scan(); } }; }
        var h = Row(); h.Background = Ui.C("#334155"); for (int i = 0; i < Cs.Length; i++) { var t = Ui.Text(Cs[i].T, 12.5, "#FFFFFF", true); t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(2, 8); Grid.SetColumn(t, i); h.Children.Add(t); }
        _sv = new ScrollViewer { MaxHeight = 380, Content = _body };
        Children.Add(bar); Children.Add(new Border { BorderBrush = Ui.C("#CBD5E1"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Background = Brushes.White, ClipToBounds = true, Child = new DockPanel { Children = { Dock_(h), _sv } } }); if (!_ro) Children.Add(Ui.Hint(_lock ? "الأصناف مقفولة لأن المخزن صرفها. الكمية والسعر يتعدّلوا لحد الاعتماد — ولو الكمية اتغيّرت المخزن والمراجع والمدير بيوصلهم علم." : _inv ? "اكتب الكراتين أو المتر والتاني يتحسب لوحده." : "اكتب عدد الكراتين والأمتار بتتحسب لوحدها (الكراتين × متر الكرتونة)."));
    }
    static Control Dock_(Control c) { DockPanel.SetDock(c, Dock.Top); return c; }
    Grid Row() { var g = new Grid(); foreach (var c in Cs) g.ColumnDefinitions.Add(new ColumnDefinition(c.W, GridUnitType.Star)); return g; }
    R Add(Row? src = null)
    {
        var r = new R { G = Row() }; r.G.Margin = new Thickness(0, 1); int c = 0; TextBlock B(bool strong = false) { var t = new CellText { FontSize = 12.5, Foreground = Ui.C(strong ? "#0F172A" : "#475569"), FontWeight = strong ? FontWeight.Bold : FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center }; t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(3, 0); var bx = Ui.Box(t, true); Grid.SetColumn(bx, c++); r.G.Children.Add(bx); return t; }
        TextBox X(bool lockd = false) { var t = new TextBox { BorderBrush = Ui.C("#94A3B8"), Margin = new Thickness(1), Padding = new Thickness(5, 5), FontSize = 13, IsReadOnly = _ro || lockd, MinWidth = 0, Background = Ui.C(_ro || lockd ? "#F8FAFC" : "#F0FDFA") }; t.GotFocus += (_, _) => _cur = r; Grid.SetColumn(t, c++); r.G.Children.Add(t); return t; }
        r.No = B(); r.Code = X(_lock); r.Name = B(); r.Size = B(); r.Sort = B(); r.Color = B(); if (!_inv) { r.Tone = X(); r.Mpb = B(); } r.Boxes = X(); r.Qty = X(!_inv); r.Price = X(); r.Disc = X(); if (_inv) { r.Net = B(); r.Vat = B(); } r.Tot = B(true);
        _rows.Add(r); _body.Children.Add(r.G); r.No.Text = _rows.Count.ToString(); r.L.Vat = _vat; if (src != null) Load(r, src);
        if (!_ro)
        {
            Live(r.Code, id => { Fill(r, id); r.Boxes.Focus(); }, () => !r.Busy && (r.Code.Text ?? "").Trim() != r.L.Code);
            r.Code.LostFocus += (_, _) => { if (!_pick) _ = Resolve(r); }; r.Code.KeyDown += (_, e) => { if (e.Key == Key.Enter && !e.Handled) { e.Handled = true; _ = Resolve(r, true); } }; r.Boxes.TextChanged += (_, _) => Edit(r, true); r.Qty.TextChanged += (_, _) => { if (_inv) Edit(r, false); }; r.Price.TextChanged += (_, _) => Edit(r, null); r.Price.LostFocus += (_, _) => { if (double.TryParse(r.Price.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pv) && pv > 0) r.Price.Text = pv.ToString("0.00##", System.Globalization.CultureInfo.InvariantCulture); }; r.Disc.TextChanged += (_, _) => Edit(r, null); if (!_inv) r.Tone.TextChanged += (_, _) => r.L.Tone = r.Tone.Text ?? "";
            foreach (var t in new[] { r.Boxes, r.Qty, r.Price, r.Disc }) { t.GotFocus += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(t.SelectAll); t.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; int i = _rows.IndexOf(r); if (_lock) { if (i < _rows.Count - 1) _rows[i + 1].Price.Focus(); return; } if (i == _rows.Count - 1) Add(); _rows[i + 1].Code.Focus(); } }; }
        }
        return r;
    }
    void Del(R r) { _body.Children.Remove(r.G); _rows.Remove(r); _cur = null; for (int i = 0; i < _rows.Count; i++) _rows[i].No.Text = (i + 1).ToString(); if (_rows.Count == 0) Add(); Total(); }
    void Load(R r, Row s) { r.Busy = true; r.L = new Sa.Line { ItemId = s.L("item_id"), Code = s.S("code"), Gs1 = s.S("gs1"), Description = s.S("description"), Size = s.S("size"), Sorting = s.S("sorting"), Color = s.S("color"), Tone = s.S("tone"), Mpb = s.ContainsKey("mpb") ? s.D("mpb") : s.D("boxes") != 0 ? s.D("qty") / s.D("boxes") : 0, Boxes = s.D("boxes"), Qty = s.D("qty"), Price = s.D("unit_price"), Disc = s.D("discount_pct"), Vat = _ro ? s.D("vat_rate") : _vat }; Show(r); r.Boxes.Text = N(r.L.Boxes, 3); r.Qty.Text = N(r.L.Qty, 3); r.Price.Text = N(r.L.Price); r.Disc.Text = N(r.L.Disc, 3); r.Busy = false; Calc(r); }
    void Show(R r) { var l = r.L; r.Code.Text = l.Code; r.Name.Text = l.Description; ToolTip.SetTip(r.Name, l.Description); r.Size.Text = l.Size; r.Sort.Text = l.Sorting; r.Color.Text = l.Color; if (!_inv) { r.Tone.Text = l.Tone; r.Mpb.Text = N(l.Mpb, 3); } }
    void Edit(R r, bool? boxes)
    {
        if (r.Busy) return; r.Busy = true; if (boxes == true) { r.L.Boxes = V(r.Boxes); if (!_inv || r.L.Mpb != 0) { r.L.Qty = _inv ? Services.R3Round(r.L.Boxes * r.L.Mpb) : Cycle.M2(r.L.Boxes, r.L.Mpb); r.Qty.Text = N(r.L.Qty, 3); } } else if (boxes == false) { r.L.Qty = V(r.Qty); if (r.L.Mpb != 0) { r.L.Boxes = Services.R3Round(r.L.Qty / r.L.Mpb); r.Boxes.Text = N(r.L.Boxes, 3); } } else { r.L.Price = V(r.Price); r.L.Disc = V(r.Disc); }
        r.Busy = false; Calc(r); Total();
    }
    void Calc(R r) { var c = Services.CalcLine(r.L.Qty, r.L.Price, r.L.Disc, r.L.Vat); if (_inv) { r.Net.Text = Fin.M(c.Net); r.Vat.Text = Fin.M(c.Vat); } r.Tot.Text = Fin.M(c.Total); }
    public void Total() { int n = _rows.Count(r => r.L.Code != ""); _title.Text = $"الأصناف  ({n} صنف)"; Changed?.Invoke(); }
    void Fill(R r, long id)
    {
        var it = Sa.Item(id); string gd = Services.CanonSorting(it.S("sorting"));   // كل الفروز مسموحة في التصدير (قرار المستخدم 31-12-2026) — قايمة أسعار التصدير فيها أول وثاني بس
        if (_export && gd is not ("أول" or "ثاني") && Sa.ExportPrice(it) == 0) Warn?.Invoke($"الصنف {it.S("code")} فرزه «{it.S("sorting")}» ومالوش سعر تصدير — اكتب السعر بالدولار في السطر.");
        r.Busy = true; double bx = r.L.Boxes == 0 ? 1 : r.L.Boxes; r.L = new Sa.Line { ItemId = id, Code = it.S("code"), Gs1 = it.S("gs1"), Description = string.Join(" ", (_inv ? new[] { it.S("kind"), it.S("name"), it.S("color") } : new[] { it.S("kind"), it.S("name") }).Where(x => x != "")), Size = it.S("size"), Sorting = it.S("sorting"), Color = it.S("color"), Tone = r.L.Tone, Mpb = it.D("mpb"), Boxes = bx, Price = _export ? Sa.ExportPrice(it) : it.D("price"), Vat = _vat }; r.L.Qty = _inv ? Services.R3Round(bx * r.L.Mpb) : Cycle.M2(bx, r.L.Mpb);
        Show(r); r.Boxes.Text = N(bx, 3); r.Qty.Text = N(r.L.Qty, 3); r.Price.Text = N(r.L.Price); r.Disc.Text = ""; r.Price.IsReadOnly = !(_canPrice || r.L.Price == 0); r.Price.Background = Ui.C(r.Price.IsReadOnly ? "#F8FAFC" : "#F0FDFA"); r.Busy = false; Calc(r); if (_rows[^1] == r) Add(); Total();
    }
    // ------------------------------------------------ بحث فوري: الأصناف بتظهر تحت الخانة مع الكتابة، وEnter شغال زي ما هو (طلب المستخدم 31-12-2026)
    bool _pick; List<Db.ItemInfo>? _all; static List<string> Words(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
    void Live(TextBox tb, Action<long> done, Func<bool> on)
    {
        var box = new StackPanel(); var pop = new Avalonia.Controls.Primitives.Popup { PlacementTarget = tb, Placement = PlacementMode.Bottom, IsLightDismissEnabled = false, Child = new Border { Background = Brushes.White, BorderBrush = Ui.C("#94A3B8"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(3), Width = 560, FlowDirection = FlowDirection.RightToLeft, Child = box } }; Children.Add(pop); int sel = -1; List<long> ids = new();
        void Mark() { for (int i = 0; i < box.Children.Count; i++) if (box.Children[i] is Border b) b.Background = Ui.C(i == sel ? "#DBEAFE" : "#FFFFFF"); }
        void Hide() { pop.IsOpen = false; sel = -1; } void Take(int i) { if (i < 0 || i >= ids.Count) return; long id = ids[i]; Hide(); _pick = true; try { done(id); } finally { _pick = false; } }
        void Show_()
        {
            string t = (tb.Text ?? "").Trim(); if (t.Length < 2 || !tb.IsFocused || !on()) { Hide(); return; } _all ??= Db.AllItems(); var w = Words(t); string f = FilterTable.Fold(t);
            var l = _all.Where(x => w.All(q => (x.Code + " " + x.Name).Hit(q))).OrderBy(x => FilterTable.Fold(x.Code) == f ? 0 : FilterTable.Fold(x.Code).StartsWith(f) ? 1 : 2).ThenBy(x => x.Code.Length).Take(9).ToList(); ids = l.Select(x => x.Id).ToList(); box.Children.Clear(); sel = -1; if (l.Count == 0) { Hide(); return; }
            for (int i = 0; i < l.Count; i++) { int k = i; var x = l[i]; var g = new Grid { ColumnDefinitions = new ColumnDefinitions("140,*,75,65,95") }; int c = 0; foreach (var s in new[] { x.Code, x.Name, x.Size, x.Sorting, x.Color }) { var tx = new CellText { Text = s, FontSize = 13, Foreground = Ui.C(c == 0 ? "#0F172A" : "#475569"), FontWeight = c == 0 ? FontWeight.Bold : FontWeight.Normal, Margin = new Thickness(6, 7) }; var cb = new Border { Child = tx, BorderBrush = Ui.C("#CBD5E1"), BorderThickness = new Thickness(c == 0 ? 0 : 1, 0, 0, 0) }; Grid.SetColumn(cb, c++); g.Children.Add(cb); } var b = new Border { Child = g, Padding = new Thickness(6, 0), BorderBrush = Ui.C("#CBD5E1"), BorderThickness = new Thickness(0, 0, 0, i == l.Count - 1 ? 0 : 1), Background = Brushes.White, Cursor = new Cursor(StandardCursorType.Hand) }; b.PointerEntered += (_, _) => { sel = k; Mark(); }; b.PointerPressed += (_, e) => { e.Handled = true; Take(k); }; box.Children.Add(b); }
            pop.IsOpen = true;
        }
        tb.TextChanged += (_, _) => Show_(); tb.LostFocus += (_, _) => { if (!_pick) Hide(); }; tb.DetachedFromVisualTree += (_, _) => { Hide(); };
        tb.AddHandler(KeyDownEvent, (_, e) => { if (!pop.IsOpen) return; if (e.Key == Key.Down) { sel = Math.Min(sel + 1, ids.Count - 1); Mark(); e.Handled = true; } else if (e.Key == Key.Up) { sel = Math.Max(sel - 1, -1); Mark(); e.Handled = true; } else if (e.Key == Key.Escape) { Hide(); e.Handled = true; } else if (e.Key == Key.Enter) { if (sel >= 0) { e.Handled = true; Take(sel); } else Hide(); } }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }
    /// <summary>للاختبار: الأصناف المعروضة تحت الخانة.</summary>
    public int Suggested => Children.OfType<Avalonia.Controls.Primitives.Popup>().Where(p => p.IsOpen).Sum(p => ((StackPanel)((Border)p.Child!).Child!).Children.Count);
    R Free() => _rows.FirstOrDefault(x => x.L.Code == "" && string.IsNullOrWhiteSpace(x.Code.Text)) ?? Add();
    public async Task Find(string text, bool others = false) { if (_lock) return; var p = new ItemPicker(_export, text, others); await p.ShowDialog(_w); foreach (long id in p.PickedIds) Fill(Free(), id); }
    async Task Scan() { string t = (_scan.Text ?? "").Trim(); if (t == "") return; long id = Sa.FindItem(t); if (id != 0) Fill(Free(), id); else await Find(t); _scan.Text = ""; _scan.Focus(); }
    async Task Resolve(R r, bool next = false)
    {
        string t = (r.Code.Text ?? "").Trim(); if (r.Busy || t == r.L.Code) { if (next) r.Boxes.Focus(); return; } if (t == "") { r.L = new Sa.Line { Vat = _vat }; r.Busy = true; Show(r); foreach (var x in new[] { r.Boxes, r.Qty, r.Price, r.Disc }) x.Text = ""; r.Busy = false; Calc(r); Total(); return; }
        r.Busy = true; long id = Sa.FindItem(t); if (id == 0) { var p = new ItemPicker(_export, t); await p.ShowDialog(_w); id = p.PickedIds.FirstOrDefault(); foreach (long x in p.PickedIds.Skip(1)) Fill(Free(), x); } r.Busy = false; if (id == 0) { r.Busy = true; r.Code.Text = r.L.Code; r.Busy = false; return; } Fill(r, id); if (next) r.Boxes.Focus();
    }
    /// <summary>للاختبار: كتابة سطر زي المستخدم.</summary>
    public void Type(string code, double boxes, double? price = null, double disc = 0) { var r = Free(); long id = Sa.FindItem(code); if (id == 0) throw new FinError("الصنف مش موجود " + code); Fill(r, id); r.Boxes.Text = N(boxes, 3); if (price is double p) r.Price.Text = N(p); r.Disc.Text = N(disc, 3); }
    public void Set(IEnumerable<Row> lines) { _rows.Clear(); _body.Children.Clear(); var list = lines as IList<Row> ?? lines.ToList(); if (list.Count <= 120) { foreach (var l in list) Add(l); SetTail(); return; } int i = 0; void Step() { var sw = System.Diagnostics.Stopwatch.StartNew(); while (i < list.Count && sw.ElapsedMilliseconds < 40) Add(list[i++]); if (i < list.Count) Avalonia.Threading.Dispatcher.UIThread.Post(Step, Avalonia.Threading.DispatcherPriority.Background); else SetTail(); } Step(); }
    void SetTail() { if (!_ro) { Add(); if (_rows.Count == 1) { Add(); Add(); } } Total(); }
    public List<Sa.Line> Lines() => _rows.Where(r => r.L.Code != "").Select(r => r.L).ToList();
    public bool Pending => _rows.Any(r => (r.Code.Text ?? "").Trim() != r.L.Code);
    /// <summary>أول خانة رقم مكتوب فيها حروف (كانت بتتحسب صفر من غير ما حد ياخد باله).</summary>
    public string BadNumber { get { foreach (var r in _rows.Where(r => r.L.Code != "")) foreach (var (n, t) in new[] { ("الكراتين", r.Boxes), ("الأمتار", r.Qty), ("السعر", r.Price), ("الخصم", r.Disc) }) if ((t.Text ?? "").Trim() is var x && x != "" && (!x.Any(char.IsDigit) || x.Any(char.IsLetter))) return $"الصنف {r.L.Code}: {n} مكتوب «{x}» مش رقم"; return ""; } }
}

/// <summary>هيكل نافذة المستند: عنوان + أزرار + بيانات + أصناف + ملخص على الجنب.</summary>
public abstract class SaleWin : Window
{
    public bool Saved { get; protected set; } protected readonly TextBlock Err = Ui.Text("", 13.5, "#B91C1C", true); protected readonly WrapPanel Btns = new() { HorizontalAlignment = HorizontalAlignment.Left }; protected readonly StackPanel Main = new() { Spacing = 11 }, Side = new() { Spacing = 11, Width = 300, Margin = new Thickness(14, 0, 0, 0) }; public SaleGrid Grid_ = null!; readonly Dictionary<string, TextBlock> _sum = new(); protected readonly MainWindow? Host;
    protected SaleWin(MainWindow? host) { Host = host; }
    protected void Build(string title, string badge, (string K, string Label, bool Big)[] sum, Control? card, string note)
    {
        Title = title; Width = 1380; Height = 840; FlowDirection = FlowDirection.RightToLeft; Background = Ui.C("#F1F5F9"); FontFamily = new FontFamily("Cairo, Segoe UI, Tahoma"); WindowStartupLocation = WindowStartupLocation.CenterOwner; var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") }; var tt = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { Ui.Text(title, 20, bold: true), new Border { Background = Ui.C("#E2E8F0"), CornerRadius = new CornerRadius(11), Padding = new Thickness(12, 4), VerticalAlignment = VerticalAlignment.Center, Child = Ui.Text(badge, 12.5, "#334155", true) } } }; head.Children.Add(tt); Avalonia.Controls.Grid.SetColumn(Btns, 1); head.Children.Add(Btns);
        var box = new StackPanel { Spacing = 7, Children = { Ui.Text("الملخص", 15, bold: true) } }; foreach (var (k, l, big) in sum) { var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") }; g.Children.Add(Ui.Text(l, big ? 14 : 13, big ? "#0F172A" : "#475569", big)); var v = Ui.Text("0.00", big ? 18 : 13.5, big ? "#2B6CFF" : "#0F172A", true); Avalonia.Controls.Grid.SetColumn(v, 1); g.Children.Add(v); _sum[k] = v; box.Children.Add(g); } Side.Children.Insert(0, Card(box)); if (card != null) Side.Children.Add(Card(card)); if (note != "") Side.Children.Add(Ui.Hint(note));
        Main.Children.Add(Card(Grid_)); Main.Children.Add(Err); var b = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") }; b.Children.Add(Main); Avalonia.Controls.Grid.SetColumn(Side, 1); b.Children.Add(Side); b.Margin = new Thickness(20, 0, 20, 20); b.MinWidth = 900; head.Margin = new Thickness(20, 16, 20, 12); b.RowDefinitions = new RowDefinitions("Auto,Auto"); head.RowDefinitions = new RowDefinitions("Auto,Auto");
        // العنوان والأزرار ثابتين فوق (مش جوه السكرول)، والشاشة الضيقة: الملخص بينزل تحت الأصناف بدل ما يتقص هو وزرار الاعتماد
        var sv = new ScrollViewer { Content = b, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, AllowAutoHide = false }; DockPanel.SetDock(head, Dock.Top); Content = new Panel { Children = { new DockPanel { Children = { head, sv } }, Ui.Watermark(420) } };
        void Lay(double w) { b.Width = Math.Max(900, w - 40 - 22); bool nar = w < 1180; Avalonia.Controls.Grid.SetColumn(Side, nar ? 0 : 1); Avalonia.Controls.Grid.SetRow(Side, nar ? 1 : 0); Side.Width = nar ? double.NaN : 300; Side.Margin = nar ? new Thickness(0, 11, 0, 0) : new Thickness(14, 0, 0, 0); Avalonia.Controls.Grid.SetColumn(Btns, w < 1000 ? 0 : 1); Avalonia.Controls.Grid.SetRow(Btns, w < 1000 ? 1 : 0); } Lay(Width); SizeChanged += (_, e) => { Lay(e.NewSize.Width); Grid_.Room(e.NewSize.Height - 430); };
        // Esc أو ×: لو فيه شغل ماتحفظش يسأل الأول
        Opened += (_, _) => _start = Sig(); Closing += async (_, e) => { if (RO || Saved || _leave || Sig() == _start) return; e.Cancel = true; var q = new Form("فيه شغل لسه ماتحفظش", 460, "اقفل من غير حفظ", () => Task.CompletedTask, "ارجع للتصريح"); q.Body.Children.Add(Ui.Text("لو قفلت دلوقتي اللي كتبته هيضيع.", 14)); if (await q.Ask(this)) { _leave = true; Close(); } };
        Grid_.Changed = () => { Err.Text = ""; Recalc(); }; Grid_.Warn = m => Err.Text = m; KeyDown += (_, e) => { if (e.Key == Key.Escape && !e.Handled) Close(); else if (e.Key == Key.F2 && !e.Handled && Grid_.IsEnabled && !RO) { e.Handled = true; _ = Grid_.Find(""); } };
    }
    protected string _seen = ""; string _start = ""; bool _leave; protected virtual string Head() => ""; string Sig() => Head() + "|" + string.Join("|", Grid_.Lines().Select(l => $"{l.Code};{l.Boxes};{l.Qty};{l.Price};{l.Disc};{l.Tone}"));
    string _zero = ""; protected bool RO; protected static Border Card(Control c) => new() { Background = Brushes.White, BorderBrush = Ui.C("#E2E8F0"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(15), Child = c };
    protected void Sum(string k, string v) { if (_sum.TryGetValue(k, out var t)) t.Text = v; } protected abstract void Recalc();
    /// <summary>حفظ: الغلط بيظهر جوه النافذة والداتا ماتضيعش.</summary>
    protected bool Try(Action f) { Err.Text = ""; try { if (Grid_.Pending) throw new FinError("فيه كود صنف مكتوب ولسه متأكدش — دوس Enter عليه أو امسحه."); if (Grid_.BadNumber is var bn && bn != "") throw new FinError(bn); string z = string.Join("، ", Grid_.Lines().Where(l => l.Qty > 0 && l.Price == 0).Select(l => l.Code)); if (z != "" && _zero != z) { _zero = z; throw new FinError($"⚠ أصناف سعرها صفر: {z}\nلو ده مقصود (عينة مثلاً) دوس الحفظ تاني."); } f(); return true; } catch (FinError e) { Err.Text = e.Message; } catch (Exception e) { Err.Text = "حصل خطأ ومفيش حاجة اتحفظت: " + e.Message; } return false; }
    protected sealed class Cust
    {
        public readonly Dictionary<string, long> Ids = new(); public readonly Ui.Combo Box; public Cust(bool export, long cur) { foreach (var c in Sa.Customers(export, "", true)) Put(c); if (cur != 0 && !Ids.ContainsValue(cur)) Put(Sa.Customer(cur)); Box = new Ui.Combo(() => Ids.Keys, Ids.FirstOrDefault(x => x.Value == cur).Key ?? "", "اكتب اسم العميل أو الوكيل للبحث…", "اختار العميل / الوكيل"); }
        public void Put(Row c) { string l = Sa.CLabel(c); if (Ids.ContainsKey(l)) l += $"  [{(c.S("tax_id") != "" ? c.S("tax_id") : "#" + c.L("id"))}]"; Ids[l] = c.L("id"); } public long Id => Ids.GetValueOrDefault(Box.Value);
    }
}

/// <summary>تصريح البيع (آجل / نقدي / تصدير) — إنشاء وتعديل ومعاينة.</summary>
public sealed class PermitForm : SaleWin
{
    readonly string _ch; long _id; readonly bool _ex; double _rate = 1; readonly Cust _c; readonly Fields _f = new(3); readonly TextBlock _nm = Ui.Text("اختار العميل", 14.5, bold: true), _info = Ui.Text("", 13, "#475569"), _warn = Ui.Text("", 12.5, "#B91C1C", true), _rt = Ui.Hint(""); double _bal, _lim, _tot; public SaleGrid G => Grid_; public string Message = ""; public string Error => Err.Text ?? "";
    public PermitForm(string channel = "local", long id = 0, bool readOnly = false, MainWindow? host = null) : base(host)
    {
        _seen = Fin.Seen("permits", id); _ch = channel; _ex = channel == "export"; _id = id; Row? p = null; List<Row> L = new(); if (id != 0) (p, L) = Sa.Permit(id); string st = p?.S("status") ?? Sa.PDraft; RO = readOnly || st is not (Sa.PDraft or Sa.PRej) || !Session.Has(channel switch { "cash" => "cash_sales", "export" => "export_sales", _ => "permits" }, "permits"); double vat = _ex ? 0 : double.TryParse(Fin.Setting("vat_rate", "14"), NumberStyles.Float, CultureInfo.InvariantCulture, out var vv) && vv != 0 ? vv : 14;
        _c = new Cust(_ex, p?.L("customer_id") ?? 0); var cr = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 }; _c.Box.Width = 420; cr.Children.Add(_c.Box); if (!_ex && !RO && Session.Has("customers") && host != null) cr.Children.Add(Ui.Btn("+ عميل", "", async () => { long n = await host.CustForm(0, this); if (n != 0) { var c = Sa.Customer(n); _c.Put(c); _c.Box.SetItems(() => _c.Ids.Keys); _c.Box.Value = _c.Ids.First(x => x.Value == n).Key; } }));
        _f.Add("c", "العميل / الوكيل *", cr, () => _c.Box.Value, true); var d = _f.Date("d", "التاريخ", p?.Dt("date")); _f.Select("pay", "الدفع", _ex ? new[] { "تحويل بنكي", "مقدم", "آجل" } : channel == "cash" ? new[] { "نقدي" } : new[] { "آجل", "نقدي" }, p?.S("payment")); if (channel != "local") _f.Select("type", _ex ? "نوع التصريح" : "نوع البيع", _ex ? Sa.ExportTypes : Sa.SaleTypes, p?.S("sale_type")); _f.Text("notes", "ملاحظات", p?.S("notes") ?? "", "مكان التسليم، رقم التليفون…"); if (Fin.CfDefs("permit").Count > 0) _f.AddCustom("permit", Sa.Extra(p?.S("extra") ?? "")); _f.IsEnabled = !RO;
        if (p != null && st == Sa.PRej && p.S("reject_reason") != "") Main.Children.Add(new Border { Background = Ui.C("#FEF3C7"), CornerRadius = new CornerRadius(9), Padding = new Thickness(13, 9), Child = Ui.Text($"⚠ التصريح مرفوض من الحسابات ({p.S("approved_by")}): {p.S("reject_reason")} — عدّله وابعته للاعتماد تاني.", 13, "#92400E", true) }); Main.Children.Add(Card(_f)); Grid_ = new SaleGrid(this, _ex, false, vat, RO);
        var sum = new List<(string, string, bool)> { ("bx", "إجمالي الكراتين", false), ("mt", "إجمالي الأمتار م2", false), ("sub", "الإجمالي قبل الخصم", false), ("disc", "الخصم", false), ("net", "قبل الضريبة", false), ("vat", $"الضريبة {vat:0.##}%", false), ("tot", "الإجمالي", true) }; if (_ex) { sum.Add(("rate", "سعر الصرف", false)); sum.Add(("egp", "المعادل بالجنيه", false)); }
        string kind = _ex ? "تصريح تصدير" : channel == "cash" ? "تصريح مبيعات نقدي" : "تصريح بيع"; Build(p == null ? kind + " جديد" : $"{kind} {p.S("number")}", p == null ? "مسودة" : $"{p.S("number")}  ·  {st}", sum.ToArray(), new StackPanel { Spacing = 5, Children = { _nm, _info, _warn, _rt } }, _ex ? "الشحنة معفاة من ضريبة القيمة المضافة. الدورة: التصدير يعمل التصريح ويعتمده ← مخزن التصدير يعمل إذن CPS ← مكتب الأمن." : channel == "cash" ? "الدورة: التصريح النقدي بيتعتمد فوري ← المخزن يصرف ← مكتب الأمن ← المراجعة ← الفاتورة" : "الدورة: المبيعات تعمل التصريح ← الحسابات تعتمد ← المخزن يصرف ← بوابة الأمن ← المراجعة ← الفاتورة");
        if (id != 0 && host != null) Btns.Children.Add(Ui.Btn("🖨 طباعة التصريح", "", () => host.OpenDoc(SalesPrint.Permit(id)))); if (!RO) { Btns.Children.Add(Ui.Btn("حفظ كمسودة", "", () => Save(false))); Btns.Children.Add(Ui.Btn(_ex ? "✓ حفظ واعتماد تصريح التصدير" : channel == "cash" ? "✓ اعتماد فوري (جاهز للصرف بالمخزن)" : "حفظ وإرسال للاعتماد", "primary", () => Save(true))); } else Btns.Children.Add(Ui.Btn("إغلاق", "", Close));
        if (_ex) { if (p != null) { _rate = p.D("rate"); _rt.Text = "السعر المحفوظ مع التصريح"; } else { void R() { var m = Sa.Rate(d.Val()); _rate = m.Rate; _rt.Text = m.Ok ? $"سعر شهر {Sa.MonthLabel(m.Month)}" : $"⚠ لسه متسجلش سعر لشهر {Sa.MonthLabel(m.Month)} — ده آخر سعر متسجل؛ المسؤول يسجّل سعر الشهر من «سعر صرف العملة»"; Recalc(); } d.SelectedDateChanged += (_, _) => R(); R(); } }
        _c.Box.Changed += Who; if (channel == "local") ((ComboBox)_f.Ctl["pay"]).SelectionChanged += (_, _) => Credit(); Grid_.Set(L); Who();
    }
    void Who() { long i = _c.Id; if (i != 0) Err.Text = ""; if (i == 0) { _nm.Text = "اختار العميل"; _info.Text = ""; _lim = 0; } else { var c = Sa.Customer(i); _nm.Text = c.S("name"); if (_ex) _info.Text = $"{c.S("country")} · {c.S("address")}\nكود الوكيل: #{c.S("code")}"; else { (_bal, _lim) = Fin.CustomerBalance(i); _info.Text = $"{string.Join(" · ", new[] { c.S("city"), c.S("tax_id") }.Where(x => x != ""))}\nالرصيد الحالي: {Ui.Money(_bal)} ج.م\nحد الائتمان: {(_lim != 0 ? Ui.Money(_lim) + " ج.م" : "مفيش حد")}"; } } Credit(); }
    void Credit() => _warn.Text = !_ex && _lim != 0 && _f.S("pay") == "آجل" && !RO && _bal + _tot > _lim ? $"⚠ بعد التصريح ده الرصيد ({_bal + _tot:N0}) هيعدّي حد الائتمان ({_lim:N0})" : "";
    protected override void Recalc() { var (t, bx, mt) = Sa.Totals(Grid_.Lines()); string cur = _ex ? " $" : " ج.م"; _tot = t.Total; Sum("bx", Ui.Qty(bx)); Sum("mt", Fin.M(mt)); Sum("sub", Fin.M(t.Subtotal)); Sum("disc", Fin.M(t.Discount)); Sum("net", Fin.M(t.Net)); Sum("vat", Fin.M(t.Vat)); Sum("tot", Fin.M(t.Total) + cur); Sum("rate", $"{Fin.M(_rate)} ج.م / $"); Sum("egp", Fin.M(Fin.R2(t.Total * _rate)) + " ج.م"); Credit(); }
    protected override string Head() => $"{_c.Box.Value};{_f.S("notes")};{_f.S("pay")};{_f.D("d")}";
    public void Save(bool submit) => Try(() =>
    {
        bool now = submit && _ch != "local"; var r = Sa.SavePermit(_id, _f.D("d"), _c.Id, _f.S("pay"), _ch == "local" ? "بيع عادي" : _f.S("type"), _f.S("notes"), _ch, _rate, Grid_.Lines(), submit && !now, Session.Name, Fin.CfDefs("permit").Count > 0 ? _f.Custom() : null, _seen); _id = r.Id; if (now) Sa.Instant(new[] { r.Id }, Session.Name);
        Message = $"اتحفظ التصريح {r.Number}" + (now ? " واتعتمد — جاهز للصرف في المخزن." : submit ? " واتبعت للحسابات للاعتماد." : " كمسودة."); Saved = true; Close();
    });
    public void PickCustomer(string name) => _c.Box.Value = _c.Ids.Keys.First(k => k.Contains(name));
}

/// <summary>فاتورة مبيعات — من غير دورة مستندية، أو تعديل مسودة راجعة من المراجعة.</summary>
public sealed class InvoiceForm : SaleWin
{
    long _id; readonly Cust _c; readonly Fields _f = new(3); readonly TextBlock _nm = Ui.Text("اختار العميل", 14.5, bold: true), _info = Ui.Text("", 13, "#475569"), _warn = Ui.Text("", 12.5, "#B91C1C", true), _gs = Ui.Text("", 12.5, "#92400E", true); double _bal, _lim, _tot; readonly long? _wh; readonly Dictionary<string, long> _whs; public SaleGrid G => Grid_; public string Message = ""; public string Error => Err.Text ?? ""; readonly bool _ret;
    public InvoiceForm(long id = 0, bool readOnly = false, MainWindow? host = null) : base(host)
    {
        _seen = Fin.Seen("invoices", id); _id = id; Row? v = null; List<Row> L = new(); if (id != 0) (v, L) = Sa.Invoice(id); string st = v?.S("status") ?? "مسودة"; _ret = v?.S("kind") == "return"; bool ex = v?.S("currency") == "USD"; RO = readOnly || st != "مسودة" || _ret || !Session.Has("inv_edit", "permits", "cash_sales", "invoice_issue", "export_sales"); double vat = ex ? 0 : double.TryParse(Fin.Setting("vat_rate", "14"), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && x != 0 ? x : 14; string cur = ex ? " $" : " ج.م"; Cur = cur;
        _c = new Cust(ex, v?.L("customer_id") ?? 0); var cr = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 }; _c.Box.Width = 420; cr.Children.Add(_c.Box); if (!RO && !ex && Session.Has("customers") && host != null) cr.Children.Add(Ui.Btn("+ عميل", "", async () => { long n = await host.CustForm(0, this); if (n != 0) { _c.Put(Sa.Customer(n)); _c.Box.SetItems(() => _c.Ids.Keys); _c.Box.Value = _c.Ids.First(k => k.Value == n).Key; } }));
        _wh = v?["warehouse_id"] as long?; using (var s = new Fin.Sess()) _whs = s.All("SELECT name,id FROM warehouses WHERE active=1 ORDER BY id", r => (r.Str(0), r.Lng(1))).GroupBy(z => z.Item1).ToDictionary(g => g.Key, g => g.First().Item2);
        _f.Add("c", "العميل *", cr, () => _c.Box.Value, true); _f.Date("d", "تاريخ الفاتورة", v?.Dt("date")); _f.Select("pay", "طريقة الدفع", new[] { "آجل", "نقدي" }, v?.S("payment")); if (_whs.Count > 1) _f.Select("wh", "المخزن", _whs.Keys, _whs.FirstOrDefault(z => z.Value == _wh).Key ?? _whs.Keys.FirstOrDefault()); _f.Text("notes", "ملاحظات على الفاتورة", v?.S("notes") ?? "", "مثال: التسليم في موقع العميل…"); _f.IsEnabled = !RO; Main.Children.Add(Card(_f)); bool lk = v?["delivery_id"] != null; if (lk && !RO) { var dl = Sa.Delivery(v!.L("delivery_id")).Lines; foreach (var z in dl.Where(z => L.Count(q => q.S("code") == z.S("code")) < dl.Count(q => q.S("code") == z.S("code")))) { z["boxes"] = 0.0; z["qty"] = 0.0; L.Add(z); } foreach (var q in L) if (dl.FirstOrDefault(z => z.S("code") == q.S("code")) is { } z) q["mpb"] = z.D("mpb"); _q0 = Qs_(L.Select(q => (q.S("code"), q.D("boxes")))); } Grid_ = new SaleGrid(this, ex, true, vat, RO, lk);
        string eta = v?.S("eta") ?? ""; Build(v == null ? "فاتورة مبيعات جديدة" : $"{(_ret ? "مرتجع" : ex ? "فاتورة تصدير" : "فاتورة مبيعات")} {v.S("number")}", v == null ? "مسودة" : $"{v.S("number")}  ·  {st}{(eta != "" ? "  ·  " + eta : "")}", new[] { ("sub", "الإجمالي قبل الخصم", false), ("disc", "الخصم", false), ("net", "الصافي", false), ("vat", $"ضريبة القيمة المضافة {vat:0.##}%", false), ("tot", "الإجمالي المستحق", true) }, new StackPanel { Spacing = 5, Children = { _nm, _info, _warn, _gs } }, v == null ? "الفاتورة دي من غير دورة مستندية: لما تعتمدها نهائي بتخصم من المخزن على طول." : v["delivery_id"] != null ? "الفاتورة دي تبع إذن تسليم: بتبقى نهائية بعد المراجعة، ومخزونها اتخصم وقت الصرف." : "");
        if (id != 0 && host != null) { Btns.Children.Add(Ui.Btn("🖨 طباعة", "", () => host.OpenDoc(SalesPrint.Invoice(id)))); if (st != "ملغاة" && eta is "" or "Invalid" or "Rejected" or "Error" && Session.Has("inv_edit")) Btns.Children.Add(Ui.Btn("تعديل GS1", "", async () => { if (await host.Gs1Form(L.Select(l => (l.L("id"), l.S("code"), l.S("description"), l.S("gs1"))).ToList(), m => Sa.SetInvoiceGs1(id, m, Session.Name), this)) { Saved = true; Close(); } })); }
        if (!RO) { Btns.Children.Add(Ui.Btn(lk ? "💾 حفظ التعديل" : "حفظ كمسودة", lk ? "primary" : "", () => _ = SaveAsk())); if (v?["delivery_id"] == null) Btns.Children.Add(Ui.Btn("✓ اعتماد نهائي", "primary", async () => { if (await Ask2("تعتمد الفاتورة نهائي؟ بتخصم من المخزن ومش هتقدر تعدّلها بعد كده.")) Save("نهائية"); })); } else Btns.Children.Add(Ui.Btn("إغلاق", "", Close));
        _c.Box.Changed += Who; ((ComboBox)_f.Ctl["pay"]).SelectionChanged += (_, _) => Credit(); Grid_.Set(L); Who();
    }
    readonly string Cur = " ج.م";
    async Task<bool> Ask2(string m) { var f = new Form("تأكيد", 460, "نعم", () => Task.CompletedTask); f.Body.Children.Add(Ui.Text(m, 14)); return await f.Ask(this); }
    void Who() { long i = _c.Id; if (i == 0) { _nm.Text = "اختار العميل"; _info.Text = ""; _lim = 0; } else { var c = Sa.Customer(i); _nm.Text = c.S("name"); (_bal, _lim) = Fin.CustomerBalance(i); _info.Text = string.Join(" · ", new[] { c.S("since") != "" ? $"عميل منذ {c.S("since")}" : "", c.S("tax_id") }.Where(x => x != "")) + $"\nالرصيد الحالي: {Ui.Money(_bal)}{Cur}\nحد الائتمان: {(_lim != 0 ? Ui.Money(_lim) + " ج.م" : "مفيش حد")}"; } Credit(); }
    void Credit() => _warn.Text = _lim != 0 && !RO && _f.S("pay") == "آجل" && _bal + _tot > _lim ? $"⚠ بعد الفاتورة دي الرصيد ({_bal + _tot:N0}) هيعدّي حد الائتمان" : "";
    protected override void Recalc() { var l = Grid_.Lines(); var (t, _, _) = Sa.Totals(l); _tot = t.Total; Sum("sub", Fin.M(t.Subtotal)); Sum("disc", Fin.M(t.Discount)); Sum("net", Fin.M(t.Net)); Sum("vat", Fin.M(t.Vat)); Sum("tot", Fin.M(t.Total) + Cur); var no = l.Where(x => x.Gs1 == "").Select(x => x.Code).ToList(); _gs.Text = no.Count > 0 ? "⚠ أصناف من غير كود GS1: " + string.Join("، ", no.Take(6)) + "\nتقدر تحفظ الفاتورة عادي، والكود يتكمّل قبل الإرسال للضرائب." : ""; Credit(); }
    protected override string Head() => $"{_c.Box.Value};{_f.S("notes")};{_f.S("pay")};{_f.D("d")}";
    string _q0 = "", _why = ""; static string Qs_(IEnumerable<(string C, double B)> l) => string.Join("|", l.Where(x => x.B >= .001).OrderBy(x => x.C).ThenBy(x => x.B).Select(x => $"{x.C}:{x.B:0.###}"));
    /// <summary>فاتورة تبع إذن والكمية اتغيّرت: السبب إجباري قبل الحفظ.</summary>
    async Task SaveAsk()
    {
        if (_q0 != "" && Qs_(Grid_.Lines().Select(l => (l.Code, l.Boxes))) != _q0)
        { var f = new Fields(1); f.Text("why", "السبب *", "", "مثال: اتحمّل 4 بس", wide: true); var w = new Form("الكمية اتغيّرت", 520, "حفظ وإبلاغ المخزن والمراجع والمدير", () => { _why = f.S("why"); return _why == "" ? throw new FinError("اكتب السبب") : Task.CompletedTask; }, "رجوع"); w.Body.Children.Add(Ui.Text("الفاتورة هتتعدّل دلوقتي، ومش هتبقى نهائية غير لما المراجع والمدير يوافقوا.", 13.5)); w.Body.Children.Add(f); if (!await w.Ask(this)) return; }
        Save("مسودة"); Host?.Bell();
    }
    public void Save(string status) => Try(() => { var r = Sa.SaveInvoice(_id, _f.D("d"), _c.Id, _whs.Count > 1 ? _whs[_f.S("wh")] : _wh ?? (_whs.Count > 0 ? _whs.Values.First() : null), _f.S("pay"), _f.S("notes"), status, Grid_.Lines(), Session.Name, _why, _seen); _id = r.Id; Message = $"اتحفظت الفاتورة {r.Number} ({r.Status})"; Saved = true; Close(); });
    public void PickCustomer(string name) => _c.Box.Value = _c.Ids.Keys.First(k => k.Contains(name));
}
