using Avalonia;
using Avalonia.Controls;
using VeneziaErp.Data;
using Cost = VeneziaErp.Data.Fin.Cost;

namespace VeneziaErp;

/// <summary>قسم التكاليف كامل (30 شاشة) — نقل sales/ui/costing_pages.py بنفس الأعمدة والمعادلات.</summary>
public partial class MainWindow
{
    public const string CostCycle = "التكاليف"; static readonly string[] CostPerms = { "cashbox", "expenses", "reports" }; const string Pink = "#9D174D"; static string F4(double v) => v.ToString("#,##0.0000", System.Globalization.CultureInfo.InvariantCulture);
    static FinPage.Col F4c(string t, double w, string k) => FinPage.F(t, w, r => F4(r.D(k)), "m");
    /// <summary>القسم الفرعي ← الشاشات، بترتيب قايمة البايثون.</summary>
    List<(string Sub, string Name, Func<Control> Build)> CostList() => new()
    {
        ("قسم قطع الغيار", "الأرصدة والتكاليف الافتتاحية", () => CostItems("الأرصدة والتكاليف الافتتاحية", "قطع غيار")), ("", "تسعير أذونات الإضافة (قطع غيار)", () => CostPricing("تسعير أذونات الإضافة (قطع غيار)", "قطع غيار")), ("", "كارتة الصنف المالية (قطع غيار)", () => CostItems("كارتة الصنف المالية (قطع غيار)", "قطع غيار")), ("", "بيان تكلفة منصرف قطع الغيار", () => CostIssues("بيان تكلفة منصرف قطع الغيار", "قطع غيار")),
        ("قسم خامات الإنتاج", "دليل وتسعير الخامات", () => CostItems("دليل وتسعير الخامات", "خامات")), ("", "تسعير أذونات الخامات", () => CostPricing("تسعير أذونات الخامات", "خامات")), ("", "كارتة صنف الخامات", () => CostItems("كارتة صنف الخامات", "خامات")), ("", "حاسبة تكلفة المتر المربع", () => CostBom("حاسبة تكلفة المتر المربع")), ("", "بطاقات الخلطات والمعايير", () => CostRecipes("بطاقات الخلطات والمعايير")), ("", "سجل بطاقات التكلفة المحفوظة", CostDesigns),
        ("الكرتون ومهمات التعبئة والمصنعيات", "دليل وأرصدة أصناف الكرتون", () => CostItems("دليل وأرصدة أصناف الكرتون", "كرتون")), ("", "تسعير أذونات إضافة الكرتون", () => CostPricing("تسعير أذونات إضافة الكرتون", "كرتون")), ("", "تسعير إضافة الأدوات والمطبوعات", () => CostPricing("تسعير إضافة الأدوات والمطبوعات", "تعبئة")), ("", "كارتة صنف المهمات والتعبئة", () => CostItems("كارتة صنف المهمات والتعبئة", "تعبئة")), ("", "تسعير منصرف الكرتون والمهمات", () => CostIssues("تسعير منصرف الكرتون والمهمات", "كرتون")), ("", "معايير تكلفة التعبئة للمتر", () => CostBom("معايير تكلفة التعبئة للمتر")), ("", "سجل أذونات وتوريدات المخزن", () => CostReceipts("سجل أذونات وتوريدات المخزن", "كرتون")),
        ("مخزن وتكاليف الزيوت", "دليل وتقييم أصناف الزيوت", () => CostItems("دليل وتقييم أصناف الزيوت", "زيوت")), ("", "تسعير أذونات الزيوت", () => CostPricing("تسعير أذونات الزيوت", "زيوت")), ("", "كارتة الصنف بالمتوسط", () => CostItems("كارتة الصنف بالمتوسط", "زيوت")), ("", "سجل أذون الإضافة والصرف (زيوت)", () => CostReceipts("سجل أذون الإضافة والصرف (زيوت)", "زيوت")), ("", "مجمع تكاليف الأقسام", CostPool),
        ("تكاليف الإنتاج التام", "لوحة حصر الإنتاج التام", () => CostCensus("لوحة حصر الإنتاج التام")), ("", "حصر الرقابة الفنية", () => CostCensus("حصر الرقابة الفنية")), ("", "استيراد شيت إكسيل الإنتاج", () => CostCensus("استيراد شيت إكسيل الإنتاج")), ("", "كارتة تكلفة المتر المربع", CostProduct), ("", "مطابقة إضافات المخزن (CPS)", CostCps), ("", "تسجيل خلط المبخور", () => CostRecipes("تسجيل خلط المبخور")),
        ("عام", "أذونات منصرف التكاليف", () => CostIssues("أذونات منصرف التكاليف", "قطع غيار")), ("", "سجل رقابة وتدقيق التكاليف", CostAudit),
    };
    List<(string Name, string[] Perms, Func<Control> Build)> CostScreens() => CostList().Select(x => (x.Name, CostPerms, x.Build)).ToList();
    static bool CostEd => Session.Has("cost_edit"); static void CostGate() { if (!CostEd) throw new FinError("مالكش صلاحية تعديل التكاليف"); }
    /// <summary>نافذة إدخال وبعدها تحديث الشاشة ورسالة.</summary>
    Button FormBtn(string text, string kind, Func<FinPage> p, string title, double w, Action<Fields> build, Func<Fields, string> save, string? hint = null, string saveText = "💾 حفظ", int cols = 2) => Ui.Btn(text, kind, () => Safe(async () =>
    { var f = new Fields(cols); build(f); string m = ""; var d = new Form(title, w, saveText, () => { CostGate(); m = save(f); return Task.CompletedTask; }); if (hint != null) d.Body.Children.Add(Ui.Hint(hint)); d.Body.Children.Add(f); if (await ShowForm(d)) { p().Reload(); Say(m); } }));

