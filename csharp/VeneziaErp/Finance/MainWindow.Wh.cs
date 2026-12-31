using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using VeneziaErp.Data;
using Wh = VeneziaErp.Data.Fin.Wh;

namespace VeneziaErp;

/// <summary>المخازن الستة بكل تاباتها — نقل sales/ui/wh_pages.py (نفس الأعمدة والكروت والأذون).</summary>
public partial class MainWindow
{
    public const string WhCycle = "المخازن";
    static readonly (string Key, string Name)[] WhTabs_ = { ("dash", "لوحة المخزن"), ("in", "إذون الإضافة"), ("out", "إذون الصرف"), ("day", "إخطار حركة الصنف لليوم"), ("card", "كارتة الصنف (Bin Card)"), ("bal", "أرصدة وجرد المخزن"), ("log", "سجل الرقابة والتدقيق"), ("grp", "تقرير الأقسام") };
    static readonly (string Key, string Name)[] WhSpare = { ("custody", "أذون صرف العهد الشخصية"), ("equipment", "المعدات والكبّات"), ("spare_suppliers", "موردي قطع الغيار"), ("contractors", "دليل غير المعيّنين والمقاولين") };
    readonly Dictionary<string, string> _whTab = new();
    List<(string Name, string[] Perms, Func<Control> Build)> WhScreens() => Scr(("صرف وتسليم المبيعات", StorePage)).Concat(Wh.Kinds.Select(k => (k.Name, new[] { "warehouses" }, (Func<Control>)(() => WhPage(k.Kind))))).Append(("تحويل بين المخازن", new[] { "warehouses" }, (Func<Control>)WhTransferPage)).Append(("إدارة المخازن", new[] { "warehouses" }, (Func<Control>)WhManagePage)).ToList();

    // ======================= إدارة المخازن (نقل WarehousesPage من البايثون) =======================
    Control WhManagePage()
    {
        FinPage? p = null;
        var btns = new List<Button>();
        if (Session.Has("warehouses"))
        {
            btns.Add(Ui.Btn("＋ مخزن جديد", "primary", () => Safe(async () => { var n = await Prompt("مخزن جديد", "اسم المخزن:"); if (!string.IsNullOrWhiteSpace(n)) { Wh.Add(n!); p!.Reload(); Say("اتضاف المخزن ✓"); } })));
            btns.Add(Ui.Btn("✏️ تغيير الاسم", "", () => Safe(async () => { if (Need(p!, "اختار مخزن الأول") is { } r) { var n = await Prompt("تغيير الاسم", "الاسم الجديد:", r.S("name")); if (!string.IsNullOrWhiteSpace(n)) { Wh.Rename(r.L("id"), n!); p!.Reload(); Say("اتغيّر الاسم ✓"); } } })));
            btns.Add(Ui.Btn("🚫 تفعيل / تعطيل", "", () => { if (Need(p!, "اختار مخزن الأول") is { } r) Safe(() => { Wh.SetActive(r.L("id"), r.L("active") == 0); p!.Reload(); Say("اتغيّرت الحالة ✓"); return Task.CompletedTask; }); }));
        }
        btns.Add(Ref(() => p));
        p = new FinPage(this, "المخازن", "مخازن الشركة — الأساسية بالإضافة لأي مخازن مخصّصة تضيفها. الأرصدة والحركة التفصيلية في شاشات المخازن وأرصدة المخزون.", Amber, "إدارة المخازن", btns.ToArray()).Search("بحث باسم المخزن…").FilterRow().View(p_Print(() => p));
        p.NoRec = true;
        var b = p.Table(new[] { FinPage.S("المخزن", 300, "name", "b"), FinPage.S("النوع", 170, "kindlabel"), FinPage.F("الرصيد", 140, r => Ui.Qty(r.D("balance")), "m"), FinPage.F("الحالة", 110, r => r.L("active") != 0 ? "نشط" : "معطل", "s") });
        p.Reload = () =>
        {
            var r = Wh.All().Where(w => p.Query == "" || w.S("name").Hit(p.Query)).ToList();
            foreach (var w in r) { w["kindlabel"] = w.S("kind") == "" ? "مخصّص (بالعدد)" : (Wh.Kinds.FirstOrDefault(k => k.Kind == w.S("kind")).Name ?? w.S("kind")); w["balance"] = Wh.Balance(w.L("id")); }
            p.Fill(b, r); Ui.Kpis(p.Kpi, ("عدد المخازن", $"{r.Count:N0}", Amber), ("النشطة", $"{r.Count(x => x.L("active") != 0):N0}", Green));
        };
        p.Reload(); return p;
    }

