using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using VeneziaErp.Data;

namespace VeneziaErp;

/// <summary>اختبار شاشات المالية بالضغط الفعلي على الزراير (headless): --finui db outdir — القاعدة من /seed بالبايثون.</summary>
static partial class FinUiTests
{
    static MainWindow W = null!; static int _ok, _bad; static string _out = "";
    public static int PumpN = 6; public static bool Fast; static void Pump() { for (int i = 0; i < PumpN; i++) { Dispatcher.UIThread.RunJobs(); if (Fast) { W.UpdateLayout(); foreach (var o in W.OwnedWindows) o.UpdateLayout(); Dispatcher.UIThread.RunJobs(); } else AvaloniaHeadlessPlatform.ForceRenderTimerTick(); } }
    static void Wait(int ms) { using var c = new CancellationTokenSource(ms); Dispatcher.UIThread.MainLoop(c.Token); Pump(); }
    static void C(string m, bool ok, object? x = null) { Console.WriteLine((ok ? "✅ " : "❌ ") + m + (ok ? "" : $"   ← {x}")); if (ok) _ok++; else _bad++; }
    static void Shot(string n, TopLevel? t = null) { Pump(); (t ?? W).CaptureRenderedFrame()?.Save(Path.Combine(_out, n + ".png")); }
    static void Go(string s) { W.OpenScreen("المالية", s); Pump(); }
    static Panel Host => W.FindControl<Panel>("TableHost")!; static FinPage P => Host.Children.OfType<FinPage>().First();
    static Window? Dlg => W.OwnedWindows.LastOrDefault() is { } d ? d.OwnedWindows.LastOrDefault() ?? d : null;
    static IEnumerable<T> All<T>(ILogical? r = null) where T : class => (r ?? Host).GetLogicalDescendants().OfType<T>();
    static Button B(string t, ILogical? r = null, bool exact = false) => All<Button>(r).First(b => b.Content is string s && (exact ? s == t : s.Contains(t)) && b.IsEffectivelyVisible);
    static bool Has(string t) => All<Button>().Any(b => b.Content is string s && s.Contains(t)); static void Raise(Button b) { if (!b.IsEffectivelyEnabled) throw new Exception("الزرار مقفول: " + b.Content); b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(); }
    static void Click(string t, ILogical? r = null) { if (r == null && Host.Children.OfType<FinPage>().FirstOrDefault() is { } fp) { fp.Tools.IsVisible = true; Pump(); } Raise(B(t, r)); }
    static string Kp(int i) => ((TextBlock)((StackPanel)((DockPanel)((Border)P.Kpi.Children[i]).Child!).Children[1]).Children[0]).Text!.Replace("\u200E", ""); static double Kn(int i) => double.Parse(Kp(i));
    /// <summary>الحقل بالعنوان بتاعه (Fields).</summary>
    static Control F(string label, ILogical? r = null) => All<StackPanel>(r).First(s => s.Children.Count == 2 && s.Children[0] is TextBlock t && t.Text == label).Children[1] as Control ?? throw new Exception(label);
    static void Put(string label, object v, ILogical? r = null) { var c = F(label, r); if (!c.IsEffectivelyEnabled) throw new Exception("مقفول: " + label); Set(c, v); }
    static void Set(Control c, object v) { switch (c) { case TextBox t: t.Text = (string)v; break; case NumericUpDown n: n.Value = Convert.ToDecimal(v); break; case Ui.Combo k: k.Value = (string)v; k.Flush(); break; case ComboBox b: b.SelectedItem = v; if (!Equals(b.SelectedItem, v)) throw new Exception("مش في القايمة: " + v); break; case CalendarDatePicker d: d.SelectedDate = DateTime.Parse((string)v); break; default: throw new Exception(c.GetType().Name); } Pump(); }
    static Control Cell(int row, int col, ILogical? r = null) { var g = All<LinesGrid>(r).First(); var body = (StackPanel)((StackPanel)((Border)g.Children[0]).Child!).Children[1]; return (Control)((Grid)body.Children[row]).Children[col]; }
    static bool Sel(string text, int t = 0) { var tb = P.Tables[t].T; var c = tb.VisibleRows.FirstOrDefault(r => r.Any(x => x.Contains(text))); if (c == null) return false; tb.Select(c); Pump(); return true; }
    static int N(int t = 0) => P.Tables[t].T.VisibleRows.Count; static string Say { get { var s = W.LastSay; W.LastSay = ""; return s; } }
    static void PromptOk(string v) { var d = Dlg!; Set(All<TextBox>(d).First(), v); var b = All<Button>(d).First(x => x.Content is string s && !s.Contains("إلغاء")); Raise(b); }
    static void Yes() { var d = Dlg ?? throw new Exception("مفيش سؤال تأكيد"); Raise(All<Button>(d).First(x => x.Content is string s && !s.Contains("إلغاء") && !s.Contains("لا"))); } static string DText => string.Join(" ", All<TextBlock>(Dlg!).Select(t => t.Text));
    static string DocText => File.ReadAllText(W.LastDoc); static void Close() { while (Dlg is { } d) { d.Close(); Pump(); } }
    static void T(string name, Action a) { try { a(); } catch (Exception e) { C(name, false, e.Message + " " + e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("FinUiTests.cs:line") && !l.Contains(" T("))); } Close(); }

    static void Start(string db, string outDir)
    {
        _out = outDir; Directory.CreateDirectory(outDir); Db.SetDbPath(db); AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false /*F*/ }).WithInterFont().SetupWithoutStarting();
        W = new MainWindow { Width = int.Parse(Environment.GetEnvironmentVariable("UIW") ?? "1440"), Height = int.Parse(Environment.GetEnvironmentVariable("UIH") ?? "900") }; W.Show(); Pump();
    }
    public static void Run(string db, string outDir)
    {
Start(db, outDir); string no = "";
        T("الدخول", () => { Go("وارد الصندوق"); C("المالية مقفولة قبل الدخول", !Host.Children.OfType<FinPage>().Any() && Has("دخول")); Shot("login"); Put("اسم المستخدم", "admin"); Put("كلمة المرور", "xx"); Click("دخول"); C("باسورد غلط مرفوض", Session.Current == null && All<TextBlock>().Any(t => t.Text == "اسم المستخدم أو كلمة المرور غير صحيحة")); Put("كلمة المرور", "admin1"); Click("دخول"); C("دخول بيوزر البايثون", Session.Name == "admin"); });
        foreach (var n in W.FinNames()) T("فتح " + n, () => { Go(n); foreach (var r in All<DateRange>()) r.All(); Pump(); C("فتح: " + n, Host.Children[0] is FinPage && P.Tables.All(t => t.T.VisibleRows.All(r => r.Length >= t.Cols.Length)), (Host.Children[0] as TextBlock)?.Text); Shot($"{Array.IndexOf(W.FinNames(), n) + 1:00}"); if (P.Tables.Count == 0) return; var tb = P.Tables[0].T; var w = tb.GetVisualDescendants().OfType<ListBoxItem>().Select(i => string.Join(",", i.GetVisualDescendants().OfType<StackPanel>().First().Children.Select(c => c.Bounds.Width))).Distinct().ToList(); C("  أعمدة الصفوف متساوية", w.Count <= 1, string.Join(" | ", w)); });
        int sc = 0; foreach (var (cy, n) in W.AllScreens().Where(x => x.Cycle != "المالية").ToList()) T("عرض " + n, () =>
        {
            W.OpenScreen(cy, n); Pump(); sc++; Shot($"x{sc:00}"); var t = Host.GetVisualDescendants().OfType<FilterTable>().FirstOrDefault(); if (t == null) { C($"شاشة {cy}/{n}", Host.Children.Count > 0); return; }
            C($"عرض: {cy}/{n}", cy == MainWindow.HomeCycle || t.Bounds.Height >= 200 && Host.Children[0] is FinPage || t.Bounds.Height >= 200 && t.Bounds.Width <= W.Bounds.Width && t.TranslatePoint(new Point(0, t.Bounds.Height), W)?.Y <= Math.Max(W.Bounds.Height, 560) + 1, $"{t.Bounds}");
        });
        foreach (var ch in new[] { "local", "export" }) T("تصريح " + ch, () => { var f = new PermitForm(ch) { Width = 1000, Height = 600 }; f.Show(); Pump(); Shot("permit_" + ch, f); var sv = f.GetVisualDescendants().OfType<ScrollViewer>().First(); C("نافذة التصريح بسكرول على شاشة صغيرة " + ch, sv.Extent.Width > sv.Viewport.Width + 1 || sv.Extent.Height > sv.Viewport.Height + 1, sv.Extent + " " + sv.Viewport); f.Close(); });
        T("إضافة صنف", () => C("صنف جديد من السي شارب", Db.SaveItem(new Db.ItemFull { Code = "ZZ1", Name = "صنف تجربة", Active = true }) == null));
        T("وارد", () =>
        {
            Go("وارد الصندوق"); double bal = Kn(2); C("التوجيه مقفول ومتملّي للعملاء", !F("ت ح رئيسي").IsEnabled && All<Ui.Combo>().Any(c => c.Value == "حساب العملاء")); Put("المبلغ", 1000); Put("اسم العميل", Fin.Customers().First(c => c.Name == "حسين رمضان").Label); Put("رقم العميل / الرقم القومي", "R55"); Click("💾 حفظ"); string s = Say; C("وارد عميل: " + s, s.Contains("اتسجّل الوارد RC"));
            var rb = All<RadioButton>().First(r => (string?)r.Content == "حسابات أخرى"); rb.IsChecked = true; Pump(); C("حسابات أخرى تفتح التوجيه واسم اللي بيدفع", F("ت ح رئيسي").IsEnabled && F("اسم العميل").IsEnabled); Raise(All<Button>(F("ت ح رئيسي")).Last()); PromptOk("إيراد تجربة"); C("➕ حساب جديد اتضاف واتحط", All<Ui.Combo>(F("ت ح رئيسي")).First().Value == "إيراد تجربة" && Db.AccountTree().Any(a => a.Name == "إيراد تجربة"));
            Put("المبلغ", 250); Click("💾 حفظ"); s = Say; C("وارد أخرى: " + s, s.Contains("CM")); C("الخزنة زادت 1250", Math.Abs(Kn(2) - bal - 1250) < .01, bal + " → " + Kp(2)); Click("💾 حفظ"); C("من غير مبلغ مرفوض", Say == "اكتب المبلغ"); Sel("RC"); Click("طباعة الإيصال"); C("إيصال أصل + صورة + تفقيط", DocText.Contains("نسخة: أصل") && DocText.Contains("نسخة: صورة") && DocText.Contains("فقط"));
        });
        T("صادر", () =>
        {
            Go("صادر الصندوق"); double bal = Kn(2); Put("اسم المستفيد", "ورشة الأمل"); Set(Cell(0, 0), "إصلاح"); Set(Cell(0, 1), 2000); Set(Cell(0, 2), "تأمين"); Set(Cell(0, 3), 150.5); Set(Cell(0, 4), "صيانة وإصلاحات"); Set(Cell(0, 5), "خط 1"); C("الصافي حي", All<TextBlock>().Any(t => t.Text?.Contains("الصافي: 1,849.50") == true)); Click("حفظ السند"); C("سؤال التأكيد بالمبلغ", DText.Contains("ورشة الأمل") && DText.Contains("1,849.50")); Yes(); string s = Say; no = Regex.Match(s, @"EX-\d+").Value; C("سند: " + s, no != "");
            Sel(no); Click("طباعة السند"); s = Say; C("طباعة غير المعتمد ممنوعة", s.Contains("مش معتمد"), s); Click("اعتماد السند"); Yes(); s = Say; C("اعتماد: " + s, s.Contains("اتعتمد")); C("الخزنة نقصت 1,849.50", Math.Abs(bal - Kn(2) - 1849.5) < .01, Kp(2)); Sel(no); Click("طباعة السند"); C("إذن الصرف متفقّط", DocText.Contains("إذن صرف نقدية") && DocText.Contains("فقط ألف"));
            Sel(no); Click("حذف السند"); PromptOk("تجربة"); C("اتحذف من القايمة", !Sel(no)); Click("المحذوفات"); C("ظاهر في المحذوفات", DlgPage.Tables[0].T.VisibleRows.Any(r => r.Contains(no) && r.Contains("تجربة"))); Shot("d_deleted", Dlg); DlgPage.Tables[0].T.Select(DlgPage.Tables[0].T.VisibleRows.First(r => r.Contains(no))); Click("استرجاع المحدد", Dlg); Close(); C("استرجاع", Sel(no));
        });
        T("توجيهات", () => { Go("توجيهات صادر الصندوق"); Sel(no); Click("توجيه السند"); C("السطور محمّلة", ((Ui.Combo)Cell(0, 0, Dlg)).Value == "صيانة وإصلاحات" && ((NumericUpDown)Cell(0, 2, Dlg)).Value == 2000); Click("سطر توجيه", Dlg); Set(Cell(1, 0, Dlg), "نثريات"); Set(Cell(1, 2, Dlg), 10); Shot("d_route", Dlg); Click("حفظ التوجيه", Dlg); C("التوجيه اتحفظ (+1 بند)", P.Tables[0].T.VisibleRows.Any(r => r.Contains(no) && r.Any(x => x.Contains("(+1 بند)")))); });
        T("موافقة", () => { Go("الموافقة على تصاريح الصرف"); Sel(no); Click("إلغاء الاعتماد"); C("إلغاء الاعتماد", Say == "اتلغى الاعتماد."); int all = N(); var c = All<CheckBox>().First(x => (string?)x.Content == "بانتظار الاعتماد فقط"); c.IsChecked = true; Pump(); C("فلتر بانتظار الاعتماد", N() < all && P.Tables[0].T.VisibleRows.All(r => r.Contains("بانتظار الاعتماد"))); });
        T("تدقيق", () => { Go("الرقابة والتدقيق"); int n0 = N(); var c = All<ComboBox>().First(); c.SelectedIndex = 1; Pump(); C("فلتر نوع الحركة", N() > 0 && N() < n0); c.SelectedIndex = 0; P.Q!.Text = no; Wait(450); C("بحث مباشر في السجل", N() > 0 && P.Tables[0].T.VisibleRows.All(r => r.Any(x => x.Contains(no))), N()); });
        T("مسح صنف", () => { var id = Db.AllItems().First(i => i.Code == "ZZ1").Id; C("مسح صنف من غير حركات", Db.DeleteItems(new[] { id }) == (1, 0)); });
        T("شجرة", () =>
        {
            Go("شجرة التوجيه الحسابي"); Click("＋ حساب رئيسي"); PromptOk("اختبار رئيسي"); var tv = All<TreeView>().First(); void S(string n) { tv.SelectedItem = tv.Items.OfType<TreeViewItem>().SelectMany(i => i.Items.OfType<TreeViewItem>().Prepend(i)).First(i => ((TextBlock)i.Header!).Text!.Contains(n)); Pump(); } S("اختبار رئيسي"); Click("＋ حساب فرعي"); PromptOk("فرع١"); S("فرع١"); Click("إعادة تسمية"); PromptOk("فرع٢"); S("فرع٢"); Click("تفعيل/إيقاف"); var a = Db.AccountTree().First(x => x.Name == "اختبار رئيسي"); C("فرعي + تسمية + إيقاف", a.Subs.Count == 1 && a.Subs[0].Name == "فرع٢" && !a.Subs[0].Active); S("اختبار رئيسي"); Click("🗑 حذف"); Yes(); C("حذف رئيسي بفروعه", Db.AccountTree().All(x => x.Name != "اختبار رئيسي"));
        });
        T("قيود", () => { Go("قيود اليومية"); Put("البيان", "رأس مال إضافي"); Set(Cell(0, 0), "البنك"); Set(Cell(0, 2), 700); Set(Cell(1, 0), "رأس المال"); Set(Cell(1, 3), 600); Click("حفظ القيد"); string s = Say; C("غير متوازن مرفوض والداتا موجودة", !s.Contains("اتسجّل") && ((NumericUpDown)Cell(1, 3)).Value == 600, s); Set(Cell(1, 3), 700); Click("حفظ القيد"); s = Say; C("قيد: " + s, s.Contains("اتسجّل القيد")); Go("ميزان المراجعة"); C("ميزان متوازن", Kp(2) == "متوازن ✓"); Go("الأستاذ العام"); ((Ui.Combo)All<Ui.Combo>().First()).Value = "رأس المال"; Wait(600); C("أستاذ رأس المال", Kp(2) == "-50,700.00", Kp(2)); });
        T("تصنيف", () => { Go("المركز المالي"); Click("مراجعة تصنيف"); var sp = All<StackPanel>(Dlg).First(x => x.Children.Count == 2 && x.Children[0] is TextBlock t && t.Text!.StartsWith("حساب شخصي")); ((ComboBox)sp.Children[1]).SelectedItem = "أصل"; Shot("d_class", Dlg); Click("حفظ التصنيف", Dlg); C("التصنيف اتحفظ", Fin.AccountsWithClass().First(a => a.Account == "حساب شخصي") is { Class: "أصل", Custom: true } && Fin.AccountsWithClass().Count(a => a.Custom) == 1); });
        T("أصول", () => { Go("الأصول الثابتة والإهلاك"); Click("أصل جديد"); Put("اسم الأصل", "فرن", Dlg); Put("تكلفة الشراء", 120000, Dlg); Put("العمر الإنتاجي (سنة)", 10, Dlg); C("معاينة الإهلاك", DText.Contains("1,000.00")); Click("حفظ", Dlg); Sel("فرن"); Click("استبعاد المحدد"); PromptOk("بيع"); C("استبعاد أصل", !Sel("فرن"), Say); });
        T("خزنة", () => { Go("يومية حركة الخزينة"); Click("إيداع/إضافة"); Put("البيان / السبب", "عهدة راجعة", Dlg); Click("سطر توجيه", Dlg); Set(Cell(0, 0, Dlg), "مدينون"); Set(Cell(0, 2, Dlg), 400); C("المبلغ يتقفل ويساوي السطور", !F("المبلغ", Dlg).IsEnabled && ((NumericUpDown)F("المبلغ", Dlg)).Value == 400); Shot("d_cash", Dlg); Click("حفظ", Dlg); string s = Say; C("إيداع: " + s, s.Contains("CM")); Click("سحب/إيداع بنك"); Put("المبلغ", 75, Dlg); Click("حفظ", Dlg); C("سحب من غير سبب مرفوض", Dlg is Form { Error: not "" }); Put("البيان / السبب", "نثرية", Dlg); Click("حفظ", Dlg); s = Say; C("سحب: " + s, s.Contains("CM")); Sel("نثرية"); Click("إيصال احترافي"); C("الإيصال للوارد بس", Say.Contains("وارد")); Sel("عهدة راجعة"); Click("إيصال احترافي"); C("إيصال احترافي", DocText.Contains("أربعمائة")); Click("طباعة الكشف"); C("طباعة الكشف", DocText.Contains("نثرية") && DocText.Contains("كشف الخزنة")); });
        T("شيكات", () =>
        {
            Go("وارد الشيكات (أوراق القبض)"); int n0 = N(); Click("شيك وارد"); C("الاستحقاق والبنك مفتوحين للشيك", F("استحقاق الشيك", Dlg).IsEnabled && F("البنك", Dlg).IsEnabled); Put("العميل", "102", Dlg); C("رصيد العميل ظاهر", DText.Contains("عليه") || DText.Contains("ليه رصيد")); Put("المبلغ", 333, Dlg); Put("رقم المرجع", "C-5", Dlg); Shot("d_pay", Dlg); Click("حفظ", Dlg); string s = Say; C("شيك: " + s, s.Contains("RC") && N() == n0 + 1); Close();
            Sel("7,000.00"); Click("✓ تحصّل"); Yes(); C("اتحصّل", Say.Contains("اتحصّل")); Sel("333.00"); Click("✗ ارتد"); PromptOk("رصيد غير كافي"); All<ComboBox>().First().SelectedItem = "مرتدة"; Pump(); C("فلتر المرتدة", N() == 1 && Sel("333.00"));
        });
        T("بنوك", () => { Go("الإيداعات البنكية (خزنة ← بنك)"); double b0 = Kn(0); Click("إيداع (خزنة"); Put("البنك", "بنك مصر", Dlg); Put("المبلغ", 100, Dlg); Click("حفظ", Dlg); string s = Say; C("إيداع بنكي: " + s, s.Contains("BK-") && Kn(0) == b0 + 100, Kp(0)); Go("المقبوضات البنكية"); Sel("40,000.00"); Click("إيصال احترافي"); C("إيصال بنكي", DocText.Contains("أربعون ألف") && DocText.Contains("صورة")); });
        T("كشوف", () => { Go("حسابات العملاء وكشف الحركات"); Sel("حسين رمضان"); P.Tables[0].T.RowButtons![0].Run(P.Tables[0].T.SelectedRow!); Pump(); C("كشف من الأرصدة", DText.Contains("الرصيد النهائي")); Shot("d_stmt", Dlg); Close(); Go("كشف حساب العملاء"); Set(All<Ui.Combo>().First(), Fin.Customers().First(c => c.Name.Contains("النور")).Label); Pump(); C("كشف عميل", N() > 0 && All<TextBlock>().Any(t => t.Text?.StartsWith("الرصيد النهائي: ") == true)); Go("كشف حساب الموردين"); Set(All<Ui.Combo>().First(), "مناجم سيناء"); Pump(); foreach (var r in All<DateRange>()) r.All(); Pump(); C("كشف مورد", Sel("PU-")); });
        T("مسحوبات", () => { Go("حساب مسحوبات العملاء"); foreach (var r in All<DateRange>()) r.All(); Pump(); int a = N(); var cb = All<ComboBox>().First(); cb.SelectedIndex = 1; Pump(); C("كل الفواتير أكتر من الآجل", N() > a && N(1) > 0); All<TabControl>().First().SelectedIndex = 1; Pump(); Shot("w_items"); });
        T("موردين", () => { Go("سجل الموردين الموحّد"); Click("إضافة مورد"); Put("اسم المورد الرسمي", "مورد شارب", Dlg); Put("رصيد افتتاحي (علينا)", -250, Dlg); Shot("d_sup", Dlg); Click("حفظ", Dlg); C("مورد جديد برصيد سالب", Sel("مورد شارب") && P.Cur!.D("opening") == -250); Click("تعديل"); C("التعديل متملّي", ((TextBox)F("اسم المورد الرسمي", Dlg)).Text == "مورد شارب"); Put("المحافظة", "الجيزة", Dlg); Click("حفظ", Dlg); C("التعديل اتحفظ", Sel("الجيزة")); All<ComboBox>().First().SelectedItem = "زيوت"; Pump(); C("فلتر التصنيف", N() > 0 && P.Tables[0].T.VisibleRows.All(r => r.Contains("زيوت"))); Go("دليل وحسابات الموردين"); Sel("المتحدة"); Click("دفعة لمورد"); Put("المبلغ", 500, Dlg); Click("حفظ", Dlg); string s = Say; C(s, s.Contains("SP-")); });
        T("مشتريات", () =>
        {
            Go("مشتريات الزيوت والمحروقات"); Click("إذن إضافة جديد"); C("توريدات بنسبة 1% من الأول", ((NumericUpDown)F("خصم أ.ت.ص (نموذج 41) %", Dlg)).Value == 1); Put("المورد", "مورد إيجار", Dlg); Put("طبيعة التعامل", "إيجار معدات", Dlg); Put("خصم أ.ت.ص (نموذج 41) %", 4, Dlg); Set(Cell(0, 1, Dlg), "إيجار"); Set(Cell(0, 3, Dlg), 1000); Click("حفظ الإذن", Dlg); Click("إذن إضافة جديد"); Put("طبيعة التعامل", "إيجار معدات", Dlg);
            C("النوع الجديد اتحفظ بنسبته", Fin.AllDealRates().Any(r => r.Key == "إيجار معدات" && r.Value == 4) && ((NumericUpDown)F("خصم أ.ت.ص (نموذج 41) %", Dlg)).Value == 4); Close(); 
            Go("مشتريات المواد الخام"); int n0 = N(); Click("إذن إضافة جديد"); Put("المورد", "مورد جديد خالص", Dlg); Put("طبيعة التعامل", "خدمات", Dlg); C("النسبة اتغيّرت مع طبيعة التعامل", ((NumericUpDown)F("خصم أ.ت.ص (نموذج 41) %", Dlg)).Value == 3); Click("اختر صنف", Dlg); var pk = Dlg as Picker; C("F2: أصناف المخزن", pk != null); All<CheckBox>(pk).First(c => ((string)c.Content!).StartsWith("RM-1 ")).IsChecked = true; Click("موافق", pk); C("الكود اتحط في السطر", ((TextBox)Cell(0, 0, Dlg)).Text == "RM-1"); Set(Cell(0, 2, Dlg), 10); Set(Cell(0, 3, Dlg), 100); Click("➕ سطر", Dlg); Set(Cell(1, 1, Dlg), "نقل"); Set(Cell(1, 3, Dlg), 50); C("الصافي = 1,165.50", DText.Contains("صافي 1,165.50"), DText); Shot("d_purch", Dlg); Click("حفظ الإذن", Dlg); string s = Say; C(s, s.Contains("PU-") && N() == n0 + 1);
            Sel("مورد جديد خالص"); Click("إلغاء فاتورة"); PromptOk("غلط"); C("اتلغت", P.Tables[0].T.VisibleRows.Any(r => r.Contains("مورد جديد خالص") && r.Contains("ملغاة"))); Go("إقرار الخصم (نموذج 41)"); Click("طباعة نموذج 41"); C("طباعة 41", DocText.Contains("مصلحة الضرائب المصرية") && DocText.Contains("متحدة"));
        });
        T("المحذوفات", () =>
        {
            W.OpenScreen("الإدارة", "المحذوفات"); Pump(); int n = N(); C("السلة فيها اللي اتلغى", n >= 3 && Kn(0) == n, n); Sel("صنف تجربة"); Click("معاينة"); C("معاينة السجل", DText.Contains("صنف تجربة")); Shot("d_trash", Dlg); Close(); Shot("trash"); Click("♻ استرجاع"); Yes(); string s = Say; C(s, s.Contains("رجع ✓") && N() == n - 1); Sel("شيك"); double b = Fin.Checks(new[] { "due" }[0]).Count; Click("♻ استرجاع"); Yes(); C("الشيك المرتد رجع تحت التحصيل", Say.Contains("تحت التحصيل") && Fin.Checks("due").Count == b + 1);
            foreach (var m in new[] { "مسح", "إلغاء", "إيقاف" }) { All<ComboBox>().Skip(1).First().SelectedItem = m; Pump(); C("فلتر " + m, P.Tables[0].T.VisibleRows.All(r => r[3] == m)); }
        });
        T("أدوات", () => { Go("ميزان المراجعة"); Click("بحث (F2)"); var pk = (Picker)Dlg!; Set(All<TextBox>(pk).First(), "الخزنة"); All<CheckBox>(pk).Skip(1).First().IsChecked = true; Click("موافق", pk); C("F2 يعلّم ويحدّد الصف", P.Active.T.CheckedRows.Count == 1 && P.Cur != null); Click("تحديد الكل"); C("تحديد الكل", P.Active.T.CheckedRows.Count == N()); W.KeyPressQwerty(PhysicalKey.F2, RawInputModifiers.None); Pump(); C("زرار F2 من الكيبورد", Dlg is Picker); Close(); });
        T("تواريخ", () => { Go("وارد الصندوق"); var r = All<DateRange>().First(); Raise(B("أمس", null, true)); C("أمس", r.D1 == Fin.Today.AddDays(-1) && r.D2 == r.D1); Click("السابق"); C("السابق", r.D1 == Fin.Today.AddDays(-2)); Click("التالي"); C("التالي", r.D1 == Fin.Today.AddDays(-1)); Click("أول أمس"); C("أول أمس", r.D2 == Fin.Today.AddDays(-2)); });
        T("صلاحيات", () =>
        {
            Go("ميزان المراجعة"); Raise(W.GetLogicalDescendants().OfType<Button>().First(b => b.Content is string s && s.Contains("خروج"))); Yes(); C("خروج يقفل المالية", Has("دخول") && Session.Current == null); Put("اسم المستخدم", "rep"); Put("كلمة المرور", "rep123"); Click("دخول"); C("مستخدم «تقارير»: شاشات أقل", W.FinNames().Length is > 5 and < 32, W.FinNames().Length); Go("صادر الصندوق"); C("مفيش نموذج صرف ولا اعتماد", !Has("حفظ السند") && !Has("اعتماد السند") && !Has("حذف السند")); Go("الموافقة على تصاريح الصرف"); C("شاشة الموافقة ممنوعة", Host.Children[0] is TextBlock t && t.Text!.Contains("صلاحية")); Go("وارد الشيكات (أوراق القبض)"); C("مفيش تحصّل/ارتد/شيك جديد", !Has("تحصّل") && !Has("شيك وارد")); string e = ""; try { Fin.CanImport(); } catch (FinError x) { e = x.Message; } C("الاستيراد محتاج صلاحية", e.Contains("صلاحية"));
        });
        Console.WriteLine($"\n{_ok} ناجح / {_bad} فاشل");
    }
    static FinPage DlgPage => All<FinPage>(Dlg).First();
}
