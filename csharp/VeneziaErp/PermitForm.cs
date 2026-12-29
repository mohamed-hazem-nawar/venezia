using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using VeneziaErp.Logic;

namespace VeneziaErp;

/// <summary>
/// فورمة إنشاء تصريح مبيعات — نقل PermitEditor من البايثون:
/// بحث F2 بـ ItemPicker (checkboxes تعلّم كذا صنف)، scan بالباركود + Enter، اختيار عميل بالبحث،
/// وإعادة حساب حيّة بالمنطق المتحقّق Cycle.BuildPermit، وحفظ بـ Db.SavePermit.
/// </summary>
public class PermitForm : Window
{
    static IBrush B(string key) => (Application.Current!.FindResource(key) as IBrush)!;

    readonly string _channel;
    readonly bool _export;
    readonly ComboBox _customer = new();
    readonly ComboBox _payment = new();
    readonly TextBox _date = new();
    readonly TextBox _notes = new();
    readonly TextBox _scan = new();
    readonly StackPanel _linesPanel = new() { Spacing = 0 };
    readonly List<Row> _rows = new();
    List<(long Id, string Name)> _customers = new();

    readonly TextBlock _tBoxes = new(), _tMeters = new(), _tSub = new(), _tDisc = new(), _tVat = new(), _tTotal = new();
    readonly TextBlock _msg = new() { FontSize = 13, Margin = new Thickness(0, 6, 0, 0) };
    readonly TextBlock _itemsTitle = new() { FontWeight = FontWeight.Bold, Foreground = B("InkBrush"), Margin = new Thickness(0, 0, 0, 6) };

    sealed class Row
    {
        public TextBox Code = new(), Boxes = new(), Price = new(), Disc = new(), Tone = new();
        public TextBlock Name = new(), Size = new(), Sort = new(), Qty = new(), Net = new(), Vat = new(), Total = new();
        public Data.Db.ItemInfo? Item;
        public bool Busy;
    }

    public PermitForm(string channel = "local")
    {
        _channel = channel; _export = channel == "export";
        Title = _export ? "تصريح تصدير جديد" : "تصريح مبيعات جديد";
        Width = 1240; Height = 860;
        FlowDirection = FlowDirection.RightToLeft;
        Background = B("BgBrush");

        try { _customers = Data.Db.CustomerList(); } catch { _customers = new(); }

        Content = BuildBody();
        AddRow(); AddRow(); AddRow();
        Recompute();

        KeyDown += (_, e) => { if (e.Key == Key.F2) _ = F2(); };
    }

