using System.Text.Json;
using Avalonia.Controls;
using VeneziaErp.Data;

namespace VeneziaErp;

/// <summary>المخازن + التكاليف + معاينة/تعديل/مسح + الصلاحيات — بالضغط الفعلي، والأرقام متقارنة بملف طالع من البايثون (tests_net_dump.py).</summary>
static partial class FinUiTests
{
    /// <summary>UI_DIRECT: جلسة مباشرة للاختبار بس — لما بيئة التجربة (Wine) مافيهاش PBKDF2 بتاع ويندوز.</summary>
    static void Login(string u, string p) { if (Environment.GetEnvironmentVariable("UI_DIRECT") == "1") { using var s = new Fin.Sess(); Session.Current = s.All("SELECT id,username,full_name,is_admin,perms,screen_perms FROM users WHERE username=@u", r => new Session.User(r.Lng(0), r.Str(1), r.Str(2), r.Lng(3) != 0, r.Str(4).Split(',', StringSplitOptions.RemoveEmptyEntries), r.Str(5).Split('|', StringSplitOptions.RemoveEmptyEntries).ToHashSet()), ("u", u))[0]; return; } Session.Current = null; W.OpenScreen("المالية", "وارد الصندوق"); Pump(); Put("اسم المستخدم", u); Put("كلمة المرور", p); Click("دخول"); }
    static bool Near(double a, double b, double e = .011) => Math.Abs(a - b) <= e;
    static void FillDlg(params (string L, object V)[] v) { foreach (var (l, x) in v) Put(l, x, Dlg); }
    public static void Ops(string db, string outDir, string json)
    {
        Start(db, outDir); var J = JsonDocument.Parse(File.ReadAllText(json)).RootElement; string pw = J.GetProperty("pw").GetString()!;
        T("الأقسام مقفولة من غير دخول", () => { foreach (var (cy, s) in new[] { ("المبيعات المحلية", ""), ("المخازن", ""), ("التكاليف", "") }) { Session.Current = null; var sc = s == "" ? W.AllScreens().First(x => x.Cycle == cy).Screen : s; W.OpenScreen(cy, sc); Pump(); C($"{cy} محتاجة دخول", Has("دخول") && !Host.Children.OfType<FinPage>().Any() && !Host.Children.OfType<FilterTable>().Any()); } });
        Login("admin", pw); C("دخول المدير", Session.Current != null);
        // ---- المخازن: كل مخزن × كل تاب + الأرقام
        int sh = 0; foreach (var (k, n, _) in Fin.Wh.Kinds) foreach (var t in W.WhTabNames(k)) T($"{n}/{t}", () => { W.OpenScreen("المخازن", n); W.WhGo(k, t); foreach (var r in All<DateRange>()) r.All(); Pump(); C($"فتح {n}/{t}", Host.Children[0] is FinPage p && p.Tables.All(b => b.T.VisibleRows.All(r => r.Length >= b.Cols.Length)), (Host.Children[0] as TextBlock)?.Text); if (k is "raw" or "spare" or "finished") Shot($"wh_{++sh:00}"); });
        foreach (var w in J.GetProperty("wh").EnumerateObject()) T("أرصدة " + w.Name, () =>
        {
            string n = Fin.Wh.Kinds.First(k => k.Kind == w.Name).Name; W.OpenScreen("المخازن", n); W.WhGo(w.Name, "أرصدة وجرد المخزن"); Pump(); var rows = P.Tables[0].Map.Values.ToDictionary(r => r.S("code")); var exp = w.Value.EnumerateArray().ToList();
            C($"أرصدة {n} = البايثون ({exp.Count} صنف)", rows.Count == exp.Count && exp.All(e => rows.TryGetValue(e[0].GetString()!, out var r) && Near(r.D("boxes"), e[1].GetDouble()) && Near(r.D("qty"), e[2].GetDouble()) && r.S("state") == e[3].GetString()), $"{rows.Count}/{exp.Count}");
        });
        T("إضافة وصرف خامات", () =>
        {
            string raw = "مخزن المواد الخام"; W.OpenScreen("المخازن", raw); W.WhGo("raw", "أرصدة وجرد المخزن"); Pump(); var it = J.GetProperty("raw_item").GetString()!; double B() { W.WhGo("raw", "أرصدة وجرد المخزن"); Pump(); return P.Tables[0].Map.Values.FirstOrDefault(r => r.S("code") == it)?.D("boxes") ?? 0; } double b0 = B(); string lab = Fin.Wh.ItemLabels().First(x => x.StartsWith(it + " — "));
            W.WhGo("raw", "إذون الإضافة"); Pump(); Click("استلام إذن إضافة جديد"); Click("حفظ الإذن", Dlg); C("من غير صنف/كمية مرفوض", Dlg != null && DText.Contains("اكتب الكمية")); FillDlg(("الصنف *", lab), ("الكمية (طن/كجم)", 10), ("المورد", "مورد اختبار"), ("رقم الفاتورة", "INV-77"), ("سعر الوحدة (لحساب القيمة)", 5)); Shot("d_whin", Dlg); Click("حفظ الإذن", Dlg); C("الإذن اتسجّل", Say.Contains("اتسجّل") && Sel("INV-77") && Near(P.Cur!.D("value"), 50));
            C("الكمية = العدد في مخزن الخامات", Near(P.Cur!.D("qty"), 10)); W.WhGo("raw", "إذون الصرف"); Pump(); Click("إذن صرف جديد"); FillDlg(("الصنف *", lab), ("الكمية (طن/كجم)", 4), ("الجهة", "خط 1")); Click("حفظ الإذن", Dlg); C("الرصيد زاد 6", Near(B(), b0 + 6), B());
            Sel(it); Click("جرد فعلي"); Put(All<TextBlock>(Dlg).First(x => x.Text!.StartsWith("الرصيد الفعلي")).Text!, b0 + 2, Dlg); Click("ترحيل الجرد", Dlg); C("الجرد ظبط الرصيد", Near(B(), b0 + 2), B()); W.WhGo("raw", "كارتة الصنف (Bin Card)"); Pump(); All<DateRange>().First().All(); All<Ui.Combo>().First().Value = lab; Pump(); C("كارتة الصنف: الرصيد التراكمي = الرصيد", Near(P.Tables[0].Map.Values.Last().D("running"), b0 + 2)); Shot("wh_card");
        });
        T("عهدة", () =>
        {
            W.OpenScreen("المخازن", "مخزن قطع الغيار"); W.WhGo("spare", "أذون صرف العهد الشخصية"); Pump(); Click("إنشاء إذن صرف عهدة"); FillDlg(("المستلم *", "حسن فني"), ("الصنف/المعدة *", "شنيور")); Click("صرف العهدة", Dlg); C("إذن عهدة", Say.Contains("CUST")); Sel("حسن فني"); Click("إرجاع العهدة"); Yes(); C("رجعت", Sel("حسن فني") && P.Cur!.S("status") == "مرتجعة");
            foreach (var (t, b, f) in new[] { ("المعدات والكبّات", "إضافة معدة", "اسم المعدة *"), ("موردي قطع الغيار", "إضافة مورد", "اسم المورد *"), ("دليل غير المعيّنين والمقاولين", "إضافة شخص", "اسم الشخص *") }) { W.WhGo("spare", t); Pump(); Click(b); Put(f, "اختبار " + t, Dlg); Click("حفظ", Dlg); C("إضافة في " + t, Sel("اختبار " + t)); }
            Click("مسح"); C("مقاول: بيتوقف مش بيتمسح", DText.Contains("إيقاف")); Raise(All<Button>(Dlg).First(x => (string?)x.Content == "إيقاف")); C("اتوقف", Sel("اختبار دليل") && P.Cur!.S("state") == "موقوف");
        });
        // ---- التكاليف
        int cs = 0; foreach (var n in W.AllScreens().Where(x => x.Cycle == "التكاليف").Select(x => x.Screen).ToList()) T("تكاليف " + n, () => { W.OpenScreen("التكاليف", n); foreach (var r in All<DateRange>()) r.All(); Pump(); C("فتح " + n, Host.Children[0] is FinPage p && p.Tables.All(b => b.T.VisibleRows.All(r => r.Length >= b.Cols.Length)), (Host.Children[0] as TextBlock)?.Text); Shot($"cost_{++cs:00}"); });
        C("30 شاشة تكاليف", cs == 30, cs); var J2 = J.GetProperty("cost"); Session.Current = null; Db.SetDbPath(J.GetProperty("clean").GetString()!); Login("admin", pw);
        foreach (var (sec, scr) in new[] { ("قطع غيار", "الأرصدة والتكاليف الافتتاحية"), ("خامات", "دليل وتسعير الخامات"), ("كرتون", "دليل وأرصدة أصناف الكرتون"), ("زيوت", "دليل وتقييم أصناف الزيوت") }) T("أرقام " + sec, () => { W.OpenScreen("التكاليف", scr); Pump(); var m = P.Tables[0].Map.Values.ToDictionary(r => r.S("code")); var e = J2.GetProperty(sec).EnumerateArray().ToList(); C($"متوسط وقيمة {sec} = البايثون ({e.Count})", m.Count == e.Count && e.All(x => m.TryGetValue(x[0].GetString()!, out var r) && Near(r.D("balance"), x[1].GetDouble(), .001) && Near(r.D("avg"), x[2].GetDouble(), .0002) && Near(r.D("value"), x[3].GetDouble())), $"{m.Count}/{e.Count}"); });
        foreach (var (key, scr, f) in new[] { ("issues", "بيان تكلفة منصرف قطع الغيار", "value"), ("receipts", "سجل أذونات وتوريدات المخزن", "value"), ("bom", "معايير تكلفة التعبئة للمتر", "t"), ("recipes", "بطاقات الخلطات والمعايير", "cost"), ("designs", "سجل بطاقات التكلفة المحفوظة", "ink"), ("census", "لوحة حصر الإنتاج التام", "total") }) T("أرقام " + scr, () => { W.OpenScreen("التكاليف", scr); foreach (var r in All<DateRange>()) r.All(); Pump(); var e = J2.GetProperty(key); double t = P.Tables[0].Map.Values.Sum(r => r.D(f)); C($"{scr} = البايثون ({e[0].GetInt32()} صف)", N() == e[0].GetInt32() && Near(t, e[1].GetDouble(), .02), $"{N()} {t} ≠ {e}"); });
        T("تسعير", () => { W.OpenScreen("التكاليف", "تسعير أذونات الخامات"); Pump(); if (N() == 0) { string lab = Fin.Wh.ItemLabels()[0]; Fin.Wh.AddMove(Fin.Wh.Item(lab).Id, Fin.Wh.Id("raw"), 0, 7, "وارد", Fin.Today, "", "t"); P.Reload(); Pump(); } int n = N(); P.Tables[0].T.Select(P.Tables[0].T.VisibleRows[0]); Pump(); Click("تسعير الإذن المحدّد"); Click("اعتماد السعر", Dlg); C("سعر صفر مرفوض", DText.Contains("اكتب سعر الوحدة")); Put("سعر الوحدة *", 12.5, Dlg); Click("اعتماد السعر", Dlg); C("اتسعّر", N() == n - 1 && Say.Contains("اتسعّر")); });
        T("معيار تعبئة", () => { W.OpenScreen("التكاليف", "حاسبة تكلفة المتر المربع"); Pump(); Put("سعر الكرتونة", 10); Put("أمتار الكرتونة (م²)", 1.44); Put("كراتين / بالتة", 40); Put("سعر البالتة الخشبية", 200); Pump(); C("الحاسبة: 7.0833 + 3.4722", Kp(0) == "7.0833" && Kp(1) == "3.4722" && Kp(2).StartsWith("10.5556"), Kp(0) + "/" + Kp(1) + "/" + Kp(2)); Click("معيار جديد"); Put("المقاس *", "33×33", Dlg); Click("حفظ", Dlg); C("المعيار اتحفظ بنفس الأرقام", Sel("33×33") && Near(P.Cur!.D("t"), 10.5556, .0002)); Click("معاينة"); C("معاينة المعيار", DText.Contains("33×33")); Close(); Click("مسح"); Raise(All<Button>(Dlg).First(x => (string?)x.Content == "مسح")); C("المعيار اتمسح ونزل المحذوفات", !Sel("33×33") && Fin.Trash.Rows().Any(r => r.S("title").Contains("33×33"))); });
        T("خلطة وتصميم وحصر", () =>
        {
            W.OpenScreen("التكاليف", "بطاقات الخلطات والمعايير"); Pump(); Click("خلطة جديدة"); FillDlg(("كود الخلطة *", "RT-1"), ("الخامة 1", "طفلة")); Set(All<NumericUpDown>(Dlg).First(), 50); Set(All<NumericUpDown>(Dlg).ElementAt(1), 100); Click("حفظ", Dlg); C("خلطة 50%×100=50", Sel("RT-1") && Near(P.Cur!.D("cost"), 50));
            W.OpenScreen("التكاليف", "سجل بطاقات التكلفة المحفوظة"); Pump(); Click("بطاقة تصميم"); FillDlg(("كود التصميم *", "DZ-1"), ("أزرق (Gr/Mq)", 3), ("بيج (Gr/Mq)", 2), ("سعر كيلو الحبر (ج.م)", 500)); Click("حفظ", Dlg); C("حبر 5×500÷1000=2.5", Sel("DZ-1") && Near(P.Cur!.D("ink"), 2.5));
            W.OpenScreen("التكاليف", "لوحة حصر الإنتاج التام"); Pump(); Click("تسجيل حصر"); FillDlg(("خط الإنتاج", "خط 9"), ("التصميم", "DZ-1"), ("فرز أول (م²)", 900), ("فرز ثاني (م²)", 100)); Click("حفظ", Dlg); C("حصر 1000", Sel("خط 9") && Near(P.Cur!.D("total"), 1000)); Click("تعديل", null); Put("الخط", "خط 8", Dlg); Click("حفظ التعديل", Dlg); C("تعديل الحصر من الزرار", Sel("خط 8"), Say); Shot("cost_census");
        });
        // ---- معاينة على كل الشاشات اللي فيها صفوف
        int v = 0, vb = 0; foreach (var (cy, n) in W.AllScreens().ToList()) T("معاينة " + n, () => { W.OpenScreen(cy, n); foreach (var r in All<DateRange>()) r.All(); Pump(); var t = Host.Children.OfType<FinPage>().FirstOrDefault() is { Tables.Count: > 0 } p ? p.Active.T : Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Host).OfType<FilterTable>().FirstOrDefault(); if (t == null || t.VisibleRows.Count == 0) return; var b = All<Button>(W).FirstOrDefault(x => (string?)(x.Content as string) == "👁 معاينة" && x.IsEffectivelyVisible); if (b == null) return; t.Select(t.VisibleRows[0]); Pump(); Raise(b); v++; if (Dlg == null || !DText.Contains("سجل") && All<TextBlock>(Dlg).Count() < 4) { vb++; C("معاينة " + n, false, W.LastSay); } W.LastSay = ""; }); C($"المعاينة فتحت في {v} شاشة", v > 30 && vb == 0, $"{v}/{vb}");
        // ---- الصلاحيات
        T("صلاحية محدودة", () =>
        {
            using (var s = new Fin.Sess(true)) { s.Exec("UPDATE users SET is_admin=0,perms=@p,screen_perms=@s WHERE username=@u", ("p", "warehouses"), ("s", "مخزن المواد الخام|@أزرار"), ("u", "rep")); if (Environment.GetEnvironmentVariable("UI_DIRECT") != "1") s.Exec("UPDATE users SET pw_hash=@h,active=1 WHERE username=@u", ("h", Session.Hash("rep12345")), ("u", "rep")); s.Commit(); }
            Login("rep", "rep12345"); W.OpenScreen("المخازن", "مخزن المواد الخام"); Pump(); C("شايف مخزنه", Host.Children[0] is FinPage); C("مش شايف مخزن تاني", !W.FinTabs().Contains("مخزن الكرتون")); W.WhGo("raw", "سجل الرقابة والتدقيق"); All<DateRange>().First().All(); Pump(); C("التعديل والمسح مكانهم بس مقفولين", Has("🔒 تعديل") && Has("🔒 مسح")); P.Tables[0].T.Select(P.Tables[0].T.VisibleRows[0]); Pump(); Click("🔒 مسح"); C("بيقول له ليه", Say.Contains("مالكش صلاحية") && Dlg == null);
            W.OpenScreen("المبيعات المحلية", "دليل أصناف المبيعات"); Pump(); C("الأصناف مقفولة عليه", !Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Host).OfType<FilterTable>().Any()); W.OpenScreen("التكاليف", "سجل رقابة وتدقيق التكاليف"); Pump(); C("التكاليف مقفولة عليه", !Host.Children.OfType<FinPage>().Any());
        });
        Console.WriteLine($"\n{_ok} ناجح / {_bad} فاشل");
    }
}