    // ======================= تحويل بين المخازن (نقل WarehouseTransferPage من البايثون) =======================
    Control WhTransferPage()
    {
        FinPage? p = null;
        var btns = new List<Button>
        {
            Ui.Btn("↔ تحويل جديد", "primary", () => Safe(async () =>
            {
                var f = new Fields(2);
                var whs = Wh.All(true);                                   // كل المخازن (الأساسية + المخصّصة)
                var names = whs.Select(w => w.S("name")).ToList();
                f.Combo("from", "من مخزن *", () => names);
                f.Combo("to", "إلى مخزن *", () => names);
                ItemCombo(f);
                f.Money("qty", "الكمية (م²)");
                f.Money("boxes", "الكراتين");
                f.Text("notes", "ملاحظات");
                Func<string>? doc = null; var bl = Ui.Text("", 13.5, "#0F766E", true); void Bl() { try { var it = Wh.Item(f.S("item")); bl.Text = string.Join("     ·     ", new[] { f.S("from"), f.S("to") }.Where(n => n != "").Select(n => whs.FirstOrDefault(w => w.S("name") == n) is { } w ? $"رصيد {n}: {Ui.Qty(Wh.Bal(it.Id, w.L("id")))}" : "")); } catch (FinError) { bl.Text = ""; } }
                foreach (var k in new[] { "from", "to", "item" }) ((Ui.Combo)f.Ctl[k]).Changed += Bl;
                var d = new Form("تحويل بين المخازن", 620, "↔ تنفيذ التحويل", () =>
                {
                    var fw = whs.FirstOrDefault(w => w.S("name") == f.S("from"));
                    var tw = whs.FirstOrDefault(w => w.S("name") == f.S("to"));
                    if (fw == null || tw == null) throw new FinError("اختار المخزن المصدر والهدف");
                    var it = Wh.Item(f.S("item")); if (f.N("boxes") == 0 && f.N("qty") == 0) throw new FinError("اكتب عدد الكراتين (أو الأمتار)");
                    double b0 = Wh.Bal(it.Id, fw.L("id")), t0 = Wh.Bal(it.Id, tw.L("id")); Wh.Transfer(it.Id, fw.L("id"), tw.L("id"), f.N("qty"), f.N("boxes"), Session.Name, Fin.Today, f.S("notes"));
                    double b1 = Wh.Bal(it.Id, fw.L("id")), t1 = Wh.Bal(it.Id, tw.L("id")); doc = () => SalesPrint.Transfer(it.Code, it.Name, fw.S("name"), tw.S("name"), b0 - b1, f.N("qty"), (b0, b1), (t0, t1), f.S("notes")); return Task.CompletedTask;
                });
                d.Body.Children.Add(f); d.Body.Children.Add(bl); d.Body.Children.Add(Ui.Hint("اكتب الكراتين أو الأمتار، والتاني بيتحسب من الرصيد. ينفع من التصدير للمبيعات والعكس."));
                if (await ShowForm(d)) { p!.Reload(); if (doc != null && await Ask("اتعمل التحويل ✓\nتطبع إذن التحويل دلوقتي؟", "تم")) Doc(doc); }
            })),
            Ref(() => p)
        };
        p = new FinPage(this, "تحويل بين المخازن", "حوّل كمية صنف من مخزن لمخزن تاني — البرنامج بيتأكد إن رصيد المصدر يكفي", Teal, "تحويلات المخازن", btns.ToArray()).Search("كود/اسم الصنف").FilterRow().View(p_Print(() => p));
        var b = p.Table(new[] { FinPage.S("التاريخ", 105, "date", "d"), FinPage.S("كود الصنف", 120, "code", "b"), FinPage.S("اسم الصنف", 240, "name"), FinPage.S("المخزن", 180, "wh"), FinPage.S("الاتجاه", 110, "kind"), FinPage.Q3("م²", 110, "qty"), FinPage.M("كراتين", 110, "boxes"), FinPage.S("بواسطة", 110, "user") });
        p.NoRec = true;
        p.Reload = () => { var r = Wh.Transfers(p.Query); p.Fill(b, r); Ui.Kpis(p.Kpi, ("عدد الحركات (آخر 300)", $"{r.Count:N0}", Primary)); };
        p.Reload(); return p;
    }
    public string[] WhTabNames(string kind) => WhTabs_.Concat(kind == "spare" ? WhSpare : Array.Empty<(string, string)>()).Select(t => t.Item2).ToArray();
    public void WhGo(string kind, string tabName) { _whTab[kind] = WhTabs_.Concat(WhSpare).First(t => t.Name == tabName).Key; ShowScreen(_activeScreen); }