    Control BuildBody()
    {
        var dock = new DockPanel { LastChildFill = true, Margin = new Thickness(22) };

        // العنوان (فوق، ثابت)
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) };
        head.Children.Add(Logo());
        head.Children.Add(new TextBlock { Text = Title, FontSize = 22, FontWeight = FontWeight.Bold, Foreground = B("InkBrush"), VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(head, Dock.Top); dock.Children.Add(head);

        // بيانات التصريح (فوق، ثابت)
        var hdrCard = Card(HeaderGrid()); hdrCard.Margin = new Thickness(0, 0, 0, 14);
        DockPanel.SetDock(hdrCard, Dock.Top); dock.Children.Add(hdrCard);

        // الإجماليات + الرسالة (تحت، ثابتين)
        _msg.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(_msg, Dock.Bottom); dock.Children.Add(_msg);
        var footCard = Card(Footer()); footCard.Margin = new Thickness(0, 14, 0, 0);
        DockPanel.SetDock(footCard, Dock.Bottom); dock.Children.Add(footCard);

        // الأصناف (بتملأ باقي المساحة + scroll داخلي للأصناف الكتير)
        var linesDock = new DockPanel { LastChildFill = true };
        _itemsTitle.Text = "الأصناف  (0 صنف)";
        DockPanel.SetDock(_itemsTitle, Dock.Top); linesDock.Children.Add(_itemsTitle);
        var scanBar = ScanBar(); DockPanel.SetDock(scanBar, Dock.Top); linesDock.Children.Add(scanBar);
        var linesHdr = LinesHeader(); DockPanel.SetDock(linesHdr, Dock.Top); linesDock.Children.Add(linesHdr);
        linesDock.Children.Add(new ScrollViewer { Content = _linesPanel, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });
        dock.Children.Add(Card(linesDock));

        return dock;
    }

    Control ScanBar()
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(0, 0, 0, 8) };
        _scan.Watermark = "اكتب كود الصنف أو امسح الباركود… (F2 للبحث)";
        _scan.KeyDown += (_, e) => { if (e.Key == Key.Enter) _ = ScanAdd(); };
        Grid.SetColumn(_scan, 0); g.Children.Add(_scan);

        var find = new Button { Content = "🔍 بحث عن صنف (F2)", Margin = new Thickness(8, 0, 0, 0) }; Style(find, true);
        find.Click += (_, _) => _ = FindItem("");
        Grid.SetColumn(find, 1); g.Children.Add(find);

        var add = new Button { Content = "＋ سطر", Margin = new Thickness(8, 0, 0, 0) }; Style(add, false);
        add.Click += (_, _) => { AddRow(); Recompute(); };
        Grid.SetColumn(add, 2); g.Children.Add(add);
        return g;
    }

    Control Logo()
    {
        var canvas = new Canvas { Width = 40, Height = 40 };
        canvas.Children.Add(new Polygon
        {
            Points = new Points { new(20, 3), new(35, 12), new(35, 29), new(20, 38), new(5, 29), new(5, 12) },
            Stroke = B("BlueBrush"), StrokeThickness = 3, Fill = Brushes.Transparent
        });
        canvas.Children.Add(new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M14,15 L20,27 L26,15"), Stroke = B("InkBrush"), StrokeThickness = 3 });
        return new Viewbox { Width = 40, Height = 40, Child = canvas };
    }

    Border Card(Control inner) => new()
    {
        Background = B("CardBrush"), CornerRadius = new CornerRadius(14), Padding = new Thickness(18),
        BorderBrush = B("LineBrush"), BorderThickness = new Thickness(1), Child = inner
    };

    Control HeaderGrid()
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,24,Auto,*"), RowDefinitions = new RowDefinitions("Auto,12,Auto") };

        _date.Text = DateTime.Today.ToString("yyyy-MM-dd");
        foreach (var (_, name) in _customers) _customer.Items.Add(name);
        if (_customer.Items.Count > 0) _customer.SelectedIndex = 0;
        _payment.Items.Add("آجل"); _payment.Items.Add("نقدي"); _payment.SelectedIndex = 0;
        _notes.Watermark = "ملاحظات…";

        // العميل + زرار اختيار بالبحث (🔍 F2)
        var custRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        _customer.MinWidth = 240; Grid.SetColumn(_customer, 0); custRow.Children.Add(_customer);
        var pick = new Button { Content = "🔍 اختيار (F2)", Margin = new Thickness(8, 0, 0, 0) }; Style(pick, false);
        pick.Click += (_, _) => ChooseCustomer();
        Grid.SetColumn(pick, 1); custRow.Children.Add(pick);

        void Put(string label, Control field, int row, int col)
        {
            var lbl = new TextBlock { Text = label, FontWeight = FontWeight.SemiBold, Foreground = B("MutedBrush"), Margin = new Thickness(0, 0, 0, 4) };
            var sp = new StackPanel(); sp.Children.Add(lbl); sp.Children.Add(field);
            Grid.SetRow(sp, row); Grid.SetColumn(sp, col); g.Children.Add(sp);
        }
        Put("العميل", custRow, 0, 0); Grid.SetColumnSpan((custRow.Parent as Control)!, 2);
        Put("طريقة الدفع", _payment, 0, 3);
        Put("التاريخ", _date, 2, 0);
        Put("ملاحظات", _notes, 2, 3);
        return g;
    }

    Control LinesHeader()
    {
        var g = GridCols();
        string[] heads = { "كود الصنف", "الصنف", "المقاس", "الفرز", "الكراتين", "متر²", "سعر المتر", "خصم %", "الصافي", "الضريبة", "الإجمالي" };
        for (int i = 0; i < heads.Length; i++)
        {
            var t = new TextBlock { Text = heads[i], FontWeight = FontWeight.Bold, Foreground = B("InkBrush"), Margin = new Thickness(6, 8, 6, 8) };
            Grid.SetColumn(t, i); g.Children.Add(t);
        }
        return new Border { Background = B("SoftBrush"), CornerRadius = new CornerRadius(8, 8, 0, 0), Child = g };
    }

    static Grid GridCols() => new() { ColumnDefinitions = new ColumnDefinitions("120,*,90,70,80,80,90,65,100,90,110") };

    Row AddRow(bool focus = false)
    {
        var r = new Row();
        var g = GridCols(); g.Margin = new Thickness(0, 2, 0, 2);
        void Cell(Control c, int col) { Grid.SetColumn(c, col); g.Children.Add(c); }
        r.Code.Watermark = "الكود";
        r.Boxes.Watermark = "0"; r.Price.Watermark = "تلقائي"; r.Disc.Watermark = "0";
        foreach (var tb in new[] { r.Name, r.Size, r.Sort, r.Qty, r.Net, r.Vat, r.Total })
        { tb.VerticalAlignment = VerticalAlignment.Center; tb.Margin = new Thickness(6, 0, 6, 0); tb.Foreground = B("InkBrush"); tb.TextTrimming = TextTrimming.CharacterEllipsis; }
        r.Name.Foreground = B("MutedBrush"); r.Total.FontWeight = FontWeight.SemiBold;

        Cell(r.Code, 0); Cell(r.Name, 1); Cell(r.Size, 2); Cell(r.Sort, 3); Cell(r.Boxes, 4); Cell(r.Qty, 5);
        Cell(r.Price, 6); Cell(r.Disc, 7); Cell(r.Net, 8); Cell(r.Vat, 9); Cell(r.Total, 10);

        // تعديل الكود → حلّ الصنف (أو افتح البحث لو مش موجود) — زي changed()
        r.Code.LostFocus += (_, _) => { if (!r.Busy) _ = ResolveCode(r); };
        r.Code.KeyDown += (_, e) => { if (e.Key == Key.Enter && !r.Busy) _ = ResolveCode(r); };
        foreach (var tb in new[] { r.Boxes, r.Price, r.Disc }) { tb.LostFocus += (_, _) => Recompute(); tb.KeyUp += (_, _) => Recompute(); }

        _rows.Add(r);
        _linesPanel.Children.Add(new Border { Child = g, BorderBrush = B("LineBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 2, 0, 2) });
        if (focus) r.Code.Focus();
        return r;
    }

    // ---------------------------------------------------------- بحث واختيار (F2 / scan / كود)
    async System.Threading.Tasks.Task F2()
    {
        // لو التركيز على العميل → اختيار عميل، غير كده → بحث صنف (زي f2 في البايثون)
        if (_customer.IsFocused) ChooseCustomer();
        else await FindItem("");
    }

    async System.Threading.Tasks.Task FindItem(string text)
    {
        var picker = new ItemPicker(_export, text);
        await picker.ShowDialog(this);
        foreach (var id in picker.PickedIds)
        {
            var row = _rows.FirstOrDefault(x => string.IsNullOrWhiteSpace(x.Code.Text)) ?? AddRow();
            FillItem(row, id);
        }
        Recompute();
    }

    async System.Threading.Tasks.Task ScanAdd()
    {
        string text = (_scan.Text ?? "").Trim();
        if (text.Length == 0) return;
        Data.Db.ItemInfo? found = null; try { found = Data.Db.ItemByCodeOrGs1(text); } catch { }
        var row = _rows.FirstOrDefault(x => string.IsNullOrWhiteSpace(x.Code.Text)) ?? AddRow();
        if (found != null) FillItem(row, found.Id);
        else { var picker = new ItemPicker(_export, text); await picker.ShowDialog(this); if (picker.PickedIds.Count > 0) FillItem(row, picker.PickedIds[0]); }
        _scan.Text = ""; _scan.Focus(); Recompute();
    }

    async System.Threading.Tasks.Task ResolveCode(Row r)
    {
        string code = (r.Code.Text ?? "").Trim();
        if (code.Length == 0) { r.Item = null; Recompute(); return; }
        Data.Db.ItemInfo? found = null; try { found = Data.Db.ItemByCode(code); } catch { }
        if (found != null) FillItem(r, found.Id);
        else { var picker = new ItemPicker(_export, code); await picker.ShowDialog(this); if (picker.PickedIds.Count > 0) FillItem(r, picker.PickedIds[0]); else r.Code.Text = ""; }
        Recompute();
    }

    void FillItem(Row r, long itemId)
    {
        Data.Db.ItemInfo? it = null;
        try { it = Data.Db.AllItems().FirstOrDefault(x => x.Id == itemId); } catch { }
        if (it == null) return;
        if (_export && Services.CanonSorting(it.Sorting) is not ("أول" or "ثاني"))
        { _msg.Foreground = Brushes.Crimson; _msg.Text = $"الصنف {it.Code} فرزه «{it.Sorting}» — التصدير أول وثاني بس."; return; }
        r.Busy = true;
        r.Item = it;
        r.Code.Text = it.Code; r.Name.Text = it.Name; r.Size.Text = it.Size; r.Sort.Text = it.Sorting;
        r.Price.Text = it.Price > 0 ? it.Price.ToString("0.##") : "";
        if (string.IsNullOrWhiteSpace(r.Boxes.Text)) r.Boxes.Text = "1";
        r.Busy = false;
        // لو ده آخر سطر → ضيف سطر فاضي جديد (زي البايثون)
        if (_rows.Count > 0 && _rows[^1] == r) AddRow();
    }

    void ChooseCustomer()
    {
        // اختيار عميل بالبحث — PickFromList في البايثون (المفتاح = الاسم)
        var items = _customers.Select(c => new[] { c.Name }).ToList();
        var picker = new ListPicker("اختار العميل / الوكيل", "ابحث باسم العميل / الوكيل…",
            new[] { new FilterTable.Col("الاسم", 420) }, items);
        picker.Picked += name => { int i = _customers.FindIndex(c => c.Name == name); if (i >= 0) _customer.SelectedIndex = i; };
        picker.ShowDialog(this);
    }

    static double? Num(string? s) => double.TryParse((s ?? "").Trim(), out var v) ? v : null;

    void Recompute()
    {
        if (_msg.Foreground == Brushes.Crimson && _msg.Text?.StartsWith("الصنف") == true) { } else _msg.Text = "";
        var inputs = new List<Cycle.PermitLineInput>();
        int filled = 0;
        foreach (var r in _rows)
        {
            string code = (r.Code.Text ?? "").Trim();
            if (code.Length == 0) { r.Name.Text = r.Size.Text = r.Sort.Text = r.Qty.Text = r.Net.Text = r.Vat.Text = r.Total.Text = ""; continue; }
            var info = r.Item ?? (Safe(() => Data.Db.ItemByCode(code)));
            if (r.Item == null && info != null) { r.Item = info; r.Name.Text = info.Name; r.Size.Text = info.Size; r.Sort.Text = info.Sorting; }
            if (info == null) r.Name.Text = "«كود غير موجود»";
            filled++;
            double mpb = info?.MetersPerBox ?? 0, boxes = Num(r.Boxes.Text) ?? 0;
            double qty = Cycle.M2(boxes, mpb);
            double price = Num(r.Price.Text) ?? (info?.Price ?? 0);
            double disc = Num(r.Disc.Text) ?? 0;
            var c = Services.CalcLine(qty, price, disc);
            r.Qty.Text = qty > 0 ? $"{qty:N2}" : ""; r.Net.Text = qty > 0 ? $"{c.Net:N2}" : "";
            r.Vat.Text = qty > 0 ? $"{c.Vat:N2}" : ""; r.Total.Text = qty > 0 ? $"{c.Total:N2}" : "";
            inputs.Add(new Cycle.PermitLineInput { Code = code, MPerBox = mpb, Boxes = boxes, UnitPrice = Num(r.Price.Text), DiscountPct = disc, ItemPrice = info?.Price ?? 0, ItemSorting = info?.Sorting ?? "" });
        }
        _itemsTitle.Text = $"الأصناف  ({filled} صنف)";
        try
        {
            if (inputs.Any(i => i.Boxes > 0))
            {
                var b = Cycle.BuildPermit(inputs, _channel);
                _tBoxes.Text = $"{b.Boxes:N2}"; _tMeters.Text = $"{b.Meters:N2}"; _tSub.Text = $"{b.Subtotal:N2}";
                _tDisc.Text = $"{b.Discount:N2}"; _tVat.Text = $"{b.Vat:N2}"; _tTotal.Text = $"{b.Total:N2}";
                return;
            }
        }
        catch (Cycle.CycleError e) { _msg.Foreground = Brushes.Crimson; _msg.Text = e.Message; }
        _tBoxes.Text = _tMeters.Text = _tSub.Text = _tDisc.Text = _tVat.Text = _tTotal.Text = "0.00";
    }

    static Data.Db.ItemInfo? Safe(Func<Data.Db.ItemInfo?> f) { try { return f(); } catch { return null; } }

    public void DemoFill()
    {
        if (_rows.Count >= 2)
        {
            _rows[0].Code.Text = "F6030011S"; _rows[0].Boxes.Text = "100";
            _rows[1].Code.Text = "F6565011S"; _rows[1].Boxes.Text = "50"; _rows[1].Disc.Text = "10";
        }
        Recompute();
    }

    /// <summary>ملء بعدد كبير من الأصناف (اختبار الاستيعاب) — بيدوّر على أصناف الدليل.</summary>
    public void DemoFillMany(int n)
    {
        string[] codes = { "F6030011S", "F6565011S", "F5050012S", "F6030012S" };
        for (int i = 0; i < n; i++)
        {
            var r = i < _rows.Count ? _rows[i] : AddRow();
            r.Code.Text = codes[i % codes.Length];
            r.Boxes.Text = (10 + i).ToString();
        }
        Recompute();
    }

    Control Footer()
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var totals = new StackPanel { Spacing = 6, MinWidth = 320 };
        void Line(string label, TextBlock val, bool strong = false)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var l = new TextBlock { Text = label, Foreground = B("MutedBrush"), FontWeight = strong ? FontWeight.Bold : FontWeight.Normal };
            val.FontWeight = strong ? FontWeight.Bold : FontWeight.SemiBold;
            val.Foreground = strong ? B("BlueBrush") : B("InkBrush"); val.FontSize = strong ? 18 : 14;
            Grid.SetColumn(l, 0); Grid.SetColumn(val, 1); row.Children.Add(l); row.Children.Add(val); totals.Children.Add(row);
        }
        Line("إجمالي الكراتين", _tBoxes); Line("إجمالي الأمتار", _tMeters);
        Line("الإجمالي قبل الخصم", _tSub); Line("الخصم", _tDisc); Line("القيمة المضافة", _tVat);
        Line("الإجمالي النهائي", _tTotal, true);
        Grid.SetColumn(totals, 1); g.Children.Add(totals);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Bottom };
        var draft = new Button { Content = "حفظ مسودة" }; Style(draft, false);
        var submit = new Button { Content = "تقديم للاعتماد" }; Style(submit, true);
        draft.Click += (_, _) => Save(false); submit.Click += (_, _) => Save(true);
        btns.Children.Add(draft); btns.Children.Add(submit);
        Grid.SetColumn(btns, 0); g.Children.Add(btns);
        return g;
    }

    void Save(bool submit)
    {
        try
        {
            long custId = _customer.SelectedIndex >= 0 && _customer.SelectedIndex < _customers.Count ? _customers[_customer.SelectedIndex].Id : 0;
            if (custId == 0) { _msg.Foreground = Brushes.Crimson; _msg.Text = "اختار العميل الأول"; return; }
            var inputs = new List<Cycle.PermitLineInput>();
            foreach (var r in _rows)
            {
                string code = (r.Code.Text ?? "").Trim(); if (code.Length == 0) continue;
                var info = r.Item ?? Safe(() => Data.Db.ItemByCode(code));
                inputs.Add(new Cycle.PermitLineInput { Code = code, MPerBox = info?.MetersPerBox ?? 0, Boxes = Num(r.Boxes.Text) ?? 0, UnitPrice = Num(r.Price.Text), DiscountPct = Num(r.Disc.Text) ?? 0, ItemPrice = info?.Price ?? 0, ItemSorting = info?.Sorting ?? "" });
            }
            var (_, number) = Data.Db.SavePermit(_date.Text ?? "", custId, _payment.SelectedItem?.ToString() ?? "آجل", _notes.Text ?? "", _channel, inputs, submit);
            _msg.Foreground = Brushes.SeaGreen; _msg.Text = $"اتحفظ التصريح {number}" + (submit ? " واتبعت للحسابات للاعتماد." : " كمسودة.");
        }
        catch (Cycle.CycleError e) { _msg.Foreground = Brushes.Crimson; _msg.Text = e.Message; }
        catch (Exception e) { _msg.Foreground = Brushes.Crimson; _msg.Text = "خطأ: " + e.Message; }
    }

    static void Style(Button b, bool primary)
    {
        b.Padding = new Thickness(16, 9, 16, 9); b.CornerRadius = new CornerRadius(10);
        b.FontWeight = FontWeight.SemiBold; b.Foreground = primary ? Brushes.White : B("InkBrush");
        b.Background = primary ? B("BlueBrush") : B("SoftBrush"); b.BorderThickness = new Thickness(0);
    }
}