    Control CostItems(string title, string sec)
    {
        FinPage p = null!; long card = 0; var cap = Ui.Text("", 14.5, "#7A1026", true); cap.IsVisible = false; FinPage.Tbl a = null!, c = null!; var back = Ui.Btn("↩ رجوع للقايمة", "", () => { card = 0; p.Reload(); }); back.IsVisible = false;
        p = new FinPage(this, title, "أصناف المخزن المناظر بأرصدتها ومتوسطها المرجح وقيمتها — جاية من حركات المخزن مباشرة", Pink, "تكاليف_" + sec, back, Ref(() => p)).Search("بحث بالكود / الاسم…").FilterRow(); p.Root.Children.Add(cap);
        void Open(Row r) { card = r.L("id"); p.Reload(); }
        var ex = new List<Button> { Ui.Btn("👁 كارتة الصنف", "blue", () => { if (card == 0 && Need(p, "اختر صنف من القايمة") is { } r) Open(r); }) };
        if (CostEd) { ex.Add(Ui.Btn("✏️ تعديل بيانات الصنف", "primary", () => Safe(async () => { if (card != 0 || Need(p, "اختر صنف من القايمة") is not { } r) return; var f = new Fields(1); f.Text("code", "كود الصنف *", r.S("code")); f.Text("name", "اسم الصنف *", r.S("name")); f.Text("grp", "المجموعة", r.S("grp")); var d = new Form("تعديل بيانات الصنف", 480, "💾 حفظ", () => { CostGate(); Cost.EditItem(r.L("id"), f.S("code"), f.S("name"), f.S("grp")); return Task.CompletedTask; }); d.Body.Children.Add(Ui.Hint("السعر بيتحدد من «تسعير الأذونات»، مش من هنا.")); d.Body.Children.Add(f); if (await ShowForm(d)) { p.Reload(); Say("بيانات الصنف اتحدّثت ✓"); } }))); ex.AddRange(ImportBtns(p, title, Cost.ImportPrices(sec), new[] { "كود الصنف", "اسم الصنف (للمعلومية)", "سعر الوحدة" }, new object[] { "SP-1001", "صنف من المخزن", 125 }, new[] { "بيسعّر حركات الوارد غير المسعّرة للصنف." })); }
        ex.Add(p_Print(() => p, () => cap.IsVisible ? cap.Text ?? "" : "")); p.View(ex.ToArray());
        a = p.Table(new[] { FinPage.S("كود الصنف", 125, "code", "b"), FinPage.S("اسم الصنف ومواصفاته", 280, "name"), FinPage.S("المجموعة", 130, "grp"), FinPage.S("الوحدة", 100, "unit"), FinPage.N("الرصيد المخزني", 125, "balance"), F4c("المتوسط المرجح", 130, "avg"), FinPage.M("قيمة الرصيد", 140, "value") }, open: Open); a.RecTable = "items";
        c = p.Table(new[] { FinPage.S("التاريخ", 105, "date", "d"), FinPage.S("الحركة", 125, "kind"), FinPage.S("رقم الإذن", 120, "ref", "b"), FinPage.F("المورد / الجهة", 210, r => r.S("supplier") != "" ? r.S("supplier") : r.S("notes")), FinPage.N("الكمية", 105, "qty"), F4c("سعر الوحدة", 120, "price"), FinPage.M("القيمة", 130, "value"), FinPage.N("الرصيد", 110, "bal"), F4c("المتوسط بعد الحركة", 135, "avg") }); c.RecTable = "stock_moves"; c.Host.IsVisible = false;
        p.Reload = () =>
        {
            var st = Cost.Stats(sec); Ui.Kpis(p.Kpi, ("عدد الأصناف", $"{st.Count:N0}", Pink), ("قيمة المخزون بالمتوسط", Ui.Money(st.Value) + " ج.م", Green), ("أذونات بانتظار التسعير", $"{st.Unpriced:N0}", Amber)); bool on = card != 0; cap.IsVisible = back.IsVisible = c.Host.IsVisible = on; a.Host.IsVisible = p.Filter.IsVisible = !on; p.ActiveIx = on ? 1 : 0;
            if (!on) { p.Fill(a, Cost.Items(sec, p.Query)); return; } var r = Cost.Items(sec).FirstOrDefault(x => x.L("id") == card); if (r == null) { card = 0; p.Reload(); return; } cap.Text = $"كارتة الصنف: {r.S("code")} — {r.S("name")}   |   الرصيد {Ui.Qty(r.D("balance"))} {r.S("unit")}   |   المتوسط {F4(r.D("avg"))}   |   القيمة {Ui.Money(r.D("value"))} ج.م"; p.Fill(c, Cost.Card(sec, card));
        }; p.Reload(); return p;
    }
    Control CostPricing(string title, string sec)
    {
        FinPage p = null!; p = new FinPage(this, title, "قسم التكاليف هو اللي بيسعّر — حركات الوارد اللي داخلة المخزن من غير سعر، تحط لها سعر الوحدة فالمتوسط المرجح يتحدّث", Amber, "أذونات غير مسعرة", Ref(() => p)); var ex = new List<Button>(); var done = p.AddFilter("", new CheckBox { Content = "المسعّرة قبل كده (لتصليح السعر)" }); done.IsCheckedChanged += (_, _) => p.Reload(); p.FilterRow();
        async Task Price(Row r) { var f = new Fields(1); f.Money("c", "سعر الوحدة *", r.D("price"), fmt: "N4"); var d = new Form("تسعير الإذن", 460, "💾 اعتماد السعر", () => { CostGate(); Cost.Price(r.L("id"), f.N("c")); return Task.CompletedTask; }); d.Body.Children.Add(Ui.Text($"إذن {(r.S("permit") == "" ? "—" : r.S("permit"))} — {r.S("name")} — الكمية {Ui.Qty(r.D("qty"))}", 14, bold: true)); d.Body.Children.Add(f); if (await ShowForm(d)) { p.Reload(); Say("اتسعّر الإذن — المتوسط المرجح اتحدّث ✓"); } }
        if (CostEd) ex.Add(Ui.Btn("💾 تسعير الإذن المحدّد", "primary", () => Safe(async () => { if (Need(p, "اختر إذن من القايمة.") is { } r) await Price(r); }))); ex.Add(p_Print(() => p)); p.View(ex.ToArray());
        var b = p.Table(new[] { FinPage.S("رقم الإذن", 130, "permit", "b"), FinPage.S("التاريخ", 110, "date", "d"), FinPage.S("المورد / الجهة", 210, "party"), FinPage.S("كود الصنف", 125, "code"), FinPage.S("اسم الصنف", 260, "name"), FinPage.N("الكمية", 110, "qty"), FinPage.S("الوحدة", 100, "unit"), FinPage.F("السعر الحالي", 120, r => r.D("price") > 0 ? F4(r.D("price")) : "—", "m") }, open: r => { if (CostEd) Safe(() => Price(r)); }); b.RecTable = "stock_moves";
        p.Reload = () => { bool dn = done.IsChecked == true; var r = Cost.Unpriced(sec, dn); p.Fill(b, r); Ui.Kpis(p.Kpi, (dn ? "أذونات مسعّرة" : "أذونات بانتظار التسعير", $"{r.Count:N0}", Amber), (dn ? "إجمالي كمياتها" : "إجمالي الكميات غير المسعّرة", Ui.Money(r.Sum(x => x.D("qty"))), InkC)); }; p.Reload(); return p;
    }
    Control CostIssues(string title, string sec)
    {
        FinPage p = null!; p = new FinPage(this, title, "تكلفة المنصرف للإنتاج والأقسام بالمتوسط المرجح لحظة الصرف", Red, "منصرف_" + sec, Ref(() => p)).Dates(30).FilterRow().View(p_Print(() => p));
        var b = p.Table(new[] { FinPage.S("التاريخ", 105, "date", "d"), FinPage.S("رقم الإذن", 120, "ref"), FinPage.S("كود الصنف", 120, "code", "b"), FinPage.S("اسم الصنف", 250, "name"), FinPage.S("القسم المنصرف له", 200, "dept"), FinPage.N("الكمية", 105, "qty"), F4c("تكلفة الوحدة", 125, "unit_cost"), FinPage.M("القيمة", 135, "value") }); b.RecTable = "stock_moves";
        p.Reload = () => { var r = Cost.Issues(sec, p.D1, p.D2); p.Fill(b, r); Ui.Kpis(p.Kpi, ("عدد الحركات", $"{r.Count:N0}", Red), ("إجمالي تكلفة المنصرف", Ui.Money(r.Sum(x => x.D("value"))) + " ج.م", Green), ("إجمالي الكميات المنصرفة", $"{r.Sum(x => x.D("qty")):N0}", Primary)); }; p.Reload(); return p;
    }
    Control CostReceipts(string title, string sec)
    {
        FinPage p = null!; p = new FinPage(this, title, "كل أذونات الوارد والتوريدات للمخزن مع قيمتها وحالة التسعير", Green, "توريدات_" + sec, Ref(() => p)).Dates(60).FilterRow().View(p_Print(() => p));
        var b = p.Table(new[] { FinPage.S("التاريخ", 105, "date", "d"), FinPage.S("رقم الإذن", 120, "ref"), FinPage.S("المورد", 190, "supplier"), FinPage.S("كود الصنف", 120, "code", "b"), FinPage.S("اسم الصنف", 240, "name"), FinPage.N("الكمية", 105, "qty"), FinPage.F("سعر الوحدة", 120, r => r.B("priced") ? F4(r.D("unit_cost")) : "—", "m"), FinPage.F("القيمة", 125, r => r.B("priced") ? Ui.Money(r.D("value")) : "", "m"), FinPage.F("الحالة", 130, r => r.B("priced") ? "مسعّر" : "بانتظار التسعير", "s") }); b.RecTable = "stock_moves";
        p.Reload = () => { var r = Cost.Receipts(sec, p.D1, p.D2); p.Fill(b, r); int n = r.Count(x => x.B("priced")); Ui.Kpis(p.Kpi, ("عدد الأذونات", $"{r.Count:N0}", Green), ("مسعّرة", $"{n:N0}", Primary), ("بانتظار التسعير", $"{r.Count - n:N0}", Amber)); }; p.Reload(); return p;
    }
    static readonly (string K, string L, double V)[] BomF = { ("cp", "سعر الكرتونة", 0), ("cm", "أمتار الكرتونة (م²)", 0), ("cpp", "كراتين / بالتة", 0), ("pp", "سعر البالتة الخشبية", 0), ("wp", "الهالك المعياري %", 2) };
    Control CostBom(string title)
    {
        FinPage p = null!; var calc = new Fields(5); foreach (var (k, l, v) in BomF) calc.Money(k, l, v, fmt: "N4"); var top = new List<Button>();
        if (CostEd) top.Add(FormBtn("💾 معيار جديد (BOM)", "primary", () => p, "حفظ معيار تعبئة (المقاس الموجود بيتحدّث)", 640, f => { f.Text("size", "المقاس *", ph: "60×60"); f.Text("item", "الكرتونة المخصصة (كود/اسم)"); foreach (var (k, l, _) in BomF) f.Money(k, l, calc.N(k), fmt: "N4"); }, f => { bool had = Cost.HasBom(f.S("size")); Cost.SaveBom(f.S("size"), f.S("item"), f.N("cp"), f.N("cm"), f.N("cpp"), f.N("pp"), f.N("wp")); return had ? $"المقاس {f.S("size")} كان متسجّل — اتحدّث بالأرقام الجديدة ✓" : $"اتحفظ معيار المقاس {f.S("size")} ✓"; })); top.Add(Ref(() => p));
        p = new FinPage(this, title, "تكلفة التعبئة للمتر = تكلفة الكرتون + تكلفة البالتة · الكرتون/م = (سعر الكرتونة×(1+هالك))÷أمتار الكرتونة · البالتة/م = سعر البالتة÷(أمتار الكرتونة×كراتين/بالتة)", Teal, "معايير التعبئة", top.ToArray()); p.Root.Children.Add(Card(new StackPanel { Children = { Ui.Hint("اكتب الأرقام في الخانات والحساب بيظهر في الكروت فوق."), calc } })); p.View(p_Print(() => p));
        var b = p.Table(new[] { FinPage.S("المقاس", 100, "size", "b"), FinPage.S("الكرتونة", 170, "carton_item"), F4c("سعر الكرتونة", 115, "cp"), F4c("أمتار الكرتونة", 115, "cm"), FinPage.M("كراتين/بالتة", 105, "cpp"), F4c("سعر البالتة", 115, "pp"), FinPage.F("هالك %", 85, r => $"{r.D("wp"):N1}", "m"), F4c("كرتون/م", 105, "c"), F4c("بالتة/م", 105, "p"), FinPage.F("إجمالي تكلفة المتر", 150, r => F4(r.D("t")) + " ج/م²", "m") }); b.RecTable = "cost_bom";
        void Show() { var m = Cost.Meter(calc.N("cp"), calc.N("cm"), calc.N("cpp"), calc.N("pp"), calc.N("wp")); Ui.Kpis(p.Kpi, ("تكلفة الكرتون/م", F4(m.C), Primary), ("تكلفة البالتة/م", F4(m.P), Amber), ("إجمالي تكلفة التعبئة للمتر", F4(m.T) + " ج.م/م²", Teal)); } foreach (var (k, _, _) in BomF) ((NumericUpDown)calc.Ctl[k]).ValueChanged += (_, _) => Show();
        p.Reload = () => { p.Fill(b, Cost.Boms()); Show(); }; p.Reload(); return p;
    }
    static void Rcp(Fields f, Row? r)
    {
        var c = r == null ? new() : Cost.Components(r); f.Text("code", "كود الخلطة *", r?.S("code") ?? "", "REC-BODY-STD"); f.Text("name", "اسم الخلطة", r?.S("name") ?? ""); f.Select("kind", "النوع", new[] { "جسم", "بطانة", "جليز", "حبر", "أخرى" }, r?.S("kind") is { Length: > 0 } k ? k : "جسم");
        for (int i = 1; i <= Math.Max(6, c.Count); i++) { var x = i <= c.Count ? c[i - 1] : ("", 0, 0); f.Text($"n{i}", $"الخامة {i}", x.Item1); f.Money($"p{i}", "النسبة %", x.Item2); f.Money($"c{i}", "سعر الوحدة", x.Item3); }
    }
    static void SaveRcp(Fields f, long id) => Cost.SaveRecipe(f.S("code"), f.S("name"), f.S("kind"), Enumerable.Range(1, 40).TakeWhile(i => f.Ctl.ContainsKey($"n{i}")).Select(i => (f.S($"n{i}"), f.N($"p{i}"), f.N($"c{i}"))), id);
    Control CostRecipes(string title)
    {
        FinPage p = null!; var top = new List<Button>(); if (CostEd) top.Add(FormBtn("➕ خلطة جديدة", "primary", () => p, "خلطة معيارية", 760, f => { Rcp(f, null); }, f => { SaveRcp(f, 0); return "اتحفظت الخلطة ✓"; }, "تكلفة الخلطة = مجموع (النسبة × السعر). المجموع مايعدّيش 100%.", cols: 3)); top.Add(Ref(() => p));
        p = new FinPage(this, title, "الخلطات المعيارية (جسم/بطانة/جليز/حبر) ومكوّناتها وتكلفتها للوحدة", Primary, "الخلطات", top.ToArray()).View((CostEd ? new[] { Ui.Btn("✏️ تعديل المكوّنات", "primary", () => Safe(async () => { if (Need(p, "اختر خلطة من القايمة") is not { } r) return; var f = new Fields(3); Rcp(f, r); var d = new Form("تعديل خلطة " + r.S("code"), 760, "💾 حفظ", () => { CostGate(); SaveRcp(f, r.L("id")); return Task.CompletedTask; }); d.Body.Children.Add(Ui.Hint("تكلفة الخلطة = مجموع (النسبة × السعر). المجموع مايعدّيش 100%.")); d.Body.Children.Add(f); if (await ShowForm(d)) { p.Reload(); Say("اتعدّلت الخلطة ✓"); } })) } : Array.Empty<Button>()).Append(p_Print(() => p)).ToArray()); var b = p.Table(new[] { FinPage.S("كود الخلطة", 150, "code", "b"), FinPage.S("الاسم", 200, "name"), FinPage.S("النوع", 100, "kind", "s"), FinPage.S("المكوّنات (الخامة ونسبتها)", 380, "comp_txt"), FinPage.M("تكلفة الوحدة", 130, "cost") }); b.RecTable = "recipes";
        p.Reload = () => { var r = Cost.Recipes(); p.Fill(b, r); Ui.Kpis(p.Kpi, ("عدد الخلطات", $"{r.Count:N0}", Primary)); }; p.Reload(); return p;
    }
    Control CostDesigns()
    {
        FinPage p = null!; var top = new List<Button>(); void Dz(Fields f, Row? r) { var c = r == null ? new() : Cost.Colors(r); f.Text("code", "كود التصميم *", r?.S("code") ?? ""); f.Text("name", "اسم التصميم", r?.S("name") ?? ""); f.Text("size", "المقاس", r?.S("size") ?? "", "60×60"); f.Select("machine", "المصنع/الماكينة", new[] { "V3", "V2", "V1" }, r?.S("machine") is { Length: > 0 } m ? m : "V3"); f.Money("ink", "سعر كيلو الحبر (ج.م)", r?.D("price") ?? 1000); foreach (var k in Cost.Inks.Union(c.Keys)) f.Money("k" + k, k + " (Gr/Mq)", c.GetValueOrDefault(k), fmt: "N4"); }
        void Sv_(Fields f, long id) => Cost.SaveDesign(f.S("code"), f.S("name"), f.S("size"), f.S("machine"), f.Ctl.Keys.Where(k => k != "code" && k != "name" && k.StartsWith("k")).Select(k => (k[1..], f.N(k))), f.N("ink"), id); const string dzH = "تكلفة الأحبار للمتر = مجموع المعدلات × سعر الكيلو ÷ 1000";
        if (CostEd) top.Add(FormBtn("➕ بطاقة تصميم", "primary", () => p, "بطاقة تصميم جديدة", 720, f => Dz(f, null), f => { Sv_(f, 0); return "اتحفظت بطاقة التصميم ✓"; }, dzH, cols: 3)); top.Add(Ref(() => p));
        p = new FinPage(this, "بطاقات التصاميم والمعايرة (Gr/Mq)", "معدلات استهلاك الأحبار لكل تصميم وتكلفتها للمتر", Purple, "بطاقات التصميم", top.ToArray()).Search("بحث بالكود / الاسم / المقاس…").FilterRow().View((CostEd ? new[] { Ui.Btn("✏️ تعديل البطاقة", "primary", () => Safe(async () => { if (Need(p, "اختر بطاقة من القايمة") is not { } r) return; var f = new Fields(3); Dz(f, r); var d = new Form("تعديل بطاقة " + r.S("code"), 720, "💾 حفظ", () => { CostGate(); Sv_(f, r.L("id")); return Task.CompletedTask; }); d.Body.Children.Add(Ui.Hint(dzH)); d.Body.Children.Add(f); if (await ShowForm(d)) { p.Reload(); Say("اتعدّلت البطاقة ✓"); } })) } : Array.Empty<Button>()).Append(p_Print(() => p)).ToArray()); var b = p.Table(new[] { FinPage.S("كود التصميم", 150, "code", "b"), FinPage.S("الاسم", 200, "name"), FinPage.S("المقاس", 100, "size"), FinPage.S("الماكينة", 100, "machine", "s"), FinPage.S("معدلات الألوان (Gr/Mq)", 320, "txt"), F4c("إجمالي Gr/Mq", 130, "total"), FinPage.M("سعر الكيلو", 110, "price"), F4c("تكلفة الأحبار/م²", 140, "ink") }); b.RecTable = "design_cards";
        p.Reload = () => { var r = Cost.Designs(p.Query); p.Fill(b, r); Ui.Kpis(p.Kpi, ("عدد البطاقات", $"{r.Count:N0}", Purple)); }; p.Reload(); return p;
    }
    static readonly string[] Sorts = { "أول", "ثاني", "تجاري", "رابع/كسر" };
    Control CostCensus(string title)
    {
        FinPage p = null!; var top = new List<Button>(); if (CostEd) top.Add(FormBtn("➕ تسجيل حصر", "primary", () => p, "حصر إنتاج تام (الرقابة الفنية) بالفرز", 640, f => { f.Date("d", "التاريخ"); f.Text("line", "خط الإنتاج", ph: "خط 1 / 2 / 3"); f.Text("design", "التصميم"); f.Text("size", "المقاس", ph: "60×60"); foreach (var s in Sorts) f.Money(s, $"فرز {s} (م²)"); }, f => { Cost.AddRun(f.D("d"), f.S("line"), f.S("design"), f.S("size"), Sorts.Select(f.N).ToArray()); return "اتسجّل الحصر ✓"; })); top.Add(Ref(() => p));
        p = new FinPage(this, title, "حصر الإنتاج التام بالفرز (أول/ثاني/تجاري/رابع) لكل خط وتصميم", Purple, "حصر_الإنتاج", top.ToArray()).Dates(30).FilterRow(); p.View((CostEd ? ImportBtns(p, title, Cost.ImportRuns, new[] { "التاريخ", "الخط", "التصميم", "المقاس", "فرز أول م²", "فرز ثاني م²", "تجاري م²", "رابع/كسر م²" }, new object[] { "2026-12-29", "خط 1", "fashion/121", "60×60", 1000, 120, 60, 30 }, new[] { "كل سطر = حصر يوم لتصميم." }) : Array.Empty<Button>()).Append(p_Print(() => p)).ToArray());
        var b = p.Table(new[] { FinPage.S("التاريخ", 110, "date", "d"), FinPage.S("الخط", 90, "line", "s"), FinPage.S("التصميم", 190, "design", "b"), FinPage.S("المقاس", 100, "size"), FinPage.N("فرز أول", 115, "first"), FinPage.N("فرز ثاني", 115, "second"), FinPage.N("تجاري", 110, "commercial"), FinPage.N("رابع/كسر", 110, "fourth"), FinPage.Q3("الإجمالي م²", 125, "total") }); b.RecTable = "production_runs";
        p.Reload = () => { var r = Cost.Census(p.D1, p.D2); p.Fill(b, r); double T(string k) => r.Sum(x => x.D(k)); double t = T("total"); Ui.Kpis(p.Kpi, ("إجمالي الإنتاج", $"{t:N0} م²", Purple), ("فرز أول", $"{T("first"):N0}", Green), ("فرز ثاني", $"{T("second"):N0}", Primary), ("تجاري+رابع", $"{T("commercial") + T("fourth"):N0}", Amber), ("نسبة الأول %", $"{(t == 0 ? 0 : T("first") / t * 100):N1}%", Teal)); }; p.Reload(); return p;
    }
    Control CostPool()
    {
        FinPage p = null!; p = new FinPage(this, "مجمّع تكاليف الأقسام", "إجمالي تكلفة المنصرف مجمّعة حسب القسم المنصرف له — لتوزيع التكاليف على الأقسام", Teal, "مجمع_الأقسام", Ref(() => p)); p.NoRec = true; var sec = p.AddFilter("القسم المصدر", new ComboBox { ItemsSource = Cost.Sections, SelectedItem = "زيوت" }); sec.SelectionChanged += (_, _) => p.Reload(); p.Dates(30).FilterRow().View(p_Print(() => p));
        var b = p.Table(new[] { FinPage.S("القسم / مركز التكلفة", 280, "dept", "b"), FinPage.N("عدد الحركات", 130, "count"), FinPage.N("إجمالي الكميات", 140, "qty"), FinPage.M("إجمالي القيمة", 160, "value"), FinPage.F("النسبة %", 110, r => $"{r.D("pct"):N1}%", "m") }); p.Reload = () => { var r = Cost.Depts((string)sec.SelectedItem!, p.D1, p.D2); p.Fill(b, r); Ui.Kpis(p.Kpi, ("عدد الأقسام", $"{r.Count:N0}", Teal), ("إجمالي تكلفة المنصرف", Ui.Money(r.Sum(x => x.D("value"))) + " ج.م", Green)); }; p.Reload(); return p;
    }
    Control CostProduct()
    {
        FinPage p = null!; p = new FinPage(this, "كارتة تكلفة المتر المربع", "تكلفة المتر للمنتج التام = تكلفة الأحبار (بطاقة التصميم) + تكلفة التعبئة (BOM المقاس)", Teal, "كارتة المتر", Ref(() => p)); var d = p.AddFilter("التصميم", new Ui.Combo(() => Cost.Designs().Select(x => x.S("code")), "", "اختر تصميم", "التصميم") { Width = 280 }); var z = p.AddFilter("المقاس", new TextBox { Width = 130 }); p.FilterRow(); p.Root.Children.Add(Ui.Hint("اختر تصميم أو اكتب مقاس (المقاس بيتاخد من التصميم لو سيبته فاضي)."));
        p.Reload = () => { var c = Cost.Product(d.Value, (z.Text ?? "").Trim()); Ui.Kpis(p.Kpi, ("التصميم / المقاس", $"{(d.Value == "" ? "—" : d.Value)} · {(c.Size == "" ? "—" : c.Size)}", InkC), ("تكلفة الأحبار للمتر", F4(c.Ink), Purple), ("تكلفة التعبئة للمتر", F4(c.Pack), Amber), ("إجمالي تكلفة المتر", F4(c.Total) + " ج.م/م²", Teal)); }; d.Live(() => p.Reload()); z.TextChanged += (_, _) => p.Reload(); p.Reload(); return p;
    }
    Control CostCps()
    {
        FinPage p = null!; p = new FinPage(this, "مطابقة إضافات المخزن (CPS)", "مطابقة حصر المصنع (الإنتاج التام بالفرز) مع أذونات إضافة مخزن الإنتاج التام", Amber, "مطابقة CPS", Ref(() => p)).Dates(30).FilterRow();
        p.Reload = () => { var r = Cost.Cps(p.D1, p.D2); bool ok = Math.Abs(r.Diff) < .5; string c = ok ? Green : Red; Ui.Kpis(p.Kpi, ("حصر المصنع (م²)", Ui.Money(r.Census), Purple), ("إضافات المخزن (م²)", Ui.Money(r.Added), Primary), ("الفرق", Ui.Money(r.Diff), c), ("الموقف", ok ? "مطابق ✓" : "فرق ⚠", c)); p.Warn.IsVisible = true; p.Warn.Foreground = Ui.C(ok ? Green : "#92400E"); p.Warn.Text = ok ? "✅ مطابقة تامة — حصر المصنع = إضافات مخزن الإنتاج التام" : $"⚠ يوجد فرق {Ui.Money(r.Diff)} م² بين حصر المصنع وإضافات المخزن — محتاج مراجعة"; }; p.Reload(); return p;
    }
    Control CostAudit()
    {
        FinPage p = null!; p = new FinPage(this, "سجل رقابة وتدقيق التكاليف", "نظرة رقابية على كل مخازن التكاليف: الأصناف المسعّرة وغير المسعّرة وقيمة المخزون", Amber, "رقابة التكاليف", Ref(() => p)).View(p_Print(() => p)); p.NoRec = true;
        var b = p.Table(new[] { FinPage.S("قسم التكاليف", 220, "section", "b"), FinPage.N("عدد الأصناف", 140, "count"), FinPage.M("قيمة المخزون بالمتوسط", 190, "value"), FinPage.N("أذونات بانتظار التسعير", 180, "unpriced"), FinPage.F("الموقف", 140, r => r.L("unpriced") > 0 ? "يحتاج تسعير" : "مكتمل", "s") });
        p.Reload = () => { var r = Cost.Sections.Select(x => { var s = Cost.Stats(x); return new Row { ["section"] = x, ["count"] = (long)s.Count, ["value"] = s.Value, ["unpriced"] = (long)s.Unpriced }; }).ToList(); p.Fill(b, r); Ui.Kpis(p.Kpi, ("إجمالي قيمة مخزون التكاليف", Ui.Money(r.Sum(x => x.D("value"))) + " ج.م", Green), ("إجمالي أذونات بانتظار التسعير", $"{r.Sum(x => x.L("unpriced")):N0}", Amber)); }; p.Reload(); return p;
    }
}