    Control WhPage(string kind)
    {
        var tabs = WhTabs_.Concat(kind == "spare" ? WhSpare : Array.Empty<(string, string)>()).ToArray(); string tab = _whTab.GetValueOrDefault(kind, "dash"); string name = Wh.Kinds.First(k => k.Kind == kind).Name, un = Wh.Unit(kind); long wid = Wh.Id(kind); bool fin = kind is "finished" or "export", ed = Session.Has("warehouses"); if (wid == 0) return Ui.Text("المخزن ده لسه مش متعرّف في قاعدة البيانات", 15, Red, true);
        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) }; foreach (var (k, n) in tabs) { var b = Ui.Btn(n, k == tab ? "primary" : "", () => { _whTab[kind] = k; ShowScreen(_activeScreen); }); b.FontSize = 12.5; b.Padding = new Thickness(11, 6); bar.Children.Add(b); }
        var p = WhTab(kind, tab, name, un, wid, fin, ed, tabs.First(t => t.Item1 == tab).Item2); p.TopBar(bar); return p;
    }
    static Button Ref(Func<FinPage?> p) => Ui.Btn("↻ تحديث", "", () => p()?.Reload());
    Ui.Combo ItemCombo(Fields f, string key = "item") => f.Combo(key, "الصنف *", Wh.ItemLabels, "", "اكتب الكود أو الاسم (F2)");

    FinPage WhTab(string kind, string tab, string name, string un, long wid, bool fin, bool ed, string tname)
    {
        FinPage? p = null; string exp = $"{tname} — {name}";
        if (tab == "dash")
        {
            p = new FinPage(this, name, "لوحة المخزن — نظرة سريعة على الأصناف والكميات وحركة اليوم", Primary, exp, Ref(() => p)); var k2 = new Grid { Margin = new Thickness(0, 4, 0, 0) }; p.Root.Children.Add(k2);
            p.Reload = () =>
            {
                var s = Wh.Summary(wid); Ui.Kpis(p.Kpi, ("إجمالي الأصناف بالمخزن", $"{s.L("n"):N0}", Primary), ($"إجمالي الكميات ({un})", Ui.Money(s.D("boxes")), Green), ("أصناف منخفضة", $"{s.L("low"):N0}", Amber), ("أصناف نافدة", $"{s.L("out"):N0}", Red), ($"وارد اليوم ({un})", Ui.Money(s.D("tin")), Green), ($"منصرف اليوم ({un})", Ui.Money(s.D("tout")), Red));
                if (fin) { var d = Wh.TodaySales(wid); Ui.Kpis(k2, ("مبيعات اليوم — محلي (كرتونة)", Ui.Money(d[0]), Green), ("مبيعات اليوم — تصدير (كرتونة)", Ui.Money(d[1]), Primary), ("دعاية (كرتونة)", Ui.Money(d[2]), Amber), ("إجمالي المنصرف (كرتونة)", Ui.Money(d[3]), "#7A1026")); }
            }; p.Reload(); return p;
        }
        if (tab is "in" or "out" or "log")
        {
            bool sup = tab == "in" && !fin; string lab = tab == "in" ? "استلام إذن إضافة جديد" : "إذن صرف جديد"; var btns = new List<Button>(); if (ed && tab != "log") btns.Add(Ui.Btn("➕ " + lab, tab == "in" ? "green" : "danger", () => Safe(() => WhMove(p!, kind, wid, un, fin, tab == "in", lab, name)))); btns.Add(Ref(() => p));
            p = new FinPage(this, name, tab switch { "in" => "إذون استلام ووارد المخزن", "out" => "إذون صرف وخروج المخزن", _ => "كل حركات الوارد والمنصرف بالتفصيل" }, tab switch { "in" => Green, "out" => Red, _ => Amber }, exp, btns.ToArray()).Search("كود/اسم الصنف أو البيان").Dates(30).FilterRow().View(p_Print(() => p));
            var b = p.Table(sup ? new[] { FinPage.S("رقم الفاتورة", 130, "ref_no", "b"), FinPage.S("التاريخ", 105, "date", "d"), FinPage.S("المورد", 180, "supplier"), FinPage.S("كود الصنف", 115, "code", "b"), FinPage.S("بيان الصنف", 230, "name"), FinPage.M(un, 110, "boxes"), FinPage.M("سعر الوحدة", 110, "unit_cost"), FinPage.M("القيمة", 125, "value"), FinPage.S("المستخدم", 105, "user") }
                : new[] { FinPage.S("المستند", 120, "number", "b"), FinPage.S("التاريخ", 105, "date", "d"), FinPage.S("نوع الحركة", 125, "kind"), FinPage.S("كود الصنف", 115, "code", "b"), FinPage.S("بيان الصنف", 230, "name"), FinPage.M(un, 110, "boxes"), FinPage.Q3("م²", 110, "qty"), FinPage.S("البيان", 220, "notes"), FinPage.S("المستخدم", 105, "user") }); b.RecTable = "stock_moves";
            p.Reload = () =>
            {
                var r = Wh.Moves(wid, tab == "log" ? "" : tab, p.D1, p.D2, p.Query); p.Fill(b, r); double ti = r.Where(x => x.D("boxes") > 0).Sum(x => x.D("boxes")), to = r.Where(x => x.D("boxes") < 0).Sum(x => -x.D("boxes"));
                Ui.Kpis(p.Kpi, ("عدد الإذون", $"{r.Count:N0}", "#7A1026"), ($"إجمالي الوارد ({un})", Ui.Money(ti), Green), sup ? ("إجمالي القيمة", Ui.Money(r.Sum(x => x.D("value"))), Primary) : ($"إجمالي المنصرف ({un})", Ui.Money(to), Red));
            }; p.Reload(); return p;
        }
        if (tab is "day" or "card")
        {
            bool card = tab == "card"; string s = card ? $" {un}" : ""; p = new FinPage(this, name, card ? "تتبّع الوارد والمنصرف والرصيد التراكمي لأي صنف" : "اختر الصنف وشوف وارده ومنصرفه خلال الفترة", card ? Purple : Amber, exp, Ref(() => p));
            if (card && ed) { var bn = ((WrapPanel)((Grid)((Border)p.TopControl).Child!).Children[1]).Children; int n = 0; foreach (var x in ImportBtns(p, "حركات مخزنية", Wh.Import(wid, true), new[] { "كود الصنف", "نوع الحركة", "الكمية", "م²", "التاريخ", "البيان" }, new object[] { "C6060", "إضافة", 40, 60, $"{Fin.Today.Year}-01-05", "وارد إنتاج" }, new[] { "نوع الحركة: لو فيها «صرف/منصرف/خصم» بتتحسب منصرف (−)، غير كده وارد (+).", "كود الصنف لازم يكون موجود في دليل الأصناف." })) { x.Margin = new Thickness(7, 3, 0, 3); bn.Insert(n++, x); } }
            var it = p.AddFilter("الصنف", new Ui.Combo(Wh.ItemLabels, _whItem, "اكتب الكود أو الاسم (F2)", "اختيار الصنف") { Width = 420 }); p.Dates(card ? 90 : 0).FilterRow(); var cap = Ui.Text("اختار الصنف من الخانة فوق عشان تظهر حركته.", 14, "#475569", true); p.Root.Children.Add(cap); p.View(p_Print(() => p, () => cap.Text ?? ""));
            var c = new List<FinPage.Col> { FinPage.S("التاريخ", 105, "date", "d"), FinPage.S("نوع الحركة", 130, "kind"), FinPage.S("رقم الإذن", 100, "number", "b"), FinPage.S("الجهة/البيان", 230, "source"), FinPage.M("وارد" + s, 115, "vin"), FinPage.M("منصرف" + s, 115, "vout") }; if (card) { c.Add(FinPage.M("رصيد" + s, 120, "running")); if (fin) { c.Add(FinPage.Q3("وارد م²", 110, "qvin")); c.Add(FinPage.Q3("منصرف م²", 110, "qvout")); c.Add(FinPage.Q3("رصيد م²", 115, "running_qty")); } } c.Add(FinPage.S("المستخدم", 105, "user")); var b = p.Table(c.ToArray()); b.RecTable = "stock_moves"; it.Changed += () => { _whItem = it.Value; p.Reload(); };
            p.Reload = () =>
            {
                var x = (Open: 0.0, In: 0.0, Out: 0.0, Bal: 0.0, Rows: new List<Row>()); if (it.Value != "") try { var i = Wh.Item(it.Value); x = Wh.BinCard(i.Id, wid, p.D1, p.D2); cap.Text = $"{i.Code} — {i.Name}"; } catch (FinError e) { cap.Text = e.Message; } else cap.Text = "اختار الصنف من الخانة فوق عشان تظهر حركته.";
                p.Fill(b, x.Rows); if (card) Ui.Kpis(p.Kpi, ($"الرصيد الافتتاحي ({un})", Ui.Money(x.Open), Primary), ($"إجمالي الوارد ({un})", Ui.Money(x.In), Green), ($"إجمالي المنصرف ({un})", Ui.Money(x.Out), Red), ($"الرصيد الحالي ({un})", Ui.Money(x.Bal), Teal));
            }; p.Reload(); return p;
        }
        if (tab == "bal")
        {
            var btns = new List<Button>(); if (ed) { btns.Add(Ui.Btn("➕ رصيد أول المدة", "green", () => Safe(async () => { var f = new Fields(2); ItemCombo(f); f.Date("d", "تاريخ بداية المدة", new DateOnly(Fin.Today.Year, 1, 1)); f.Money("b", $"الكمية ({un})"); f.Money("q", "المتر المربع م² (اختياري)"); var d = new Form("رصيد أول المدة — " + name, 620, "💾 حفظ الرصيد", () => { Wh.AddMove(Wh.Item(f.S("item")).Id, wid, f.N("q"), f.N("b"), "رصيد أول المدة", f.D("d"), "رصيد أول المدة", Session.Name); return Task.CompletedTask; }); d.Body.Children.Add(f); if (await ShowForm(d)) { p!.Reload(); Say("رصيد أول المدة اتسجّل ✓"); } })));
                btns.Add(Ui.Btn("📋 جرد فعلي للصنف المحدّد", "primary", () => Safe(async () => { if (Need(p!, "اختار صنف من الجدول الأول.") is not { } r) return; bool bx = !fin; double now = !fin && r.D("boxes") != 0 ? r.D("boxes") : r.D("qty"); var f = new Fields(1); f.Money("a", $"الرصيد الفعلي ({(bx ? un : "م²")})", Math.Max(0, now)); string m = ""; var d = new Form("تسجيل جرد فعلي", 460, "💾 ترحيل الجرد", () => { m = Wh.Stocktake(r.L("id"), wid, f.N("a"), bx, Session.Name); return Task.CompletedTask; }); d.Body.Children.Add(Ui.Text($"{r.S("code")} — {r.S("name")}", 14, bold: true)); d.Body.Children.Add(Ui.Hint($"الرصيد الدفتري: {Ui.Money(now)} — الفرق بيتسجّل «تسوية جرد».")); d.Body.Children.Add(f); if (await ShowForm(d)) { p!.Reload(); Say(m); } }))); } btns.Add(Ref(() => p));
            p = new FinPage(this, name, "رصيد أول المدة (يدوي/Excel) + الرصيد الفعلي لكل صنف + حالة التوفّر + جرد فعلي", Teal, "أرصدة " + name, btns.ToArray()).Search("بحث بالكود أو الاسم"); var st = p.AddFilter("الحالة", new ComboBox { ItemsSource = new[] { "كل الحالات", "متوفر", "منخفض", "نافد" }, SelectedIndex = 0 }); st.SelectionChanged += (_, _) => p.Reload(); p.FilterRow();
            p.View((ed ? ImportBtns(p, "رصيد أول المدة", Wh.Import(wid, false), new[] { "كود الصنف", "الكمية", "م²", "التاريخ" }, new object[] { "C6060", 8666, 13002.84, $"{Fin.Today.Year}-01-01" }, new[] { "الكمية = العدد/الكراتين حسب وحدة المخزن. م² اختياري (للإنتاج التام).", "التاريخ = بداية المدة. لو فاضي بياخد أول السنة الحالية.", "كود الصنف لازم يكون موجود في دليل الأصناف." }) : Array.Empty<Button>()).Append(p_Print(() => p)).ToArray());
            var b = p.Table(new[] { FinPage.S("كود الصنف", 130, "code", "b"), FinPage.S("اسم الصنف", 280, "name"), FinPage.S("المقاس", 100, "size"), FinPage.S("المجموعة", 130, "group"), FinPage.M(un, 130, "boxes"), FinPage.Q3("م²", 130, "qty"), FinPage.S("الحالة", 110, "state", "s") }); b.RecTable = "items";
            p.Reload = () => { var r = Wh.Balances(wid, p.Query, st.SelectedIndex > 0 ? (string)st.SelectedItem! : ""); p.Fill(b, r); string N(string x) => $"{r.Count(y => y.S("state") == x):N0}"; Ui.Kpis(p.Kpi, ("إجمالي الأصناف", $"{r.Count:N0}", Primary), ($"إجمالي الكميات ({un})", Ui.Money(r.Sum(x => x.D("boxes"))), Green), ("أصناف منخفضة", N("منخفض"), Amber), ("أصناف نافدة", N("نافد"), Red)); }; p.Reload(); return p;
        }
        if (tab == "grp")
        {
            p = new FinPage(this, name, "أرصدة الأصناف مجمّعة حسب المجموعة/الفئة مع القيمة التقديرية", Teal, "تقرير أقسام " + name, Ref(() => p)).Search("بحث باسم المجموعة").FilterRow().View(p_Print(() => p)); p.NoRec = true; var b = p.Table(new[] { FinPage.S("المجموعة / الفئة", 260, "group", "b"), FinPage.N("عدد الأصناف", 130, "items"), FinPage.M($"إجمالي الرصيد ({un})", 170, "boxes"), FinPage.Q3("إجمالي م²", 150, "qty"), FinPage.M("القيمة التقديرية", 170, "value") });
            p.Reload = () => { var r = Wh.Groups(wid, p.Query); p.Fill(b, r); Ui.Kpis(p.Kpi, ("عدد الأقسام", $"{r.Count:N0}", Primary), ($"إجمالي الرصيد ({un})", Ui.Money(r.Sum(x => x.D("boxes"))), Green), ("إجمالي القيمة التقديرية", Ui.Money(r.Sum(x => x.D("value"))), "#7A1026")); }; p.Reload(); return p;
        }
        if (tab == "custody")
        {
            var btns = new List<Button>(); if (ed) btns.Add(Ui.Btn("➕ إنشاء إذن صرف عهدة", "primary", () => Safe(async () => { var f = new Fields(2); f.Text("who", "المستلم *", ph: "اسم المستلم (طرف العهدة)"); f.Select("type", "نوع المستلم", new[] { "موظف بالشركة", "مقاول", "عامل", "عمالة خارجية", "خارجي" }); f.Text("role", "الوظيفة"); f.Text("item", "الصنف/المعدة *"); f.Money("n", "عدد المعدات", 1, 1, 1e6, "N0"); f.Text("sn", "السيريال"); f.Text("notes", "ملاحظات", wide: true); string no = ""; var d = new Form("إنشاء إذن صرف عهدة", 640, "💾 صرف العهدة", () => { no = Wh.AddCustody(f.S("who"), f.S("type"), f.S("role"), f.S("item"), (long)f.N("n"), f.S("sn"), f.S("notes"), Session.Name); return Task.CompletedTask; }); d.Body.Children.Add(f); if (await ShowForm(d)) { p!.Reload(); Say($"اتعمل إذن العهدة {no} ✓"); } }))); btns.Add(Ref(() => p));
            p = new FinPage(this, name, "إصدار وتوثيق أذون صرف المعدات والأدوات للموظفين والمقاولين", Teal, "أذون العهد", btns.ToArray()).Search("رقم الإذن / المستلم / الصنف / السيريال"); var st = p.AddFilter("الحالة", new ComboBox { ItemsSource = new[] { "كل الحالات", "سارية", "مرتجعة", "مفقودة" }, SelectedIndex = 0 }); st.SelectionChanged += (_, _) => p.Reload(); p.FilterRow();
            Button Set(string t, string kindB, string to, string q) => Ui.Btn(t, kindB, () => Safe(async () => { if (Need(p!, "اختار إذن من الجدول الأول.") is not { } r) return; if (r.S("status") != "سارية") { Say("العهدة دي مش سارية."); return; } if (await Ask(string.Format(q, r.S("number")))) { Wh.SetCustody(r.L("id"), to); p!.Reload(); Say(to == "مرتجعة" ? "العهدة رجعت ✓" : "اتسجّلت مفقودة"); } }));
            p.View((ed ? new[] { Set("↩ إرجاع العهدة", "green", "مرتجعة", "العهدة {0} رجعت؟"), Set("مفقودة", "danger", "مفقودة", "تسجيل العهدة {0} مفقودة؟") } : Array.Empty<Button>()).Append(p_Print(() => p)).ToArray());
            var b = p.Table(new[] { FinPage.S("رقم إذن العهدة", 140, "number", "b"), FinPage.S("تاريخ الصرف", 110, "date", "d"), FinPage.S("المستلم", 190, "recipient"), FinPage.S("نوع المستلم", 120, "recipient_type"), FinPage.S("الوظيفة", 120, "role"), FinPage.S("الصنف/المعدة", 200, "item_desc"), FinPage.N("العدد", 80, "count"), FinPage.S("السيريال", 120, "serial"), FinPage.S("الحالة", 100, "status", "s") }); b.RecTable = "custodies";
            p.Reload = () => { var all = Wh.Custody("", ""); p.Fill(b, Wh.Custody(p.Query, st.SelectedIndex > 0 ? (string)st.SelectedItem! : "")); Ui.Kpis(p.Kpi, ("إجمالي الأذون", $"{all.Count:N0}", Primary), ("عهد سارية", $"{all.Count(x => x.S("status") == "سارية"):N0}", Green), ("مفقودة", $"{all.Count(x => x.S("status") == "مفقودة"):N0}", Red)); }; p.Reload(); return p;
        }
        {
            var g = Wh.Reg[tab]; var btns = new List<Button>(); if (ed) btns.Add(Ui.Btn(g.Add, "primary", () => Safe(async () => { var f = new Fields(2); foreach (var (k, l) in g.Fields) f.Text(k, l + (k == "name" ? " *" : "")); var d = new Form(g.Add.Replace("➕ ", ""), 560, "💾 حفظ", () => { Wh.AddRegistry(tab, f.S, Session.Name); return Task.CompletedTask; }); d.Body.Children.Add(f); if (await ShowForm(d)) { p!.Reload(); Say("اتضاف ✓"); } }))); btns.Add(Ref(() => p));
            p = new FinPage(this, name, tab switch { "equipment" => "سجل المعدات والأجهزة بالمصنع", "spare_suppliers" => "الموردون المسجّلون لقطع الغيار", _ => "العمالة المؤقتة والفنيون الخارجيون والمقاولون" }, Primary, g.Title, btns.ToArray()).Search("بحث").FilterRow().View(p_Print(() => p)); p.Root.Children.Remove(p.Kpi);
            var b = p.Table(tab switch { "equipment" => new[] { FinPage.S("كود", 120, "code", "b"), FinPage.S("اسم المعدة", 260, "name"), FinPage.S("النوع", 160, "etype"), FinPage.S("المصنع", 160, "factory"), FinPage.S("الحالة", 110, "state", "s") }, "spare_suppliers" => new[] { FinPage.S("الكود", 120, "code", "b"), FinPage.S("اسم المورد", 260, "name"), FinPage.S("التليفون", 150, "phone"), FinPage.S("ملاحظات", 240, "note"), FinPage.S("الحالة", 110, "state", "s") }, _ => new[] { FinPage.S("الاسم", 230, "name", "b"), FinPage.S("الرقم القومي", 160, "national_id"), FinPage.S("التليفون", 130, "phone"), FinPage.S("المهنة", 150, "job"), FinPage.S("المقاول/الجهة", 200, "party"), FinPage.S("الحالة", 110, "state", "s") } }); b.RecTable = tab;
            p.Reload = () => p.Fill(b, Wh.Registry(tab, p.Query)); p.Reload(); return p;
        }
    }
    string _whItem = "";
    static Button p_Print(Func<FinPage?> p, Func<string>? sub = null) => Ui.Btn("طباعة", "", () => p()?.Print(sub?.Invoke() ?? ""));

    async Task WhMove(FinPage p, string kind, long wid, string un, bool fin, bool inn, string lab, string name)
    {
        bool sup = inn && !fin; var f = new Fields(2); ItemCombo(f); f.Date("d", "التاريخ"); f.Money("b", $"الكمية ({un})"); f.Money("q", "المتر المربع م² (اختياري)");
        if (sup) { f.Text("sup", "المورد", ph: "اسم المورد / الجهة الموردة"); f.Text("ref", "رقم الفاتورة", ph: "رقم فاتورة التوريد / إذن الإضافة"); f.Money("cost", "سعر الوحدة (لحساب القيمة)", fmt: "N4"); } f.Text("src", "الجهة", ph: inn ? "خط الإنتاج / الجهة" : "جهة الصرف / خط الإنتاج / المعدة"); f.Text("notes", "البيان", ph: "بيان / ملاحظات", wide: true);
        var d = new Form($"{lab} — {name}", 680, "💾 حفظ الإذن", () => { if (f.N("b") <= 0 && f.N("q") <= 0) throw new FinError("اكتب الكمية"); int sg = inn ? 1 : -1; Wh.AddMove(Wh.Item(f.S("item")).Id, wid, sg * f.N("q"), sg * f.N("b"), inn ? fin ? "وارد إنتاج تام" : "وارد" : "منصرف", f.D("d"), string.Join(" — ", new[] { f.S("src"), f.S("notes") }.Where(x => x != "")), Session.Name, sup ? f.S("sup") : "", sup ? f.S("ref") : "", sup ? f.N("cost") : 0); return Task.CompletedTask; }); d.Body.Children.Add(f);
        if (await ShowForm(d)) { p.Reload(); Say("الإذن اتسجّل ✓"); }
    }
}
