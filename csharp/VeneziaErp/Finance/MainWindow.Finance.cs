using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using VeneziaErp.Data;
using VeneziaErp.Logic;

namespace VeneziaErp;

/// <summary>شاشات الإدارة المالية والحسابات (32 شاشة) — نقل finance_pages / cashin_page / cashout_page / finance_control / finance_ledger / finance_statements / finance_journal / finance_assets / sales_account_page / purchases_pages.</summary>
public partial class MainWindow
{
    const string Green = "#166534", Red = "#DC2626", Amber = "#D97706", Primary = "#1D4ED8", Purple = "#7C3AED", InkC = "#0F172A", Teal = "#0F766E", Navy = "#1E3A8A";
    public const string AdminCycle = "الإدارة", FinCycle = "المالية", FinSub = "يومية المشتريات والموردين";
    static readonly Dictionary<string, string> PurTitles = new() { ["خام"] = "المواد الخام", ["قطع غيار"] = "قطع الغيار", ["زيوت"] = "الزيوت والمحروقات", ["تعبئة"] = "التعبئة والتغليف", ["صيانة"] = "الصيانة والإصلاح", ["كتابة وطباعة"] = "الكتابة والطباعة" };

    /// <summary>(الشاشة، الصلاحيات اللي تفتحها، البناء) بترتيب قايمة البايثون.</summary>
    List<(string Name, string[] Perms, Func<Control> Build)> FinScreens() => new()
    {
        ("شجرة التوجيه الحسابي", new[] { "cashbox", "expenses", "settings" }, FinTree), ("وارد الصندوق", new[] { "collections", "collections_cancel", "reports" }, FinCashIn), ("صادر الصندوق", new[] { "expenses", "reports" }, FinCashOut),
        ("توجيهات صادر الصندوق", new[] { "expenses", "reports" }, FinRouting), ("الموافقة على تصاريح الصرف", new[] { "expense_approve" }, FinApprove), ("الرقابة والتدقيق", new[] { "cashbox", "expenses", "reports" }, FinAudit),
        ("الأستاذ العام", new[] { "cashbox", "expenses", "reports" }, FinLedger), ("ميزان المراجعة", new[] { "cashbox", "expenses", "reports" }, FinTrial), ("قائمة الدخل", new[] { "reports" }, () => FinStatementPage(true)), ("المركز المالي", new[] { "reports" }, () => FinStatementPage(false)),
        ("الأصول الثابتة والإهلاك", new[] { "cashbox", "expenses", "reports" }, FinAssets), ("قيود اليومية", new[] { "cashbox", "expenses" }, FinJournal), ("يومية حركة الخزينة", new[] { "cashbox", "reports" }, FinCashbox),
        ("وارد الشيكات (أوراق القبض)", new[] { "checks", "collections", "reports" }, FinChecks), ("المقبوضات البنكية", new[] { "collections", "reports" }, () => FinMoney(true)), ("الإيداعات البنكية (خزنة ← بنك)", new[] { "finance", "collections", "reports" }, FinBankDeposits),
        ("حسابات العملاء وكشف الحركات", new[] { "collections", "reports" }, FinCustBalances), ("كشف حساب العملاء", new[] { "collections", "reports", "inv_view" }, FinCustStatement), ("كشف حساب الموردين", new[] { "purchases", "reports" }, FinSupStatement),
        ("حساب المبيعات", new[] { "reports", "inv_view" }, FinSalesAccount), ("حساب مسحوبات العملاء", new[] { "collections", "reports" }, FinWithdrawals), ("وارد الصندوق - عملاء آجل", new[] { "cashbox", "collections", "reports" }, () => FinMoney(false)),
        ("سجل الموردين الموحّد", new[] { "reports", "settings" }, () => FinSuppliers(false)), ("دليل وحسابات الموردين", new[] { "reports", "settings" }, () => FinSuppliers(true)),
        ("مشتريات المواد الخام", new[] { "reports", "settings" }, () => FinPurchases("خام")), ("مشتريات قطع الغيار", new[] { "reports", "settings" }, () => FinPurchases("قطع غيار")), ("مشتريات الزيوت والمحروقات", new[] { "reports", "settings" }, () => FinPurchases("زيوت")),
        ("مشتريات التعبئة والتغليف", new[] { "reports", "settings" }, () => FinPurchases("تعبئة")), ("مشتريات الصيانة والإصلاح", new[] { "reports", "settings" }, () => FinPurchases("صيانة")), ("مشتريات الكتابة والطباعة", new[] { "reports", "settings" }, () => FinPurchases("كتابة وطباعة")),
        ("اليومية الشهرية للمشتريات", new[] { "reports", "settings" }, FinMonthly), ("إقرار الخصم (نموذج 41)", new[] { "reports", "settings" }, FinForm41),
        ("تكلفة وربحية الأصناف", new[] { "reports" }, FinCostProfit),
    };
    // ======================= تكلفة وربحية الأصناف (نقل ItemCostProfitPage من البايثون — للعرض فقط) =======================
    Control FinCostProfit()
    {
        FinPage p = null!;
        p = new FinPage(this, "تكلفة وربحية الأصناف", "لكل صنف: التكلفة والسعر وهامش الربح، والرصيد الحالي وقيمته بالتكلفة والبيع والربح المتوقع", Purple, "تكلفة وربحية", Ref(() => p)).Search("بحث بالكود / الاسم…").FilterRow().View(p_Print(() => p));
        p.NoRec = true; static FinPage.Col K(string t, double w, string k) => FinPage.F(t, w, r => r.B("known") ? Ui.Money(r.D(k)) : "—", "m");
        var b = p.Table(new[]
        {
            FinPage.S("الكود", 115, "code", "b"), FinPage.S("الاسم", 250, "name"), FinPage.S("المقاس", 85, "size"), FinPage.S("الفرز", 70, "sorting"),
            K("التكلفة/م", 95, "cost"), FinPage.M("السعر/م", 95, "price"), K("ربح/م", 90, "profit"),
            FinPage.F("الهامش %", 80, r => r.B("known") ? $"{r.D("margin"):N1}%" : "—", "m"),
            FinPage.Q3("الرصيد (م²)", 105, "qty"), K("قيمة بالتكلفة", 120, "stock_cost"), FinPage.M("قيمة بالبيع", 120, "stock_sale"), K("الربح المتوقع", 120, "stock_profit")
        });
        p.Reload = () =>
        {
            var r = Fin.ItemCostProfit(p.Query); p.Fill(b, r);
            double tc = r.Sum(x => x.D("stock_cost")), ts = r.Sum(x => x.D("stock_sale")), tp = r.Sum(x => x.D("stock_profit"));
            double ks = r.Where(x => x.B("known")).Sum(x => x.D("stock_sale")), avg = ks != 0 ? tp / ks * 100 : 0; int nk = r.Count(x => !x.B("known")); p.Sum.Text = nk > 0 ? $"{nk:N0} صنف من غير تكلفة — مش داخلين في الربح" : "";
            Ui.Kpis(p.Kpi, ("عدد الأصناف", $"{r.Count:N0}", Purple), ("قيمة المخزون بالتكلفة", Ui.Money(tc) + " ج.م", Red), ("قيمته بالبيع", Ui.Money(ts) + " ج.م", Green), ("الربح المتوقع / الهامش", $"{Ui.Money(tp)} ({avg:N0}%)", Primary));
        };
        p.Reload(); return p;
    }
    static bool IsFin(string cycle) => cycle is HomeCycle or FinCycle or AdminCycle or WhCycle or CostCycle or HrCycle or ItCycle or ClinicCycle or GateCycle or TaxCycle || IsSale(cycle);      // الأقسام اللي بتشتغل بدخول وصلاحيات
    public string[] FinNames() => FinScreens().Where(s => Session.CanSee(s.Name, s.Perms)).Select(s => s.Name).ToArray();
    List<(string Name, string[] Perms, Func<Control> Build)> Rich() => HomeScreens().Concat(SaleScreens()).Concat(FinScreens()).Concat(AdminScreens()).Concat(WhScreens()).Concat(CostScreens()).Concat(HrScreens()).Concat(ItScreens()).Concat(ClinicScreens()).Concat(GateScreens()).Concat(TaxScreens()).ToList();
    bool FinVisible(string name) => Rich().FirstOrDefault(x => x.Name == name) is { Name: not null } s && (Always.Contains(name) && Session.Current != null || Session.CanSee(name, s.Perms));

    /// <summary>محتوى دورة المالية: دخول المستخدم الأول (الصلاحيات والسجل محتاجين يوزر حقيقي) وبعدها الشاشة.</summary>
    Control BuildFinance(string name)
    {
        if (Session.Current == null) return FinLogin();
        var s = Rich().FirstOrDefault(x => x.Name == name);
        if (s.Name == null || !Always.Contains(name) && !Session.CanSee(name, s.Perms)) return Ui.Text("🔒 مالكش صلاحية تفتح الشاشة دي — كلّم مدير النظام.", 16, "#92400E", true);
        try { var c = s.Build(); if (c is FinPage p) AttachRec(p, name); return c; } catch (Exception e) { return Ui.Text("تعذّر تحميل الشاشة: " + e.Message, 14, "#B91C1C", true); }
    }
    /// <summary>قبل الدخول: مفيش شريط أقسام ولا زرار اتصال — الاتصال بيفتح لوحده لو السيرفر مش متوصل، أو F9 (طلب المستخدم 31-12-2026).</summary>
    void Bare(bool on)
    {
        foreach (var n in new Control?[] { this.FindControl<WrapPanel>("TopBar"), this.FindControl<ScrollViewer>("TabScroll") }) if (n != null) n.IsVisible = !on; this.FindControl<Panel>("TableHost")!.Margin = on ? new Thickness(0) : new Thickness(14, 8, 14, 10); if (_mark != null) _mark.IsVisible = !on; if (_clock != null) _clock.IsVisible = !on;
        // شريط الأقسام: اللي مسموح لليوزر بس
        foreach (var b in this.FindControl<WrapPanel>("CycleBar")!.Children.OfType<Button>()) b.IsVisible = Session.Current == null || CycleOpen((string)b.Content!);
    }
    bool CycleOpen(string c) => !IsFin(c) || _cycles.TryGetValue(c, out var s) && s.Any(x => FinVisible(x.Name));
    /// <summary>خلفية الدخول: فحمي ← تركوازي وحرف V كبير بالأبيض والدهبي (نفس الشعار)، والكارت في النص.</summary>
    static Control LoginArt(Control card)
    {
        Avalonia.Controls.Shapes.Path P(string d, IBrush c, double o) => new() { Data = Geometry.Parse(d), Fill = c, Opacity = o }; Canvas V(double a, double b) => new() { Width = 176, Height = 160, Children = { P("M8,8 H52 L88,104 V152 H68 Z", Brushes.White, a), P("M168,8 H124 L88,104 V152 H108 Z", Ui.C("#F2B84B"), b) } };
        var bg = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative), GradientStops = { new GradientStop(Color.Parse("#16202B"), 0), new GradientStop(Color.Parse("#17454D"), .55), new GradientStop(Color.Parse("#0E9488"), 1) } };
        var big = new Viewbox { Stretch = Stretch.Uniform, Margin = new Thickness(30), FlowDirection = FlowDirection.LeftToRight, IsHitTestVisible = false, Child = V(.16, .30) };
        var tile = new Border { Width = 74, Height = 74, CornerRadius = new CornerRadius(18), BorderBrush = Ui.C("#55FFFFFF"), BorderThickness = new Thickness(1.5), Background = Ui.C("#22FFFFFF"), HorizontalAlignment = HorizontalAlignment.Center, FlowDirection = FlowDirection.LeftToRight, Child = new Viewbox { Margin = new Thickness(13), Child = V(1, 1) } };
        var ar = Ui.Text("سيراميكا فينيسيا", 27, "#FFFFFF", true); var en = Ui.Text("CERAMICA VENEZIA", 13, "#F2B84B", true); en.LetterSpacing = 4; foreach (var x in new[] { ar, en }) x.HorizontalAlignment = HorizontalAlignment.Center; en.Margin = new Thickness(0, 0, 0, 12);
        return new Panel { Background = bg, Children = { big, new StackPanel { Spacing = 6, Margin = new Thickness(0, 14), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Children = { tile, ar, en, card } } } };
    }
    /// <summary>«نسيت كلمة المرور؟»: مفتاح الطوارئ اللي على الورقة + اسم المدير + كلمة جديدة.</summary>
    async Task Recover(TextBox user, TextBox pass)
    {
        var f = new Fields(1); f.Text("k", "مفتاح الطوارئ *"); f.Text("u", "اسم المستخدم (المدير) *", user.Text ?? ""); f.Text("p", "كلمة المرور الجديدة *", pass: true); f.Text("q", "تأكيد كلمة المرور *", pass: true); var k = (TextBox)f.Ctl["k"]; k.Watermark = "XXXXX-XXXXX-XXXXX-XXXXX"; k.FlowDirection = FlowDirection.LeftToRight; k.TextAlignment = TextAlignment.Center; string P(string n) => ((TextBox)f.Ctl[n]).Text ?? "";
        var d = new Form("مفتاح الطوارئ — رجوع كلمة مرور المدير", 480, "تغيير كلمة المرور", () => { if (P("p") != P("q")) throw new FinError("كلمتين المرور مش زي بعض"); Data.Fin.Adm.RecoveryReset(P("k"), P("u"), P("p")); return Task.CompletedTask; });
        d.Body.Children.Add(Ui.Hint("اكتب المفتاح اللي على الورقة. بيشتغل مرة واحدة — بعدها اعمل مفتاح جديد من «المستخدمين والصلاحيات».")); d.Body.Children.Add(f); if (!await ShowForm(d)) return;
        user.Text = P("u").Trim(); pass.Text = ""; pass.Focus(); Say("اتغيّرت كلمة المرور ✓ — ادخل بالجديدة، واعمل مفتاح طوارئ جديد واكتبه على ورقة");
    }
    /// <summary>الأسماء اللي دخلت من الجهاز ده: آخر واحد مكتوب والمؤشر على كلمة المرور، و▾ يفتح الباقي (✕ يمسح الاسم من القايمة).</summary>
    static void SavedNames(TextBox u, TextBox p)
    {
        var l = Logins.Names(); u.Watermark = "اختار أو اكتب"; if (l.Count == 0) { u.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => u.Focus()); return; }
        u.Text = l[0]; u.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => p.Focus());
        var box = new StackPanel { Spacing = 2, MinWidth = 300, FlowDirection = FlowDirection.RightToLeft }; var fly = new Flyout { Content = box, Placement = PlacementMode.BottomEdgeAlignedRight };
        var open = new Button { Content = "▾", FontSize = 15, Padding = new Thickness(10, 2), Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center, Flyout = fly, Focusable = false }; ToolTip.SetTip(open, "الأسماء المتسيّفة على الجهاز ده"); u.InnerRightContent = open;
        void Fill()
        {
            box.Children.Clear(); foreach (var n in Logins.Names())
            {
                var pick = new Button { Content = n, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 36, Background = Brushes.Transparent, FontSize = 14 }; pick.Click += (_, _) => { u.Text = n; fly.Hide(); p.Focus(); };
                var del = new Button { Content = "✕", MinHeight = 36, Background = Brushes.Transparent, Foreground = Ui.C("#B91C1C") }; ToolTip.SetTip(del, "امسح الاسم ده من القايمة"); del.Click += (_, _) => { Logins.Forget(n); if (u.Text == n) u.Text = ""; Fill(); if (box.Children.Count == 0) { fly.Hide(); u.InnerRightContent = null; } };
                var row = new DockPanel(); DockPanel.SetDock(del, Dock.Left); row.Children.Add(del); row.Children.Add(pick); box.Children.Add(row);
            }
        }
        Fill();
    }
    Control FinLogin()
    {
        bool first = Session.NoUsers(); var f = new Fields(1); if (first) f.Text("full", "الاسم الكامل"); f.Text("u", "اسم المستخدم"); f.Text("p", "كلمة المرور", pass: true); var err = Ui.Text("", 13, "#B91C1C", true);
        void Go() { try { if (first) Session.CreateFirstAdmin(f.S("u"), f.S("full"), ((TextBox)f.Ctl["p"]).Text ?? ""); else if (!Session.Login(f.S("u"), ((TextBox)f.Ctl["p"]).Text ?? "")) { Data.Fin.Audit("محاولة دخول غلط", "", "", f.S("u").Trim(), "فشل"); err.Text = Session.Stopped(f.S("u"), ((TextBox)f.Ctl["p"]).Text ?? "") ? "الحساب ده موقوف — كلّم المدير يفعّله" : "اسم المستخدم أو كلمة المرور غير صحيحة"; return; } Data.Fin.Audit("تسجيل دخول", "", "", Session.Name); Logins.Remember(Session.Current!.Username); ShowCycle(HomeCycle); LoggedIn?.Invoke(); } catch (FinError e) { err.Text = e.Message; } }
        f.Ctl["p"].KeyDown += (_, e) => { if (e.Key == Key.Enter) Go(); };
        if (!first) SavedNames((TextBox)f.Ctl["u"], (TextBox)f.Ctl["p"]);
        // كل الكلام في النص: العناوين والخانات والزرار (مش المربع بس)
        foreach (var c in f.Children.OfType<StackPanel>().SelectMany(x => x.Children)) { if (c is TextBlock l) { l.HorizontalAlignment = HorizontalAlignment.Center; l.FontSize = 14; } else if (c is TextBox t) { t.TextAlignment = TextAlignment.Center; t.HorizontalContentAlignment = HorizontalAlignment.Center; t.FontSize = 15; t.MinHeight = 40; t.VerticalContentAlignment = VerticalAlignment.Center; } }
        TextBlock Mid(TextBlock t) { t.TextAlignment = TextAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Center; return t; } Mid(err);
        var go = Ui.Btn(first ? "إنشاء المدير والدخول" : "دخول", "primary", Go); go.HorizontalAlignment = HorizontalAlignment.Stretch; go.HorizontalContentAlignment = HorizontalAlignment.Center; go.MinHeight = 42; go.Margin = new Thickness(0);
        var forgot = Ui.Btn("نسيت كلمة المرور؟ (مفتاح الطوارئ)", "", () => Safe(() => Recover((TextBox)f.Ctl["u"], (TextBox)f.Ctl["p"]))); forgot.HorizontalAlignment = HorizontalAlignment.Center; forgot.Background = Brushes.Transparent; forgot.BorderThickness = new Thickness(0); forgot.Foreground = Ui.C("#0E7490"); forgot.FontSize = 12.5; forgot.IsVisible = !first;
        string hint = !first ? "نفس اسم المستخدم وكلمة المرور بتوع البرنامج والويب." : AppInfo.Role == "client" ? "⚠ الجهاز ده متسطّب «يوزر» والقاعدة دي مفيهاش مستخدمين. اتأكد إنك موصول بالسيرفر الصح، أو اعمل المدير من جهاز الأدمن." : "أول تشغيل — سجّل المدير الرئيسي.";
        return LoginArt(new Border { Width = 400, Background = Brushes.White, BoxShadow = BoxShadows.Parse("0 18 50 0 #55001018"), CornerRadius = new CornerRadius(18), Padding = new Thickness(28), HorizontalAlignment = HorizontalAlignment.Center, Child = new StackPanel { Spacing = 10, Children = { Mid(Ui.Text(first ? "إنشاء المدير الرئيسي" : "تسجيل الدخول", 21, bold: true)), Mid(Ui.Text(hint, 12.5, "#64748B")), f, err, go, forgot, Mid(Ui.Text($"نسخة {AppInfo.Version} · {AppInfo.Copyright}", 11, "#64748B")) } } });
    }

    // ------------------------------------------------------------------ أدوات مشتركة
    public void Say(string msg)
    {
        var host = this.FindControl<Panel>("TableHost")!; var b = new Border { Background = Ui.C("#1C2635"), CornerRadius = new CornerRadius(8), Padding = new Thickness(18, 11), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 22), ZIndex = 50, MaxWidth = 720, Child = Ui.Text(msg, 13.5, "#FFFFFF", true) }; LastSay = msg;
        foreach (var old in host.Children.Where(c => c.Name == "Toast").ToList()) host.Children.Remove(old); b.Name = "Toast";   // رسالة واحدة بس، الجديدة مكان القديمة
        host.Children.Add(b); DispatcherTimer.RunOnce(() => host.Children.Remove(b), TimeSpan.FromSeconds(4.5));
    }
    public string LastSay = "";
    public void OpenDoc(string path) { LastDoc = path; OpenFile(path); } public string LastDoc = "";
    Task<bool> Ask(string msg, string title = "تأكيد") => ConfirmAsync(title, msg);
    Task<string?> Prompt(string title, string label, string v = "") => PromptText(title, label, v);
    Task<bool> ShowForm(Form f) => f.Ask(this);
    /// <summary>تنفيذ فعل: رسالة الغلط بتظهر، والنجاح بيحدّث الشاشة.</summary>
    void Do(FinPage p, Func<string> act) { try { Say(act()); p.Reload(); } catch (FinError e) { Say(e.Message); } catch (Exception e) { Say("حصل خطأ ومفيش حاجة اتحفظت: " + e.Message); } }
    Row? Need(FinPage p, string msg) { if (p.Forced is { } fr) return fr; var t = p.Active; var ck = t.T.CheckedRows.Where(t.Map.ContainsKey).Select(c => t.Map[c]).ToList(); if (ck.Count == 1) return ck[0]; if (p.Cur is { } r && (ck.Count == 0 || ck.Contains(r))) return r; Say(ck.Count > 1 ? $"محدد {ck.Count:N0} صفوف — العملية دي لصف واحد بس." : msg); return null; }
    Button Refresh(Func<FinPage> p) => Ui.Btn("↻ تحديث", "", () => p().Reload());
    void Doc(Func<string> f) { try { OpenDoc(f()); } catch (FinError e) { Say(e.Message); } catch (Exception e) { Say("تعذّر تجهيز المستند: " + e.Message); } }
    static readonly FilePickerFileType XlsxType = new("Excel") { Patterns = new[] { "*.xlsx" } };
    async Task<string?> SavePath(string name) => (await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "حفظ ملف Excel", SuggestedFileName = name, DefaultExtension = "xlsx", FileTypeChoices = new[] { XlsxType } }))?.Path.LocalPath;
    public async void ExportTable(string title, string[] head, List<string[]> rows, bool[] num)
    {
        try
        {
            const string PK = "preview_export_pw_hash"; string h = Fin.Setting(PK); if (h == Fin.Adm.Locked) { Fin.PwLog(PK, "", "مقفول", title); Say("التصدير مقفول من الأدمن — كلّم مدير النظام."); return; } if (h != "") { var f = new Fields(1); f.Text("p", "باسورد المعاينة والتصدير", pass: true); var d = new Form("باسورد المعاينة والتصدير", 400, "متابعة", () => { if (!Session.Check(((TextBox)f.Ctl["p"]).Text ?? "", h)) { Fin.PwLog(PK, "باسورد غلط", "فشل", title); throw new FinError("الباسورد غلط."); } return Task.CompletedTask; }); d.Body.Children.Add(f); if (!await ShowForm(d)) return; }
            var p = await SavePath($"{title}_{DateTime.Now:dd/MM/yyyy_HHmm}"); if (p == null) return; Fin.ExportXlsx(p, title, head, rows, num); Fin.PwLog(PK, $"اتصدّر {rows.Count:N0} صف", "تم", title); OpenFile(p); Say($"اتصدّر {rows.Count:N0} صف ✓");
        }
        catch (IOException) { Say("الملف مفتوح في Excel — اقفله وجرّب تاني"); } catch (Exception e) { Say("خطأ: " + e.Message); }
    }
    Button[] ImportBtns(FinPage p, string page, Func<string, bool, Fin.ImpResult> imp, string[] head, object[] ex, string[] notes, Dictionary<string, string[]>? ch = null) => new[]
    {
        Ui.Btn("📋 نموذج", "", async () => { try { var f = await SavePath($"نموذج استيراد - {page}"); if (f == null) return; Fin.SaveTemplate(f, page, head, ex, notes, ch); OpenFile(f); Say("اتحفظ النموذج ✓"); } catch (Exception e) { Say("خطأ: " + e.Message); } }),
        Ui.Btn("استيراد Excel", "excel", async () =>
        {
            string file = ""; try
            {
                Fin.CanImport(); var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "استيراد Excel — " + page, FileTypeFilter = new[] { new FilePickerFileType("Excel / CSV") { Patterns = new[] { "*.xlsx", "*.xlsm", "*.csv", "*.txt" } } } }); if (files.Count == 0) return; file = files[0].Path.LocalPath;
                var f = new Fields(1); f.Text("u", "باسورد المستخدم", pass: true); f.Text("i", "باسورد الاستيراد", pass: true); var d = new Form("تأكيد الاستيراد — باسوردين", 460, "متابعة", () => { Fin.VerifyImport(((TextBox)f.Ctl["u"]).Text ?? "", ((TextBox)f.Ctl["i"]).Text ?? "", page); return Task.CompletedTask; }); d.Body.Children.Add(Ui.Hint($"الملف: {Path.GetFileName(file)}\nالعملية هتتسجل باسمك ومن الجهاز ده ({Environment.MachineName}).")); d.Body.Children.Add(f); if (!await ShowForm(d)) return;
                var pre = imp(file, false); Fin.ImpResult? done = null; var v = new Form("معاينة قبل الحفظ", 620, "حفظ الاستيراد", () => { done = imp(file, true); return Task.CompletedTask; }); v.SaveBtn!.IsVisible = pre.New + pre.Updated > 0; v.Body.Children.Add(Ui.Text($"«{page}»: هيتضاف {pre.New:N0} جديد — وهيتحدّث {pre.Updated:N0}", 15, bold: true)); if (pre.Errors.Count > 0) v.Body.Children.Add(Ui.Text($"⚠ فيه {pre.Errors.Count} سطر مش هيتاخد:", 13, Red, true));
                var l = new StackPanel { Spacing = 3 }; foreach (var x in pre.Errors.Take(300)) l.Children.Add(Ui.Text("✗ " + x, 12.5, Red)); foreach (var x in pre.Preview.Take(500)) l.Children.Add(Ui.Text(x, 12.5)); v.Body.Children.Add(new ScrollViewer { Content = l, MaxHeight = 330 }); await ShowForm(v); if (done == null) { Fin.ImportLog(page, file, "إلغاء", "اتلغى بعد المعاينة"); return; }
                Fin.ImportLog(page, file, "تم", $"{done.Errors.Count} سطر اتجاهل", done.New, done.Updated); Say($"تم الاستيراد ✓ — جديد: {done.New:N0} — اتحدّث: {done.Updated:N0}"); if (p != null) p.Reload(); else ShowScreen(_activeScreen);
            }
            catch (FinError e) { Say(e.Message); } catch (Exception e) { Fin.ImportLog(page, file, "خطأ", e.Message); Say("الملف فيه مشكلة ومقدرتش أقراه: " + e.Message); }
        })
    };
    static long FindCustomer(string text, out string kind, bool stopped = false)
    {
        string t = Fin.Norm(text); if (t == "") throw new FinError("اختار العميل من القايمة"); var cs = Fin.Customers(stopped);
        foreach (var test in new Func<(long Id, string Label, string Name, string Code, string Kind, string Phone), bool>[] { c => Fin.Norm(c.Label) == t, c => c.Code != "" && Fin.Norm(c.Code) == t, c => Fin.Norm(c.Name) == t })
        { var h = cs.Where(test).ToList(); if (h.Count == 1) { kind = h[0].Kind; return h[0].Id; } if (h.Count > 1) throw new FinError("فيه أكتر من عميل بنفس الاسم ده — اختاره من القايمة بالكود"); }
        throw new FinError($"مالقيتش العميل «{text}» — اختاره من القايمة");
    }
    static IEnumerable<string> CustomerLabels() => Fin.Customers().Select(c => c.Label);
    static StackPanel GridBar(LinesGrid g, string add, TextBlock tot, params Button[] first) { var b = new WrapPanel(); foreach (var x in first) b.Children.Add(x); b.Children.Add(Ui.Btn(add, "green", () => g.AddLine())); b.Children.Add(Ui.Btn("🗑 شيل آخر سطر", "", g.RemoveLast)); tot.Margin = new Thickness(12, 0, 0, 7); b.Children.Add(tot); return new StackPanel { Children = { b, g } }; }
    static Border Card(Control c) => new() { Background = Brushes.White, BorderBrush = Ui.C("#E3E8EF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(16), Child = c };

    // ------------------------------------------------------------------ شجرة التوجيه
    Control FinTree()
    {
        bool can = Session.Has("cashbox"); var tree = new TreeView(); var filter = new HashSet<long>();
        void Reload() { tree.Items.Clear(); foreach (var m in Db.AccountTree()) { var mi = new TreeViewItem { IsExpanded = true, Tag = new AcctTag(m.Id, m.Name, m.Active, true, m.Id), Header = Ui.Text($"{m.Name}     ·  رئيسي  ·  {(m.Active ? "نشط" : "موقوف")}", 14, m.Active ? InkC : "#94A3B8", true) }; foreach (var s in m.Subs) mi.Items.Add(new TreeViewItem { Tag = new AcctTag(s.Id, s.Name, s.Active, false, m.Id), Header = Ui.Text($"↳ {s.Name}     ·  فرعي (مركز تكلفة)  ·  {(s.Active ? "نشط" : "موقوف")}", 13, s.Active ? "#334155" : "#94A3B8") }); tree.Items.Add(mi); } }
        AcctTag? Sel() => (tree.SelectedItem as TreeViewItem)?.Tag as AcctTag; void Try(Action a) { try { a(); Reload(); } catch (Exception e) { Say(e.Message); } } var b = new List<Button>();
        if (can)
        {
            b.Add(Ui.Btn("＋ حساب رئيسي", "green", async () => { var n = await Prompt("حساب رئيسي جديد", "اسم الحساب الرئيسي:"); if (!string.IsNullOrWhiteSpace(n)) Try(() => Db.AddAccount(n, false, null)); }));
            b.Add(Ui.Btn("＋ حساب فرعي", "blue", async () => { if (Sel() is not { } t) { Say("اختار الحساب الرئيسي اللي هتضيف تحته الفرعي."); return; } string main = Db.AccountTree().First(x => x.Id == t.ParentId).Name; var n = await Prompt("حساب فرعي جديد", $"مركز تكلفة فرعي تحت «{main}»:"); if (!string.IsNullOrWhiteSpace(n)) Try(() => Db.AddAccount(n, true, t.ParentId)); }));
            b.Add(Ui.Btn("✎ إعادة تسمية", "", async () => { if (Sel() is not { } t) { Say("اختار حساب الأول."); return; } var n = await Prompt("إعادة تسمية", "الاسم الجديد:", t.Name); if (!string.IsNullOrWhiteSpace(n)) Try(() => Db.RenameAccount(t.Id, n)); })); b.Add(Ui.Btn("🚫 تفعيل/إيقاف", "", () => { if (Sel() is { } t) Try(() => Db.ToggleAccount(t.Id, !t.Active)); else Say("اختار حساب الأول."); }));
            b.Add(Ui.Btn("🗑 حذف", "danger", async () => { if (Sel() is not { } t) { Say("اختار حساب الأول."); return; } bool kids = t.IsMain && Db.AccountTree().First(x => x.Id == t.Id).Subs.Count > 0; if (await Ask($"تحذف «{t.Name}»{(kids ? " (ومعاه كل حساباته الفرعية)" : "")}؟\nالحركات القديمة مش هتتأثر (بتحتفظ باسم التوجيه).")) Try(() => Db.DeleteAccount(t.Id)); }));
        }
        b.Add(Ui.Btn("👁 معاينة", "", () => Safe(async () =>
        {
            if (Sel() is not { } t) { Say("اختار حساب الأول."); return; }
            var at = Db.AccountTree(); string info;
            if (t.IsMain) { var m = at.First(x => x.Id == t.Id); info = $"حساب رئيسي: {m.Name}\nالحالة: {(m.Active ? "نشط" : "موقوف")}\n\nالحسابات الفرعية ({m.Subs.Count}):\n" + (m.Subs.Count == 0 ? "  (لا يوجد)" : string.Join("\n", m.Subs.Select(x => $"  ↳ {x.Name} — {(x.Active ? "نشط" : "موقوف")}"))); }
            else { var main = at.FirstOrDefault(x => x.Id == t.ParentId); info = $"حساب فرعي (مركز تكلفة): {t.Name}\nتحت الرئيسي: {(main?.Name ?? "—")}\nالحالة: {(t.Active ? "نشط" : "موقوف")}"; }
            await InfoAsync(info);
        })));
        b.Add(Ui.Btn("↻ تحديث", "", Reload)); var p = new FinPage(this, "شجرة التوجيه الحسابي", "الحسابات الرئيسية ومراكز التكلفة الفرعية تحتها — دي اللي بتظهر كـ «التوجيه الحسابي» في وارد/صادر الصندوق والمصروفات وواردات البنوك", Teal, "شجرة التوجيه", b.ToArray()); p.Root.Children.Remove(p.Kpi);
        p.Root.Children.Add(Ui.Hint("الحساب الرئيسي = بند أساسي (زي: المرتبات، موردين، مباني وإنشاءات). الفرعي = مركز تكلفة تحت رئيسي. الحركات القديمة بتحتفظ باسم التوجيه حتى لو عدّلت الشجرة." + (can ? "" : "  🔒 التعديل محتاج صلاحية «الخزنة»."))); p.Root.Children.Add(Card(tree)); Reload(); return p;
    }

    // ------------------------------------------------------------------ وارد الصندوق
    static readonly string[] CashInKinds = { "حساب العملاء (آجل)", "حساب العملاء نقدي", "حساب تصدير", "حسابات أخرى" };
    Control FinCashIn()
    {
        FinPage p = null!; p = new(this, "وارد الصندوق", "تسجيل الوارد للخزنة: تحصيل من العملاء (آجل/نقدي/تصدير) أو وارد لحسابات أخرى — مع التوجيه المحاسبي", "#065F46", "وارد الصندوق", Refresh(() => p));
        if (Session.Has("collections", "cashbox"))
        {
            Dictionary<string, List<string>> Map() => Db.AccountTree().GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.SelectMany(x => x.Subs).Select(x => x.Name).ToList()); var map = Map(); var f = new Fields(4); var radios = new StackPanel { Spacing = 5 }; int kind = 0; var rb = new List<RadioButton>();
            f.Date("date", "التاريخ"); f.Money("amount", "المبلغ"); var cust = f.Combo("cust", "اسم العميل", CustomerLabels, "", "اكتب اسم العميل أو كوده…"); f.Select("cur", "العملة", new[] { "جنيه مصري", "دولار" }); var phone = f.Text("phone", "تليفون العميل"); var nat = f.Text("nat", "رقم العميل / الرقم القومي");
            Ui.Combo main = null!, sub = null!; Control Acc(bool isSub)
            {
                var c = new Ui.Combo(() => isSub ? map.GetValueOrDefault(main.Value) ?? new() : map.Keys, "", isSub ? "اختر أو اكتب الحساب الفرعي" : "اختر أو اكتب الحساب الرئيسي", isSub ? "ت ح فرعي" : "ت ح رئيسي"); if (isSub) sub = c; else { main = c; c.Changed += () => sub?.SetItems(() => map.GetValueOrDefault(main.Value) ?? new()); }
                var add = Ui.Btn("➕", isSub ? "blue" : "green", async () => { string m = main.Value; if (isSub && m == "") { Say("اختر الحساب الرئيسي الأول."); return; } if (isSub && !map.ContainsKey(m) && !await Ask($"الحساب الرئيسي «{m}» مش موجود في الشجرة — أضيفه الأول؟")) return; var n = await Prompt(isSub ? "حساب فرعي جديد" : "حساب رئيسي جديد", isSub ? $"حساب فرعي تحت «{m}»:" : "اسم الحساب الرئيسي:"); if (string.IsNullOrWhiteSpace(n)) return; if (isSub) Db.AddAccount(n, true, Db.AccountTree().FirstOrDefault(x => x.Name == m)?.Id ?? Db.AddAccount(m, false, null)); else Db.AddAccount(n, false, null); map = Map(); main.SetItems(() => map.Keys); (isSub ? sub : main).Value = n.Trim(); });
                add.Margin = new Thickness(4, 0, 0, 0); var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") }; g.Children.Add(c); Grid.SetColumn(add, 1); g.Children.Add(add); return g;
            }
            var am = f.Add("main", "ت ح رئيسي", Acc(false), () => main.Value); var asb = f.Add("sub", "ت ح فرعي", Acc(true), () => sub.Value); f.Text("notes", "البيان", ph: "البيان / ملاحظات", wide: true);
            void OnKind() { bool o = kind == 3; am.IsEnabled = asb.IsEnabled = o; cust.Box.Watermark = o ? "اسم اللي بيدفع أو الجهة (شخص، موظف، شركة…)" : "اكتب اسم العميل أو كوده…"; ((ComboBox)f.Ctl["cur"]).SelectedIndex = kind == 2 ? 1 : 0; main.Value = o ? "" : "حساب العملاء"; sub.Value = o ? "" : kind == 2 ? "عملاء تصدير" : kind == 1 ? "عملاء نقدي" : "عملاء أجل"; }
            for (int i = 0; i < 4; i++) { int k = i; var r = new RadioButton { Content = CashInKinds[i], GroupName = "cashin", IsChecked = i == 0 }; r.IsCheckedChanged += (_, _) => { if (r.IsChecked == true) { kind = k; OnKind(); } }; rb.Add(r); radios.Children.Add(r); } cust.Changed += () => { var c = Fin.Customers().FirstOrDefault(x => x.Label == cust.Value); if (c.Id == 0) return; if (c.Phone != "") phone.Text = c.Phone; if (kind != 3 && (c.Kind == "export") != (kind == 2)) rb[c.Kind == "export" ? 2 : 0].IsChecked = true; }; f.Ctl["cur"].IsEnabled = false; OnKind();
            void Clear() { ((NumericUpDown)f.Ctl["amount"]).Value = 0; cust.Value = ""; phone.Text = nat.Text = ((TextBox)f.Ctl["notes"]).Text = ""; ((CalendarDatePicker)f.Ctl["date"]).SelectedDate = DateTime.Today; if (kind == 3) main.Value = sub.Value = ""; }
            var save = Ui.Btn("💾 حفظ", "primary", () => Do(p, () =>
            {
                double a = f.N("amount"); if (a <= 0) throw new FinError("اكتب المبلغ"); string m = f.S("main"), s = f.S("sub"), nt = f.S("notes"), num; var rt = new List<Fin.Route> { new(m, s, a, 0, a) };
                if (kind == 3) { if (m == "") throw new FinError("اختر التوجيه المحاسبي (ح رئيسي)"); string who = f.S("cust"); num = Fin.AddCash("وارد", a, string.Join(" — ", new[] { who, nt }.Where(x => x != "")) is { Length: > 0 } rs ? rs : m, Session.Name, f.D("date"), f.S("nat"), m, rt, new() { ["payer"] = who, ["phone"] = f.S("phone"), ["nat"] = f.S("nat"), ["desc"] = nt }); }
                else { long cid = FindCustomer(f.S("cust"), out _); num = Fin.AddPayment(cid, a, Session.Name, f.D("date"), "نقدي", f.S("nat"), "", null, nt); Fin.SaveRouting("payment", Fin.PaymentByNumber(num)!.L("id"), rt); Fin.CustomerPhone(cid, f.S("phone")); } Clear(); return $"اتسجّل الوارد {num} ✓";
            })); var g2 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,210") }; g2.Children.Add(new StackPanel { Children = { f, new WrapPanel { Children = { save, Ui.Btn("↻ تفريغ", "", Clear) } } } }); var rbx = new Border { BorderBrush = Ui.C("#D4DBE3"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(13), Margin = new Thickness(16, 0, 0, 0), Child = new StackPanel { Spacing = 7, Children = { Ui.Text("نوع الحساب", bold: true), radios } } }; Grid.SetColumn(rbx, 1); g2.Children.Add(rbx); p.Root.Children.Add(Card(g2));
        }
        void Print(Row r) => Doc(() =>
        {
            if (r.S("source") == "تحصيل عميل") return FinPrint.Receipt(r.S("number")); var x = Fin.Sa.Extra(r.S("x")); string G(string k) => x.GetValueOrDefault(k, ""); bool ok = G("payer") != "" && r.S("party").StartsWith(G("payer")); string acc = string.Join(" / ", new[] { r.S("main"), r.S("sub") }.Where(v => v != ""));
            return FinPrint.CashInReceipt(r.S("number"), $"{r.Dt("date"):dd/MM/yyyy}", ok ? G("payer") : r.S("party"), r.D("amount"), ok ? (G("desc") != "" ? G("desc") : acc) : "", ok ? G("phone") : "", r.S("ref"), acc, r.S("by"));
        }); p.Search("بحث برقم الإيصال / العميل…").Dates(0).FilterRow().View(Ui.Btn("🖨 طباعة الإيصال", "", () => { if (Need(p, "اختر إيصال من القائمة الأول (دوس على صفّه) عشان تطبعه.") is { } r) Print(r); }));
        var t = p.Table(new[] { FinPage.S("العميل / الجهة", 240, "party"), FinPage.S("رقم الإيصال", 100, "number"), FinPage.S("التاريخ", 100, "date"), FinPage.M("المبلغ", 120, "amount"), FinPage.S("طريقة", 80, "method"), FinPage.S("ح رئيسي", 150, "main"), FinPage.S("ح فرعي", 140, "sub"), FinPage.S("المحاسب", 110, "by") }, new() { ("🖨", "#475569", "طباعة الإيصال", Print) });
        p.Reload = () => { var rows = Fin.CashReceipts(p.D1, p.D2, p.Query); var rt = Fin.RoutingAll("payment"); var ci = Fin.RoutingAll("cashin"); foreach (var r in rows) { var l = r["id"] is long i ? rt.GetValueOrDefault(i) : ci.GetValueOrDefault(r.L("cid")); r["main"] = l?[0].Main ?? (r.S("source") == "تحصيل عميل" ? "حساب العملاء" : r.S("account")); r["sub"] = l?[0].Sub ?? ""; } p.Fill(t, rows); Ui.Kpis(p.Kpi, ("إجمالي الوارد المعروض", Ui.Money(rows.Sum(r => r.D("amount"))), "#065F46"), ("عدد الإيصالات", $"{rows.Count:N0}", Primary), ("رصيد الخزنة الحالي", Ui.Money(Fin.CashBalance()), InkC), ("النهارده", Ui.Money(rows.Where(r => r.Dt("date") == Fin.Today).Sum(r => r.D("amount"))), Amber)); }; p.Reload(); return p;
    }

    // ------------------------------------------------------------------ صادر الصندوق
    static string Payee(Row r) => r.S("notes") != "" ? r.S("notes") : r.S("category"); static string Appr(Row r) => r.B("approved") ? "معتمد ✓" : "بانتظار الاعتماد"; static List<Row> Vouchers(DateOnly? a, DateOnly? b, string q = "") => Fin.Expenses(a, b, q).Where(e => e.S("status") == "مسجل").ToList();
    async void Approve(FinPage p) { if (Need(p, "اختر سند من القائمة.") is not { } r) return; if (r.B("approved")) { Say("السند معتمد بالفعل."); return; } if (await Ask($"اعتماد سند الصرف {r.S("number")} بصافي {Fin.M(r.D("amount"))}؟")) Do(p, () => $"اتعتمد السند {Fin.ApproveExpense(r.L("id"), Session.Name)} ✓"); }
    Control FinCashOut()
    {
        bool appr = Session.Has("expense_approve"); FinPage p = null!; p = new(this, "صادر الصندوق — أذون الصرف النقدي", "إنشاء سند صرف ببنود متعددة، والتوجيه المحاسبي لكل بند، والطباعة الفورية", "#B91C1C", "أذون الصرف", Refresh(() => p));
        if (Session.Has("expenses", "cashbox"))
        {
            var f = new Fields(3); f.Add("num", "رقم السند", Ui.Text("(تلقائي عند الحفظ)", 14, "#B91C1C", true), () => ""); f.Date("date", "التاريخ"); f.Text("payee", "اسم المستفيد"); var g = LinesGrid.Voucher(); var tot = Ui.Text("", 13.5, "#B91C1C", true); g.Changed = () => tot.Text = $"الإجمالي: {Ui.Money(g.Sum("amount"))}   |   الاستقطاعات: {Ui.Money(g.Sum("discount"))}   |   الصافي: {Ui.Money(g.Net)}"; g.Reset(1); void New() { ((TextBox)f.Ctl["payee"]).Text = ""; ((CalendarDatePicker)f.Ctl["date"]).SelectedDate = DateTime.Today; g.Reset(1); }
            var save = Ui.Btn("💾 حفظ السند (بانتظار الاعتماد)", "primary", async () =>
            {
                string who = f.S("payee"); if (who == "") { Say("اكتب اسم المستفيد"); return; } var L = g.Lines().Where(l => l.N("amount") > 0).Select(l => new Fin.Route(l.S("main"), l.S("sub"), Fin.R(l.N("amount")), Fin.R(l.N("discount")), Fin.R(l.N("amount") - l.N("discount")), l.S("notes"), l.S("est_bayan"))).ToList(); if (L.Count == 0) { Say("أضف بند واحد على الأقل بمبلغ"); return; }
                double net = Fin.R(L.Sum(l => l.Net!.Value)); if (net <= 0) { Say("صافي السند لازم يكون أكبر من صفر"); return; } if (!await Ask($"حفظ سند صرف لـ «{who}» بصافي {Fin.M(net)}؟")) return; Do(p, () => { string n = Fin.AddExpense(who, net, Session.Name, f.D("date"), "نقدي", "", who, L.FirstOrDefault(l => l.Main != "")?.Main ?? "", L); New(); return $"اتحفظ السند {n} — بانتظار الاعتماد قبل الطباعة والصرف من الخزنة."; });
            }); p.Root.Children.Add(Card(new StackPanel { Children = { f, GridBar(g, "➕ بند", tot), new WrapPanel { Margin = new Thickness(0, 10, 0, 0), Children = { save, Ui.Btn("↻ سند جديد", "", New) } } } }));
        }
        void Print(Row r) => Doc(() => { var d = FinPrint.Voucher(r); Fin.MarkPrinted(r.L("id")); return d; }); var tools = new List<Button> { Ui.Btn("🖨 طباعة السند", "", () => { if (Need(p, "اختر سند من القائمة الأول (دوس على صفّه) عشان تطبعه.") is { } r) Print(r); }) };
        if (appr) { tools.Add(Ui.Btn("✔ اعتماد السند", "green", () => Approve(p))); tools.Add(Ui.Btn("🗑 حذف السند", "danger", async () => { if (Need(p, "اختر سند من القائمة.") is not { } r) return; var why = await Prompt("حذف سند صرف", $"سبب حذف سند الصرف {r.S("number")} ({Fin.M(r.D("amount"))})؟"); if (!string.IsNullOrWhiteSpace(why)) Do(p, () => { Fin.SoftDeleteExpense(r.L("id"), why, Session.Name); return "اتحذف — تقدر تسترجعه من «المحذوفات»."; }); })); tools.Add(Ui.Btn("♻ المحذوفات", "", () => DeletedVouchers(p))); }
        p.Search("بحث برقم السند / المستفيد…").Dates(0).FilterRow().View(tools.ToArray()); var t = p.Table(new[] { FinPage.S("رقم السند", 110, "number"), FinPage.S("التاريخ", 100, "date"), FinPage.F("اسم المستفيد", 260, Payee), FinPage.M("صافي المبلغ", 130, "amount"), FinPage.S("المحاسب", 120, "by"), FinPage.F("حالة الاعتماد", 150, Appr, "s") }, new() { ("🖨", "#475569", "طباعة السند", Print) });
        p.Reload = () => { var rows = Vouchers(p.D1, p.D2, p.Query); p.Fill(t, rows); Ui.Kpis(p.Kpi, ("إجمالي الصادر المعروض", Ui.Money(rows.Sum(r => r.D("amount"))), "#B91C1C"), ("عدد الأذون", $"{rows.Count:N0}", Primary), ("رصيد الخزنة الحالي", Ui.Money(Fin.CashBalance()), InkC)); }; p.Reload(); return p;
    }
    async void DeletedVouchers(FinPage p)
    {
        var d = new Form("سندات الصرف المحذوفة (قابلة للاسترجاع)", 1000, "", null); FinPage q = null!; q = new(this, "المحذوفات", "كل سند محذوف بمين حذفه وليه — استرجاع برقابة", "#475569", "سندات محذوفة", Ui.Btn("♻ استرجاع المحدد", "green", () => { if (Need(q, "اختر سند من القائمة.") is { } r) { Do(q, () => $"اتسترجع السند {Fin.RestoreExpense(r.L("id"), Session.Name)} ✓"); p.Reload(); } })); var t = q.Table(new[] { FinPage.S("رقم السند", 100, "number"), FinPage.S("التاريخ", 115, "date"), FinPage.F("المستفيد", 200, Payee), FinPage.M("الصافي", 110, "amount"), FinPage.S("حذفه", 100, "deleted_by"), FinPage.S("سبب الحذف", 200, "delete_reason") }); q.Height = 460; q.Reload = () => q.Fill(t, Fin.Expenses(includeDeleted: true).Where(r => r.B("deleted"))); q.Reload(); d.Body.Children.Add(q); await ShowForm(d);
    }
    Control FinRouting()
    {
        bool can = Session.Has("expenses"); FinPage p = null!; p = new(this, "توجيهات صادر الصندوق", "التوجيه المحاسبي لكل سند صرف — الحساب الرئيسي والفرعي وبنود التوجيه. (التوجيه اختياري؛ السند اللي من غير توجيه بيبان «بانتظار التوجيه»)", "#B45309", "توجيهات صادر الصندوق", Refresh(() => p));
        async void Edit()
        {
            if (Need(p, "اختر سند من القائمة.") is not { } r) return; var L = Fin.RoutingFor("expense", r.L("id")); var g = LinesGrid.Routing(!can); var tot = Ui.Text("", 13.5, Purple, true); g.Changed = () => tot.Text = "الإجمالي: " + Ui.Money(g.Net); g.Reset(0, L.Select(l => new Dictionary<string, object> { ["main"] = l.Main, ["sub"] = l.Sub, ["amount"] = l.Amount, ["discount"] = l.Discount })); if (L.Count == 0 && can) g.AddLine(new() { ["amount"] = r.D("amount") });
            var d = new Form($"التوجيه المحاسبي — سند {r.S("number")}", 860, "💾 حفظ التوجيه", can ? () => { Fin.SaveRouting("expense", r.L("id"), g.Routes()); return Task.CompletedTask; } : null, "إغلاق"); d.Body.Children.Add(Ui.Text($"المستفيد: {Payee(r)}   |   صافي السند: {Fin.M(r.D("amount"))}", bold: true)); d.Body.Children.Add(Ui.Hint(can ? "اكتب الحساب الرئيسي والفرعي بإيدك أو اختار من القايمة — تقدر تضيف أكتر من سطر توجيه." : "عرض فقط — مفيش عندك صلاحية تعديل التوجيه.")); d.Body.Children.Add(GridBar(g, "➕ سطر توجيه", tot)); if (await ShowForm(d)) { Say($"اتحفظ توجيه السند {r.S("number")} ✓"); p.Reload(); }
        }
        p.Search("بحث برقم السند / المستفيد…").Dates(0).FilterRow().View(Ui.Btn("✏️ توجيه السند", "", Edit)); var t = p.Table(new[] { FinPage.S("رقم السند", 110, "number"), FinPage.S("التاريخ", 100, "date"), FinPage.F("اسم المستفيد", 250, Payee), FinPage.M("صافي السند", 130, "amount"), FinPage.S("التوجيه المحاسبي", 270, "toj"), FinPage.S("حالة التوجيه", 140, "st", "s") }, open: _ => Edit());
        p.Reload = () => { var rows = Vouchers(p.D1, p.D2, p.Query); var all = Fin.RoutingAll("expense"); int done = 0; foreach (var r in rows) if (all.TryGetValue(r.L("id"), out var L) && L.Any(x => x.Main != "")) { done++; r["toj"] = L[0].Main + (L[0].Sub != "" ? $" ← {L[0].Sub}" : "") + (L.Count > 1 ? $"  (+{L.Count - 1} بند)" : ""); r["st"] = "موجّه ✓"; } else { r["toj"] = "—"; r["st"] = "بانتظار التوجيه"; } p.Fill(t, rows); Ui.Kpis(p.Kpi, ("إجمالي السندات", $"{rows.Count:N0}", "#B45309"), ("موجّهة", $"{done:N0}", Green), ("بانتظار التوجيه", $"{rows.Count - done:N0}", Amber)); }; p.Reload(); return p;
    }
    Control FinApprove()
    {
        FinPage p = null!; p = new(this, "الموافقة على تصاريح الصرف", "مراجعة واعتماد سندات الصرف قبل الصرف الفعلي — اعتماد المالية على السند", "#047857", "الموافقة على الصرف", Refresh(() => p)); p.Search("بحث برقم السند / المستفيد…").Dates(0); var pend = p.AddFilter("", new CheckBox { Content = "بانتظار الاعتماد فقط" }); pend.IsCheckedChanged += (_, _) => p.Reload(); p.FilterRow();
        p.View(Session.Has("expense_approve") ? new[] { Ui.Btn("✔ اعتماد السند", "green", () => Approve(p)), Ui.Btn("↩ إلغاء الاعتماد", "", () => { if (Need(p, "اختر سند معتمد.") is not { } r) return; if (!r.B("approved")) { Say("السند ده لسه مش معتمد."); return; } Do(p, () => { Fin.ApproveExpense(r.L("id"), Session.Name, false); return "اتلغى الاعتماد."; }); }) } : Array.Empty<Button>()); var t = p.Table(new[] { FinPage.S("رقم السند", 110, "number"), FinPage.S("التاريخ", 100, "date"), FinPage.F("اسم المستفيد", 290, Payee), FinPage.M("صافي السند", 130, "amount"), FinPage.F("حالة الاعتماد", 150, Appr, "s"), FinPage.S("اعتمده", 140, "approved_by") });
        p.Reload = () => { var all = Vouchers(p.D1, p.D2); int ok = all.Count(r => r.B("approved")); p.Fill(t, Vouchers(p.D1, p.D2, p.Query).Where(r => pend.IsChecked != true || !r.B("approved"))); Ui.Kpis(p.Kpi, ("بانتظار الاعتماد", $"{all.Count - ok:N0}", Amber), ("معتمد", $"{ok:N0}", Green), ("إجمالي السندات", $"{all.Count:N0}", "#047857")); }; p.Reload(); return p;
    }
    Control FinAudit()
    {
        FinPage p = null!; p = new(this, "الرقابة والتدقيق", "سجل كامل لكل حركات الخزنة — مين عمل إيه وإمتى ومن أي جهاز. عرض فقط، مفيش تعديل ولا مسح.", Purple, "الرقابة والتدقيق", Refresh(() => p)); p.Search("بحث برقم المستند / الموظف / التفاصيل…"); const string ALL = "كل أنواع الحركات"; var act = p.AddFilter("", new ComboBox { ItemsSource = Fin.AuditActions().Prepend(ALL).ToList(), SelectedIndex = 0 }); act.SelectionChanged += (_, _) => p.Reload(); p.Dates(0, true).FilterRow().View();
        var t = p.Table(new[] { FinPage.S("التاريخ والوقت", 150, "at"), FinPage.S("نوع الحركة", 160, "action"), FinPage.S("رقم المستند", 120, "target"), FinPage.S("الموظف المسؤول", 150, "user"), FinPage.S("التفاصيل", 330, "details"), FinPage.S("الجهاز", 120, "computer") });
        p.Reload = () => { p.Fill(t, Fin.AuditRows(p.D1, p.D2, act.SelectedItem is string a && a != ALL ? a : "", p.Query)); var k = Fin.AuditStats(p.D1, p.D2); Ui.Kpis(p.Kpi, ("إجمالي الحركات", $"{k.Total:N0}", Purple), ("إنشاء سندات", $"{k.Create:N0}", Green), ("إلغاء/حذف", $"{k.Cancel:N0}", Red)); }; p.Reload(); return p;
    }

    // ------------------------------------------------------------------ الدفاتر والقوائم
    static FinPage.Col[] LedgerCols(string doc, string deb = "مدين", string cre = "دائن") => new[] { FinPage.S("التاريخ", 110, "date"), FinPage.S("المستند", 110, doc), FinPage.S("البيان", 380, "desc"), FinPage.M(deb, 130, "debit"), FinPage.M(cre, 130, "credit"), FinPage.M("الرصيد", 140, "bal") };
    Control FinLedger()
    {
        FinPage p = null!; p = new(this, "الأستاذ العام (دفتر الأستاذ)", "حركة أي حساب — مدين/دائن ورصيد جاري — مجمّعة من الفواتير والخزنة والمصروفات والتوجيهات وقيود اليومية", Teal, "الأستاذ العام", Refresh(() => p)); var acc = p.AddFilter("الحساب:", new Ui.Combo(Fin.LedgerAccountNames, Fin.AcCash, "", "الحساب") { Width = 320 }); acc.Live(() => p.Reload()); p.Dates(0, true).FilterRow().View(); var t = p.Table(LedgerCols("doc"));
        p.Reload = () => { var rows = acc.Value == "" ? new List<Row>() : Fin.GeneralLedger(acc.Pick, p.D1, p.D2); p.Fill(t, rows); Ui.Kpis(p.Kpi, ("إجمالي المدين", Ui.Money(rows.Sum(r => r.D("debit"))), Primary), ("إجمالي الدائن", Ui.Money(rows.Sum(r => r.D("credit"))), "#CA8A04"), ("الرصيد الحالي", Ui.Money(rows.LastOrDefault()?.D("bal") ?? 0), Teal)); }; p.Reload(); return p;
    }
    Control FinTrial()
    {
        FinPage p = null!; p = new(this, "ميزان المراجعة", "كل الحسابات وأرصدتها مدين/دائن في صفحة واحدة — إجمالي المدين لازم يساوي إجمالي الدائن", Teal, "ميزان المراجعة", Refresh(() => p)); p.Dates(0, true).FilterRow().View(); var t = p.Table(new[] { FinPage.S("الحساب", 340, "account"), FinPage.M("إجمالي مدين", 150, "debit"), FinPage.M("إجمالي دائن", 150, "credit"), FinPage.M("رصيد مدين", 150, "bal_debit"), FinPage.M("رصيد دائن", 150, "bal_credit") });
        p.Reload = () => { var (rows, k) = Fin.TrialBalance(p.D1, p.D2); p.Fill(t, rows); bool ok = Math.Abs(k.D("bal_debit") - k.D("bal_credit")) < .01 && Math.Abs(k.D("debit") - k.D("credit")) < .01; Ui.Kpis(p.Kpi, ("إجمالي أرصدة المدين", Ui.Money(k.D("bal_debit")), Primary), ("إجمالي أرصدة الدائن", Ui.Money(k.D("bal_credit")), "#CA8A04"), ("التوازن", ok ? "متوازن ✓" : "فيه فرق ✗", ok ? "#16A34A" : Red)); }; p.Reload(); return p;
    }
    Control FinStatementPage(bool income)
    {
        FinPage p = null!; async void Classes()
        {
            var L = Fin.AccountsWithClass(); var f = new Fields(2); for (int i = 0; i < L.Count; i++) f.Select("c" + i, L[i].Account + (L[i].Custom ? " ✎" : ""), Fin.AccClasses.Prepend("غير مصنّف"), L[i].Class); var d = new Form("مراجعة تصنيف الحسابات", 700, "حفظ التصنيف", () => { for (int i = 0; i < L.Count; i++) { string v = f.S("c" + i); if (v != L[i].Class) Fin.SetAccountClass(L[i].Account, v == "غير مصنّف" ? "" : v); } return Task.CompletedTask; }); d.Body.Children.Add(Ui.Hint("التصنيف بيتحدد تلقائي؛ عدّل أي حساب غلط والقوائم هتتحدّث. الحساب المعدّل بإيدك بيفضل محفوظ (عليه علامة ✎).")); d.Body.Children.Add(new ScrollViewer { Content = f, Padding = new Thickness(0, 0, 14, 0), MaxHeight = 480 }); if (await ShowForm(d)) { Say("اتحفظ التصنيف ✓"); p.Reload(); }
        }
        p = new(this, income ? "قائمة الدخل (الأرباح والخسائر)" : "المركز المالي (الميزانية)", income ? "الإيرادات ناقص المصروفات = صافي الربح أو الخسارة خلال الفترة" : "الأصول لازم تساوي الخصوم + حقوق الملكية + صافي الربح", Teal, income ? "قائمة الدخل" : "المركز المالي", Ui.Btn("مراجعة تصنيف الحسابات", "", Classes), Refresh(() => p)); p.Dates(0, true).FilterRow().View();
        var t = p.Table(new[] { FinPage.F("البيان", 560, r => (r.S("k") == "" ? "      " : "") + r.S("t")), FinPage.F("المبلغ", 220, r => r["a"] == null ? "" : Ui.Money(r.D("a")), "m") }, style: r => r.S("k") switch { "head" => (null, "#E2E8F0", true), "total" => (null, "#F1F5F9", true), "net" => (r.D("a") >= 0 ? "#15803D" : Red, null, true), _ => (null, null, false) });
        p.Reload = () =>
        {
            var rows = new List<Row>(); void A(string s, double? a, string k = "") => rows.Add(new Row { ["t"] = s, ["a"] = a, ["k"] = k }); void S(string h, List<Fin.Line> l) { A(h, null, "head"); foreach (var x in l) A(x.Account, x.Amount); } List<string> un;
            if (income) { var x = Fin.IncomeStatement(p.D1, p.D2); un = x.Unclassified; S("الإيرادات", x.Revenues); A("إجمالي الإيرادات", x.TotalRevenue, "total"); S("المصروفات", x.Expenses); A("إجمالي المصروفات", x.TotalExpense, "total"); A("صافي الربح (أو الخسارة)", x.NetProfit, "net"); Ui.Kpis(p.Kpi, ("إجمالي الإيرادات", Ui.Money(x.TotalRevenue), Teal), ("إجمالي المصروفات", Ui.Money(x.TotalExpense), "#CA8A04"), ("صافي الربح", Ui.Money(x.NetProfit), x.NetProfit >= 0 ? "#16A34A" : Red)); }
            else { var x = Fin.BalanceSheet(p.D1, p.D2); un = x.Unclassified; S("الأصول", x.Assets); A("إجمالي الأصول", x.TotalAssets, "total"); S("الخصوم (الالتزامات)", x.Liabilities); A("إجمالي الخصوم", x.TotalLiabilities, "total"); S("حقوق الملكية", x.Equity); A("صافي ربح الفترة", x.NetProfit); A("إجمالي حقوق الملكية", x.TotalEquity, "total"); A("إجمالي الخصوم + حقوق الملكية", x.TotalLiabEquity, "net"); Ui.Kpis(p.Kpi, ("إجمالي الأصول", Ui.Money(x.TotalAssets), Teal), ("الخصوم + حقوق الملكية", Ui.Money(x.TotalLiabEquity), "#CA8A04"), ("التوازن", x.Balanced ? "متوازن ✓" : "فيه فرق ✗", x.Balanced ? "#16A34A" : Red)); }
            p.Fill(t, rows); p.Warn.Text = un.Count > 0 ? $"⚠ حسابات غير مصنّفة مش داخلة في {(income ? "القائمة" : "الميزانية")}: " + string.Join("، ", un) : ""; p.Warn.IsVisible = un.Count > 0;
        }; p.Reload(); return p;
    }
    Control FinAssets()
    {
        FinPage p = null!; async void New()
        {
            var f = new Fields(2); f.Text("name", "اسم الأصل", ph: "مثلاً: ماكينة تقطيع / سيارة نقل"); f.Select("cat", "التصنيف", Fin.AssetCats); f.Money("cost", "تكلفة الشراء"); f.Money("salv", "القيمة التخريدية"); f.Money("life", "العمر الإنتاجي (سنة)", 5, 1, 100, "0"); f.Date("date", "تاريخ الشراء"); f.Text("notes", "ملاحظات", wide: true); var prev = Ui.Text("", 13.5, Purple, true); void Pv() { var d = Fin.Depreciation(f.N("cost"), f.N("salv"), (int)f.N("life"), f.D("date")); prev.Text = $"الإهلاك الشهري ≈ {Fin.M(d.Monthly)}   |   السنوي ≈ {Fin.M(d.Monthly * 12)}"; }
            foreach (var k in new[] { "cost", "salv", "life" }) ((NumericUpDown)f.Ctl[k]).ValueChanged += (_, _) => Pv(); Pv(); string num = ""; var d2 = new Form("تسجيل أصل ثابت", 560, "حفظ", () => { num = Fin.AddAsset(f.S("name"), f.N("cost"), (int)f.N("life"), f.D("date"), f.N("salv"), f.S("cat"), Session.Name, f.S("notes")); return Task.CompletedTask; }); d2.Body.Children.Add(f); d2.Body.Children.Add(prev); if (await ShowForm(d2)) { Say($"اتسجّل الأصل برقم {num}"); p.Reload(); }
        }
        p = new(this, "الأصول الثابتة والإهلاك", "سجل الأصول + إهلاك القسط الثابت + مجمع الإهلاك وصافي القيمة الدفترية", Purple, "الأصول الثابتة", Ui.Btn("➕ أصل جديد", "primary", New), Refresh(() => p)); p.Search("بحث برقم / اسم الأصل…"); var until = p.AddFilter("الإهلاك محسوب حتى:", Ui.DateBox(null)); until.SelectedDateChanged += (_, _) => p.Reload(); p.FilterRow();
        p.View(Ui.Btn("🗙 استبعاد المحدد", "", async () => { if (Need(p, "اختار أصل من الجدول الأول عشان تستبعده.") is not { } r) return; var why = await Prompt("استبعاد أصل", "سبب الاستبعاد:"); if (why != null) Do(p, () => $"اتستبعد الأصل {Fin.DisposeAsset(r.L("id"), why, Session.Name)} ✓"); })); var t = p.Table(new[] { FinPage.S("رقم", 80, "number"), FinPage.S("اسم الأصل", 220, "name"), FinPage.S("التصنيف", 160, "category"), FinPage.S("تاريخ الشراء", 110, "purchase_date"), FinPage.M("التكلفة", 120, "cost"), FinPage.S("العمر (سنة)", 90, "life_years", "c"), FinPage.M("الإهلاك الشهري", 120, "monthly"), FinPage.M("مجمع الإهلاك", 130, "accumulated"), FinPage.M("القيمة الدفترية", 130, "book") });
        p.Reload = () => { p.Fill(t, Fin.Assets(until.Val(), p.Query)); var a = Fin.Assets(until.Val()); Ui.Kpis(p.Kpi, ("عدد الأصول", $"{a.Count:N0}", Primary), ("إجمالي التكلفة", Ui.Money(a.Sum(r => r.D("cost"))), Purple), ("مجمع الإهلاك", Ui.Money(a.Sum(r => r.D("accumulated"))), "#CA8A04"), ("صافي القيمة الدفترية", Ui.Money(a.Sum(r => r.D("book"))), "#16A34A")); }; p.Reload(); return p;
    }
    Control FinJournal()
    {
        FinPage p = null!; var f = new Fields(2); f.Date("date", "التاريخ"); f.Text("desc", "البيان", ph: "بيان القيد (مثلاً: تسوية رصيد / إثبات مصروف…)"); f.ColumnDefinitions[0].Width = new GridLength(200); var g = LinesGrid.Journal(); var tot = Ui.Text("", 14, bold: true); g.Changed = () => { double a = g.Sum("debit"), b = g.Sum("credit"); bool ok = Math.Abs(a - b) < .01 && a > 0; tot.Text = ok ? $"مدين {Fin.M(a)}  =  دائن {Fin.M(b)}   ✓ متوازن" : $"مدين {Fin.M(a)}   دائن {Fin.M(b)}   (فرق {Ui.Money(Fin.R(a - b))})"; tot.Foreground = Ui.C(ok ? "#16A34A" : Red); };
        void New() { g.Reset(0); g.Reset(2); ((TextBox)f.Ctl["desc"]).Text = ""; ((CalendarDatePicker)f.Ctl["date"]).SelectedDate = DateTime.Today; } New(); p = new(this, "قيود اليومية (دفتر اليومية العام)", "قيد يدوي متوازن — إجمالي المدين لازم يساوي إجمالي الدائن — بيظهر في الأستاذ العام وميزان المراجعة", Teal, "قيود اليومية", Ui.Btn("قيد جديد", "", New), Refresh(() => p));
        p.Root.Children.Add(Card(new StackPanel { Children = { f, GridBar(g, "➕ سطر", tot), new Border { Height = 9 }, Ui.Btn("💾 حفظ القيد", "primary", () => Do(p, () => { string n = Fin.AddJournalEntry(f.S("desc"), g.Lines().Select(l => new Fin.JLine(l.S("account"), l.S("sub"), l.N("debit"), l.N("credit"), l.S("notes"))), Session.Name, f.D("date")); New(); return $"اتسجّل القيد برقم {n}"; })) } })); p.Root.Children.Add(Ui.Text("القيود المسجّلة:", 14.5, bold: true));
        void Preview(long id) => Safe(async () => { var e = Fin.JournalEntry(id); if (e == null) { Say("القيد مش موجود"); return; } var sb = new System.Text.StringBuilder(); sb.AppendLine($"قيد {e.Number} — {e.Date:dd/MM/yyyy} — {(e.Description == "" ? "—" : e.Description)}   (الحالة: {e.Status})"); sb.AppendLine(); sb.AppendLine("الحساب | الحساب الفرعي | مدين | دائن | ملاحظات"); foreach (var l in e.Lines) sb.AppendLine($"{(string)l["account"]!} | {((string)l["sub"]! == "" ? "—" : (string)l["sub"]!)} | {((double)l["debit"]! > 0 ? Fin.M((double)l["debit"]!) : "—")} | {((double)l["credit"]! > 0 ? Fin.M((double)l["credit"]!) : "—")} | {((string)l["notes"]! == "" ? "—" : (string)l["notes"]!)}"); sb.AppendLine(); sb.Append($"الإجمالي: مدين {Fin.M(e.Total)} = دائن {Fin.M(e.Total)}"); await InfoAsync(sb.ToString()); });
        void Reverse() { if (Need(p, "اختار قيد من القايمة الأول.") is not { } r) return; Safe(async () => { var e = Fin.JournalEntry(r.L("id")); if (e == null) { Say("القيد مش موجود"); return; } if (!Session.Has("cashbox")) { Say("مالكش صلاحية عمل قيد عكسي"); return; } if (await Ask($"عمل قيد عكسي للقيد {e.Number}؟\n(هيتعمل قيد جديد بمدين/دائن معكوسين — القيد الأصلي مش هيتمسح)")) Do(p, () => $"اتعمل القيد العكسي برقم {Fin.ReverseJournalEntry(r.L("id"), Session.Name)}"); }); }
        p.Search("بحث برقم القيد / البيان…").Dates(30).FilterRow().View(Ui.Btn("👁 معاينة", "", () => { if (Need(p, "اختار قيد من القايمة الأول.") is { } r) Preview(r.L("id")); }), Ui.Btn("↩ قيد عكسي للمحدد", "", Reverse));
        var t = p.Table(new[] { FinPage.S("رقم القيد", 110, "number"), FinPage.S("التاريخ", 110, "date"), FinPage.S("البيان", 420, "description"), FinPage.M("الإجمالي", 140, "total"), FinPage.S("سجّله", 130, "user") }, new() { ActV(r => Preview(r.L("id"))) }, open: r => Preview(r.L("id"))); p.Reload = () => p.Fill(t, Fin.JournalList(p.D1, p.D2, p.Query)); p.Reload(); return p;
    }

    // ------------------------------------------------------------------ الخزنة والشيكات والبنوك
    Control FinCashbox()
    {
        FinPage p = null!; async void Move(string dir)
        {
            var f = new Fields(2); var am = f.Money("amount", "المبلغ"); f.Date("date", "التاريخ"); f.Select("acc", "التوجيه الحسابي", Db.AccountOptions().Select(o => o.Label).Prepend("— اختر التوجيه —")); f.Text("ref", "مرجع / إيصال"); f.Text("why", "البيان / السبب", ph: "سبب الحركة (مثال: إيداع في البنك / عهدة / إضافة رأس مال)", wide: true); var g = LinesGrid.Routing(); var tot = Ui.Text("", 13.5, Purple, true); g.Changed = () => { tot.Text = "الإجمالي: " + Ui.Money(g.Net); bool on = g.Routes().Count > 0; am.IsEnabled = !on; if (on) am.Value = (decimal)g.Net; }; g.Reset(0); string num = "";
            var d = new Form(dir == "وارد" ? "إيداع / إضافة كاش" : "سحب / إيداع بنك", 840, "حفظ", () => { var rt = g.Routes(); string a = f.S("acc"); if (a.StartsWith("—")) a = ""; if (a == "" && rt.Count > 0) a = rt[0].Sub != "" ? rt[0].Sub : rt[0].Main; num = Fin.AddCash(dir, rt.Count > 0 ? g.Net : f.N("amount"), f.S("why"), Session.Name, f.D("date"), f.S("ref"), a, rt); return Task.CompletedTask; }); d.Body.Children.Add(f); d.Body.Children.Add(Ui.Hint("توجيه متعدد السطور (اختياري) — لو استخدمته، المبلغ هيساوي مجموع صوافي السطور:")); d.Body.Children.Add(GridBar(g, "➕ سطر توجيه", tot)); if (await ShowForm(d)) { Say($"اتسجلت {num} ✓"); p.Reload(); }
        }
        var b = new List<Button>(); if (Session.Has("cashbox")) { b.Add(Ui.Btn("+ إيداع/إضافة كاش", "green", () => Move("وارد"))); b.Add(Ui.Btn("− سحب/إيداع بنك", "danger", () => Move("منصرف"))); } b.Add(Refresh(() => p)); p = new(this, "الخزنة", "الكاش الموجود فعلًا — بيزيد بالتحصيل النقدي، وبينقص بالمصروفات النقدي والسحب", Green, "كشف الخزنة", b.ToArray());
        p.Dates(7).FilterRow().View(Ui.Btn("🖨 إيصال احترافي (أصل + صورة)", "", () => { if (Need(p, "اختار حركة من الكشف الأول.") is not { } r) return; if (r.D("vin") == 0) { Say("الإيصال بيتطبع لحركة وارد (إيراد) بس."); return; } Doc(() => FinPrint.CashReceipt(r.S("ref"), r.S("date"), r.S("desc"), r.D("vin"), r.S("desc"))); }), p.PrintBtn("طباعة الكشف"));
        var t = p.Table(new[] { FinPage.S("التاريخ", 110, "date"), FinPage.S("المستند", 100, "ref"), FinPage.S("البيان", 420, "desc"), FinPage.F("وارد", 130, r => r.D("vin") == 0 ? "0.00" : Ui.Money(r.D("vin")), "m"), FinPage.M("منصرف", 130, "vout"), FinPage.M("الرصيد", 140, "bal") });
        p.Reload = () => { var L = Fin.CashLedger(p.D1 ?? Fin.FirstDate(), p.D2 ?? Fin.Today); p.Fill(t, L); Ui.Kpis(p.Kpi, ("الكاش في الخزنة الآن", Ui.Money(Fin.CashBalance()), Green), ("وارد الفترة", Ui.Money(L.Sum(r => r.D("vin"))), Primary), ("منصرف الفترة", Ui.Money(L.Sum(r => r.D("vout"))), Red), ("شيكات تحت التحصيل", Ui.Money(Fin.ChecksStats().DueAmount), Purple)); }; p.Reload(); return p;
    }
    /// <summary>PaymentDialog — إيصال تحصيل / شيك / تحويل.</summary>
    async void NewPayment(FinPage p, string method)
    {
        var f = new Fields(2); var cust = f.Combo("cust", "العميل", CustomerLabels, "", "اكتب اسم العميل أو كوده…"); var am = f.Money("amount", "المبلغ"); f.Date("date", "التاريخ"); var m = f.Select("method", "طريقة الدفع", Fin.Methods, method); f.Text("ref", "رقم المرجع", ph: "رقم الشيك / الإيصال / التحويل"); var bank = f.Combo("bank", "البنك", () => Banks.All, "", "اختار أو اكتب اسم البنك"); var due = f.Date("due", "استحقاق الشيك"); f.Text("notes", "ملاحظات"); f.AddCustom("payment"); var bal = Ui.Text("الرصيد الحالي: —", bold: true); var tf = Ui.Text("", 13, "#065F46", true); bool usd = false;
        void Sync() { due.IsEnabled = f.S("method") == "شيك"; bank.IsEnabled = f.S("method") != "نقدي"; } m.SelectionChanged += (_, _) => Sync(); Sync(); void Tf() => tf.Text = f.N("amount") > 0 ? Tafqeet.Of(f.N("amount"), usd ? "USD" : "EGP") : ""; am.ValueChanged += (_, _) => Tf();
        cust.Changed += () => { try { long id = FindCustomer(cust.Value, out var k); usd = k == "export"; var (b, l) = Fin.CustomerBalance(id); string c = usd ? "$" : "ج.م"; bal.Text = "الرصيد الحالي: " + (b >= 0 ? $"عليه {Fin.M(b)} {c}" : $"ليه رصيد دائن {Fin.M(-b)} {c}") + (l != 0 ? $"   (حد الائتمان {Fin.M(l)})" : ""); } catch (FinError) { bal.Text = "الرصيد الحالي: —"; } Tf(); };
        string num = ""; var d = new Form("إيصال تحصيل جديد", 660, "حفظ", () => { string mt = f.S("method"); num = Fin.AddPayment(FindCustomer(f.S("cust"), out _), f.N("amount"), Session.Name, f.D("date"), mt, f.S("ref"), mt == "نقدي" ? "" : f.S("bank"), mt == "شيك" ? f.D("due") : null, f.S("notes")); Fin.CfSave("payment", "payments", Fin.PaymentByNumber(num)!.L("id"), f.Custom()); return Task.CompletedTask; }); foreach (var x in new Control[] { f, bal, tf }) d.Body.Children.Add(x); if (!await ShowForm(d)) return; Say($"اتسجّل التحصيل {num} ✓"); p.Reload(); if (await Ask($"اتسجّل التحصيل {num} ✓\nتطبع الإيصال دلوقتي؟", "تحصيل جديد")) Doc(() => FinPrint.Receipt(num));
    }
    static FinPage.Col[] WithCustom(string entity, FinPage.Col[] cols) => cols.Concat(Fin.CfDefs(entity).Select(d => new FinPage.Col(d.Label, 120, r => r["cf"] is Dictionary<string, string> v ? v.GetValueOrDefault(d.Label, "") : ""))).ToArray(); static void PutCustom(string entity, string table, List<Row> rows) { var v = Fin.CfValues(entity, table); foreach (var r in rows) r["cf"] = v.GetValueOrDefault(r.L("id")); }
    static readonly string[] PayHead = { "التاريخ", "اسم العميل", "الرقم الضريبي", "المبلغ", "طريقة الدفع", "المرجع", "البنك", "التوجيه الحسابي", "ملاحظات" }; static readonly object[] PayEx = { "2026-12-19", "اسلام السيد حسن", "", 80000, "نقدي", "94695", "", "حساب العملاء", "" }; static readonly string[] PayNotes = { "المبلغ واسم العميل إجباريين. لو العميل مش موجود بيتضاف تلقائياً.", "التاريخ بصيغة DD/MM/YYYY." };
    Control FinChecks()
    {
        bool can = Session.Has("checks"); FinPage p = null!; var b = new List<Button>(); if (Session.Has("collections")) b.Add(Ui.Btn("➕ شيك وارد", "green", () => NewPayment(p, "شيك"))); b.Add(Refresh(() => p)); p = new(this, "الشيكات", "كل الشيكات اللي اتسجّلت في التحصيل — تنبيه قبل الاستحقاق، وعلّم الشيك «تحصّل» أو «ارتد»", Purple, "الشيكات", b.ToArray());
        p.Search("بحث برقم الشيك / العميل / البنك…"); var st = p.AddFilter("", new ComboBox { ItemsSource = new[] { "تحت التحصيل", "محصّلة", "مرتدة", "الكل" }, SelectedIndex = 0 }); st.SelectionChanged += (_, _) => p.Reload(); p.FilterRow(); var tools = new List<Button>();
        if (can)
        {
            tools.Add(Ui.Btn("✓ تحصّل", "green", async () => { if (Need(p, "اختار الشيك الأول") is { } r && await Ask($"تعليم شيك {(r.S("ref") != "" ? r.S("ref") : r.S("number"))} بمبلغ {Fin.M(r.D("amount"))} إنه اتحصّل؟")) Do(p, () => { Fin.SetCheck(r.L("id"), "محصّل", Session.Name); return "اتحصّل ✓"; }); }));
            tools.Add(Ui.Btn("✗ ارتد (يرجع على العميل)", "danger", async () => { if (Need(p, "اختار الشيك الأول") is not { } r) return; var why = await Prompt("شيك مرتد", $"سبب ارتداد شيك {(r.S("ref") != "" ? r.S("ref") : r.S("number"))} ({Fin.M(r.D("amount"))})؟"); if (why == null) return; if (why.Trim() == "") { Say("اكتب سبب الارتداد"); return; } Do(p, () => { Fin.SetCheck(r.L("id"), "مرتد", Session.Name, why); return "اتعلّم مرتد — والمبلغ رجع على العميل."; }); }));
            tools.AddRange(ImportBtns(p, "وارد الشيكات", (f, a) => Fin.ImportPayments(f, a, "شيك"), new[] { "اسم العميل", "الرقم الضريبي", "رقم الشيك", "المبلغ", "البنك الساحب", "تاريخ الاستلام", "تاريخ الاستحقاق", "ملاحظات" }, new object[] { "حسين رمضان", "", "123456", 100000, "", "2026-12-19", "2026-06-17", "" }, new[] { PayNotes[0], "كل الشيكات بتدخل حالة «تحت التحصيل». التواريخ بصيغة DD/MM/YYYY." }));
        }
        p.View(tools.ToArray()); static string Days(Row r) => r["days"] == null ? "—" : r.L("days") is var d && d == 0 ? "النهارده" : d < 0 ? $"فات {-d} يوم" : $"باقي {d} يوم"; var t = p.Table(WithCustom("payment", new[] { FinPage.S("رقم الشيك", 120, "ref", "b"), FinPage.S("رقم الإيصال", 100, "number"), FinPage.S("العميل", 240, "customer"), FinPage.M("المبلغ", 120, "amount"), FinPage.S("البنك", 150, "bank"), FinPage.S("تاريخ الاستحقاق", 120, "due"), FinPage.F("باقي", 110, Days), FinPage.S("الحالة", 130, "state", "s"), FinPage.S("تاريخ التسجيل", 120, "date") }));
        p.Reload = () => { var rows = Fin.Checks(new[] { "due", "cashed", "bounced", "" }[Math.Max(0, st.SelectedIndex)], q: p.Query); PutCustom("payment", "payments", rows); p.Fill(t, rows); var s = Fin.ChecksStats(); p.Sum.Text = $"{rows.Count:N0} شيك"; Ui.Kpis(p.Kpi, ("تحت التحصيل (ج.م)", Ui.Money(s.DueAmount), Purple), ("فات ميعادها", $"{s.Overdue:N0}", Red), ("خلال 7 أيام", $"{s.Soon:N0}", Amber)); }; p.Reload(); return p;
    }
    Control FinMoney(bool bank)
    {
        string title = bank ? "المقبوضات البنكية" : "وارد الصندوق - عملاء آجل", color = bank ? Primary : "#0D9488"; FinPage p = null!; var b = new List<Button>(); if (Session.Has("collections")) b.Add(Ui.Btn("➕ تحصيل جديد", "green", () => NewPayment(p, bank ? "تحويل بنكي" : "نقدي"))); b.Add(Refresh(() => p)); p = new(this, title, bank ? "تحصيل العملاء بتحويل أو إيداع بنكي (مش بيدخل الخزنة النقدي)" : "التحصيل النقدي من العملاء — بيقلّل مديونيتهم", color, title, b.ToArray());
        p.Search("بحث…").Dates(30).FilterRow().View(new[] { Ui.Btn("🖨 إيصال احترافي (أصل + صورة)", "", () => { if (Need(p, "اختار حركة من الجدول الأول عشان تطبع إيصالها.") is { } r) Doc(() => FinPrint.CashReceipt(r.S("number"), r.S("date"), r.S("party"), r.D("amount"), r.S("notes") != "" ? r.S("notes") : "تحصيل " + r.S("method"))); }) }.Concat(ImportBtns(p, title, (f, a) => Fin.ImportPayments(f, a, bank ? "تحويل بنكي" : ""), PayHead, PayEx, PayNotes)).Append(p.PrintBtn()).ToArray());
        var cols = new List<FinPage.Col> { FinPage.S("المستند", 100, "number"), FinPage.S("التاريخ", 100, "date"), FinPage.S("العميل", bank ? 300 : 340, "party") }; if (bank) cols.Add(FinPage.S("البنك", 160, "bank")); cols.Add(FinPage.S(bank ? "مرجع التحويل" : "مرجع", 130, "ref")); cols.Add(FinPage.M("المبلغ", 130, "amount")); var t = p.Table(WithCustom("payment", cols.ToArray()));
        p.Reload = () => { var rows = bank ? Fin.BankReceipts(p.D1, p.D2, p.Query) : Fin.CreditCashReceipts(p.D1, p.D2, p.Query); PutCustom("payment", "payments", rows); p.Fill(t, rows); string s = Ui.Money(rows.Sum(r => r.D("amount"))); Ui.Kpis(p.Kpi, ("الإجمالي", s, color), ("عدد الحركات", $"{rows.Count:N0}", Primary)); p.Sum.Text = $"{rows.Count:N0} حركة — {s} ج.م"; }; p.Reload(); return p;
    }
    Control FinBankDeposits()
    {
        FinPage p = null!; async void Move(string dir) { var f = new Fields(2); f.Combo("bank", "البنك", () => Banks.All.Concat(Fin.BankBalances().Select(b => b.Bank)).Distinct()); f.Money("amount", "المبلغ"); f.Text("acc", "رقم الحساب البنكي"); f.Date("date", "التاريخ"); f.Text("ref", "رقم الإشعار / مرجع"); f.Text("notes", "ملاحظات"); string num = ""; var d = new Form($"{dir} بنكي — " + (dir == "إيداع" ? "خزنة ← بنك" : "بنك ← خزنة"), 600, "حفظ", () => { num = Fin.AddBankDeposit(f.S("bank"), f.N("amount"), Session.Name, f.D("date"), f.S("acc"), f.S("ref"), f.S("notes"), dir); return Task.CompletedTask; }); d.Body.Children.Add(f); d.Body.Children.Add(Ui.Hint("الإيداع بيقلّل الخزنة النقدي ويزوّد رصيد البنك. السحب العكس.")); if (await ShowForm(d)) { Say($"اتسجّلت {num} ✓"); p.Reload(); } }
        p = new(this, "الإيداعات البنكية", "تحويل النقدية بين الخزنة والبنك + متابعة رصيد كل بنك.", Primary, "الإيداعات البنكية", Session.Has("finance") ? new[] { Ui.Btn("⬆ إيداع (خزنة ← بنك)", "green", () => Move("إيداع")), Ui.Btn("⬇ سحب (بنك ← خزنة)", "amber", () => Move("سحب")) } : Array.Empty<Button>()); p.Search("بحث بالبنك / المرجع…").FilterRow().View();
        var t = p.Table(new[] { FinPage.S("رقم", 90, "number"), FinPage.S("التاريخ", 100, "date"), FinPage.S("البنك", 200, "bank"), FinPage.S("النوع", 80, "direction"), FinPage.M("المبلغ", 120, "amount"), FinPage.S("رقم الحساب", 120, "account_no"), FinPage.S("المرجع", 110, "ref"), FinPage.S("حركة الخزنة", 110, "cash"), FinPage.S("بواسطة", 100, "by") });
        p.Reload = () => { p.Fill(t, Fin.BankMoves(p.Query)); var b = Fin.BankBalances(); var k = new List<(string, string, string)> { ("إجمالي رصيد البنوك", b.Sum(x => x.Balance).ToString("N0"), Primary) }; k.AddRange(b.Take(3).Select(x => (x.Bank, (x.Balance < 0 ? "\u200E" : "") + x.Balance.ToString("N0"), x.Balance >= 0 ? Green : Red))); while (k.Count < 4) k.Add(("—", "0", "#94A3B8")); Ui.Kpis(p.Kpi, k.ToArray()); }; p.Reload(); return p;
    }

    // ------------------------------------------------------------------ حسابات العملاء والمبيعات
    Control FinCustBalances()
    {
        FinPage p = null!; p = new(this, "حسابات العملاء وكشف الحركات", "كل العملاء بأرصدتهم (مدين الفواتير / دائن التحصيلات / صافي الرصيد) — اضغط «كشف» لحركات أي عميل", Primary, "أرصدة العملاء", Refresh(() => p));
        async void Open(Row c) { var a = Fin.FirstDate(); var d = new Form("كشف حساب: " + c.S("name"), 1180, "", null); var q = new FinPage(this, c.S("name"), $"من {a:dd/MM/yyyy} إلى {Fin.Today:dd/MM/yyyy}", Primary, "كشف حساب العميل - " + c.S("name")); q.Tools.Children.Add(q.PrintBtn("🖨 طباعة")); q.Tools.IsVisible = true; q.Height = 520; var t2 = q.Table(LedgerCols("doc")); var (rows, fin) = Fin.CustomerStatement(c.L("id"), a, Fin.Today); q.Fill(t2, rows); d.Body.Children.Add(q); d.Body.Children.Add(Ui.Text("الرصيد النهائي: " + Ui.Money(fin), 15, bold: true)); await ShowForm(d); }
        p.Search("بحث بالاسم / الكود / الرقم الضريبي…").FilterRow().View(); var t = p.Table(new[] { FinPage.S("العميل", 290, "name"), FinPage.S("الكود", 90, "code"), FinPage.M("مدين (فواتير)", 140, "debit"), FinPage.M("دائن (سدادات)", 140, "credit"), FinPage.M("صافي الرصيد", 150, "net"), FinPage.S("العملة", 70, "cur"), FinPage.S("الموقف", 120, "status", "s") }, new() { ("👁", "#0EA5A4", "كشف الحساب", Open) }, open: Open);
        p.Reload = () => { var (rows, k) = Fin.AllCustomerBalances(p.Query); p.Fill(t, rows); Ui.Kpis(p.Kpi, ("مدين السوق (فواتير)", Ui.Money(k.D("debit")), Primary), ("دائن الفترة (تحصيلات)", Ui.Money(k.D("credit")), Green), ("صافي رصيد السوق", Ui.Money(k.D("net")) + (k.L("usd_count") > 0 ? $"  +  $ {Ui.Money(k.D("usd_net"))}" : ""), Red), ("العملاء النشطين", $"{k.L("active")} من {k.L("count")}", Purple)); }; p.Reload(); return p;
    }
    Control FinCustStatement()
    {
        var p = new FinPage(this, "كشف حساب العملاء", "اختار العميل وشوف فواتيره ومرتجعاته وتحصيلاته والرصيد", Primary, "كشف حساب العميل"); var c = p.AddFilter("العميل", new Ui.Combo(() => Fin.Customers(true).Select(x => x.Label), "", "اكتب اسم العميل…", "اختيار العميل") { Width = 360 }); p.Dates(90).FilterRow().View(Ui.Btn("عرض", "primary", () => p.Reload()), Ui.Btn("📜 شهادة مسحوبات", "", () => Safe(() => CustCertForm(c.Value))), p.PrintBtn(sub: () => c.Value)); var t = p.Table(LedgerCols("doc")); var end = Ui.Text("", 15, bold: true); p.Root.Children.Add(end); p.Root.Children.Remove(p.Kpi); c.Live(() => p.Reload());
        p.Reload = () => { p.Warn.IsVisible = false; if (c.Value == "") return; try { long id = FindCustomer(c.Pick, out _, true); var (rows, f) = Fin.CustomerStatement(id, p.D1 ?? Fin.FirstDate(), p.D2 ?? Fin.Today); p.Fill(t, rows); end.Text = "الرصيد النهائي: " + Ui.Money(f); } catch (FinError e) { int n = Fin.Customers(true).Count(x => x.Label.Hit(c.Value)); p.Warn.Text = n > 1 ? $"فيه {n} عميل بالكلام ده — اختار من القايمة أو دوس Enter" : e.Message; p.Warn.IsVisible = true; p.Fill(t, Array.Empty<Row>()); end.Text = ""; } }; return p;
    }
    Control FinSupStatement()
    {
        FinPage p = null!; p = new(this, "كشف حساب الموردين", "حركة أي مورد — فواتير الشراء (علينا) والمدفوعات (دفعنا) ورصيده الجاري", "#B45309", "كشف حساب المورد", Refresh(() => p)); var L = Fin.Suppliers(); var c = p.AddFilter("المورد:", new Ui.Combo(() => L.Select(x => x.S("name")), L.Count > 0 ? L[0].S("name") : "", "اكتب اسم المورد (F2)", "اختيار المورد") { Width = 340 }); c.Live(() => p.Reload()); int Sx() { string v = c.Pick; return L.FindIndex(x => x.S("name").Trim() == v); } p.Dates(0, true).FilterRow().View(); var t = p.Table(LedgerCols("ref", "مدين (دفعنا)", "دائن (علينا)"));
        p.Reload = () => { int si = Sx(); var rows = si < 0 ? new List<Row>() : Fin.SupplierStatement(L[si].L("id"), p.D1, p.D2); p.Fill(t, rows); Ui.Kpis(p.Kpi, ("إجمالي المشتريات", Ui.Money(rows.Sum(r => r.D("credit"))), "#B45309"), ("إجمالي المدفوع", Ui.Money(rows.Sum(r => r.D("debit"))), Primary), ("الرصيد (علينا للمورد)", Ui.Money(rows.LastOrDefault()?.D("bal") ?? 0), Red)); }; p.Reload(); return p;
    }
    Control FinSalesAccount()
    {
        FinPage p = null!; p = new(this, "حساب المبيعات", "كل فاتورة نهائية بتترحّل تلقائيًا لحساب المبيعات (الطرف الدائن من القيد) — صافي المبيعات دائن، وضريبة القيمة المضافة حساب منفصل", Primary, "حساب المبيعات", Refresh(() => p)); p.Search("بحث برقم الفاتورة / العميل…").Dates(0).FilterRow().View(); var t = p.Table(new[] { FinPage.S("رقم الفاتورة", 110, "number"), FinPage.S("التاريخ", 100, "date"), FinPage.S("العميل", 270, "customer"), FinPage.M("صافي المبيعات (دائن)", 160, "before_tax"), FinPage.M("ض.ق.م", 120, "vat"), FinPage.M("إجمالي الفاتورة", 140, "credit"), FinPage.S("نوع البيع", 90, "payment") });
        p.Reload = () => { var r = Fin.SalesAccountLedger(p.D1, p.D2, p.Query); p.Fill(t, r); Ui.Kpis(p.Kpi, ("صافي المبيعات (دائن)", Ui.Money(r.Sum(x => x.D("before_tax"))), Primary), ("ضريبة القيمة المضافة", Ui.Money(r.Sum(x => x.D("vat"))), Amber), ("إجمالي الفواتير", Ui.Money(r.Sum(x => x.D("credit"))), InkC), ("عدد الفواتير", $"{r.Count:N0}", Primary)); }; p.Reload(); return p;
    }
    Control FinWithdrawals()
    {
        FinPage p = null!; p = new(this, "حساب مسحوبات العملاء", "الفواتير الآجلة اللي العملاء سحبوها بالكراتين والأمتار والضريبة — وتفاصيل أصنافها", Teal, "مسحوبات العملاء", Refresh(() => p)); p.Search("بحث برقم الفاتورة / اسم العميل / الصنف…").Dates(30, true); var sc = p.AddFilter("", new ComboBox { ItemsSource = new[] { "الآجل فقط", "كل الفواتير" }, SelectedIndex = 0 }); sc.SelectionChanged += (_, _) => p.Reload(); p.FilterRow().View(p.PrintBtn());
        var t = p.Table(new[] { FinPage.S("رقم الفاتورة", 120, "number"), FinPage.S("التاريخ", 100, "date"), FinPage.S("اسم العميل", 240, "customer"), FinPage.N("الكراتين", 90, "boxes"), FinPage.Q3("الأمتار م²", 100, "meters"), FinPage.M("الإجمالي قبل الضريبة", 150, "before_tax"), FinPage.M("الضريبة 14%", 120, "vat"), FinPage.M("الصافي شامل الضريبة", 160, "net"), FinPage.S("الدفع", 80, "payment") }, tab: "فواتير المبيعات");
        var i = p.Table(new[] { FinPage.S("رقم الفاتورة", 110, "number"), FinPage.S("التاريخ", 110, "date"), FinPage.S("اسم العميل والرقم الضريبي", 230, "customer"), FinPage.S("كود الصنف", 120, "code"), FinPage.S("اسم الصنف", 200, "name"), FinPage.S("المقاس", 80, "size"), FinPage.S("الفرز", 80, "sorting"), FinPage.N("الكراتين", 80, "boxes"), FinPage.Q3("الأمتار م²", 90, "qty"), FinPage.M("السعر", 90, "price"), FinPage.M("القيمة قبل الضريبة", 130, "net"), FinPage.M("ض.ق.م 14%", 100, "vat"), FinPage.M("الإجمالي شامل الضريبة", 150, "total"), FinPage.S("المصدر", 110, "source") }, tab: "تفاصيل أصناف الفواتير");
        p.Reload = () => { bool cr = sc.SelectedIndex == 0; var r = Fin.CustomerWithdrawals(p.D1, p.D2, p.Query, cr); p.Fill(t, r); p.Fill(i, Fin.CustomerInvoiceItems(p.D1, p.D2, p.Query, cr)); string net = Ui.Money(r.Sum(x => x.D("net"))); Ui.Kpis(p.Kpi, ("إجمالي الفواتير الآجلة", $"{r.Count:N0}", Primary), ("الصافي شامل الضريبة", net, Green), ("الإجمالي قبل الضريبة", Ui.Money(r.Sum(x => x.D("before_tax"))), "#0369A1"), ("إجمالي الأمتار م²", Ui.Money(r.Sum(x => x.D("meters"))), Purple)); p.Sum.Text = $"{r.Count:N0} فاتورة — صافي {net} ج.م"; }; p.Reload(); return p;
    }

    // ------------------------------------------------------------------ الموردين والمشتريات
    Control FinSuppliers(bool accounts)
    {
        FinPage p = null!; async void Edit(Row? r)
        {
            var f = new Fields(2); foreach (var (k, l) in new[] { ("name", "اسم المورد الرسمي"), ("tax_id", "الرقم الضريبي"), ("reg_no", "السجل التجاري") }) f.Text(k, l, r?.S(k) ?? ""); f.Select("category", "تصنيف التوريد", Fin.SupCategories, r?.S("category") is { Length: > 0 } c ? c : "خام"); foreach (var (k, l) in new[] { ("activity", "النشاط"), ("contact", "مسؤول الاتصال"), ("phone", "الهاتف / الموبايل"), ("governorate", "المحافظة") }) f.Text(k, l, r?.S(k) ?? ""); f.Money("opening", "رصيد افتتاحي (علينا)", r?.D("opening") ?? 0, -1e9, 1e9); f.Check("active", "مفعّل", r?.B("active") ?? true); f.AddCustom("supplier", r?["cf"] as Dictionary<string, string>);
            var d = new Form("بيانات المورد", 640, "💾 حفظ", () => { long id = Fin.SaveSupplier(new[] { "name", "tax_id", "reg_no", "category", "activity", "contact", "phone", "governorate" }.ToDictionary(k => k, f.S), f.N("opening"), f.B("active"), r?.L("id") ?? 0); Fin.CfSave("supplier", "suppliers", id, f.Custom()); return Task.CompletedTask; }); d.Body.Children.Add(f); if (await ShowForm(d)) { Say("اتحفظ المورد ✓"); p.Reload(); }
        }
        async void Pay() { if (Need(p, "اختار مورد الأول.") is not { } r) return; var f = new Fields(2); f.Money("amount", "المبلغ"); f.Date("date", "التاريخ"); f.Select("method", "طريقة الدفع", new[] { "نقدي", "بنك", "شيك" }); f.Text("ref", "مرجع"); f.Text("notes", "ملاحظات", wide: true); string num = "", okp = ""; double due = r.D("balance"); var d = new Form("دفعة لمورد: " + r.S("name"), 560, "حفظ", () => { if (f.N("amount") > Math.Max(0, due) + .005 && okp != Fin.M(f.N("amount"))) { okp = Fin.M(f.N("amount")); throw new FinError($"⚠ المبلغ أكبر من المستحق للمورد ({Fin.M(due)}) — الزيادة هتبقى لينا عنده. لو متأكد دوس «حفظ» تاني."); } num = Fin.PaySupplier(r.L("id"), f.N("amount"), Session.Name, f.D("date"), f.S("method"), f.S("ref"), f.S("notes")); return Task.CompletedTask; }); d.Body.Children.Add(Ui.Hint($"الرصيد علينا للمورد: {Fin.M(due)} ج.م")); d.Body.Children.Add(f); if (await ShowForm(d)) { Say($"اتسجّلت الدفعة {num} ✓"); p.Reload(); } }
        p = new(this, accounts ? "دليل وحسابات الموردين" : "سجل الموردين الموحّد", accounts ? "إدارة بيانات الموردين وأرقام التسجيل الضريبي وتصنيفات التوريد لمخازن الشركة" : "الدليل المركزي الشامل لجميع موردي المصنع (قطع غيار • خامات • زيوت • تعبئة • خدمات)", Navy, "سجل الموردين", Ui.Btn("➕ إضافة مورد جديد", "primary", () => Edit(null))); p.Search("اكتب اسم المورد، الكود أو الرقم الضريبي…"); var cat = p.AddFilter("التصنيف", new ComboBox { ItemsSource = Fin.SupCategories.Prepend("الكل").ToList(), SelectedIndex = 0 }); cat.SelectionChanged += (_, _) => p.Reload(); p.FilterRow();
        var tools = new List<Button> { Ui.Btn("✏️ تعديل", "", () => { if (Need(p, "اختار مورد الأول.") is { } r) Edit(r); }) }; if (accounts) tools.Add(Ui.Btn("💵 دفعة لمورد", "green", Pay));
        tools.AddRange(ImportBtns(p, "سجل الموردين", Fin.ImportSuppliers, new[] { "اسم المورد", "الرقم الضريبي", "الكود", "السجل التجاري", "التصنيف", "النشاط", "المحافظة", "العنوان", "الهاتف", "مسؤول الاتصال", "رصيد افتتاحي", "الحالة" }, new object[] { "المتحدة للتوريدات العمومية", "625800214", "208", "", "زيوت", "توريد زيوت ومحروقات", "القاهرة", "", "01000000000", "عمرو عاشور", 0, "نشط" }, new[] { "اسم المورد إجباري. لو الرقم الضريبي (أو الاسم) موجود بيتحدّث، ولو جديد بيتضاف.", "التصنيف: خام / قطع غيار / زيوت / تعبئة / خدمات.", "الحالة: نشط أو معطل." }, new() { ["الحالة"] = new[] { "نشط", "معطل" }, ["التصنيف"] = Fin.SupCategories })); p.View(tools.ToArray());
        var t = p.Table(WithCustom("supplier", new[] { FinPage.S("الكود", 70, "code"), FinPage.S("اسم المورد الرسمي", 240, "name"), FinPage.S("الرقم الضريبي", 110, "tax_id"), FinPage.S("السجل التجاري", 100, "reg_no"), FinPage.S("التصنيف", 90, "category"), FinPage.S("النشاط", 140, "activity"), FinPage.S("مسؤول الاتصال", 130, "contact"), FinPage.S("الهاتف", 110, "phone"), FinPage.S("المحافظة", 90, "governorate"), FinPage.M("الرصيد علينا", 120, "balance"), FinPage.F("الحالة", 95, r => r.B("active") ? "مفعّل" : "موقوف", "s") }), open: Edit);
        p.Reload = () => { var rows = Fin.Suppliers(p.Query, category: cat.SelectedIndex > 0 ? (string)cat.SelectedItem! : ""); PutCustom("supplier", "suppliers", rows); p.Fill(t, rows); var s = Fin.SupplierStats(); Ui.Kpis(p.Kpi, ("إجمالي الموردين", $"{s.Total:N0}", Navy), ("الموردين المفعّلين", $"{s.Active:N0}", Green), ("قطع غيار", $"{s.By["قطع غيار"]:N0}", Red), ("خامات ومواد أولية", $"{s.By["خام"]:N0}", Amber), ("زيوت ومحروقات", $"{s.By["زيوت"]:N0}", "#0E7490"), ("تعبئة وتغليف", $"{s.By["تعبئة"]:N0}", Teal)); }; p.Reload(); return p;
    }
    Control FinPurchases(string kind)
    {
        FinPage p = null!; async void New()
        {
            var sup = Fin.Suppliers(activeOnly: true); string Lb(Row s) => $"{s.S("name")}  — {s.S("code")}"; var rates = Fin.AllDealRates(); var f = new Fields(2); f.Combo("sup", "المورد", () => sup.Select(Lb), "", "اختار المورد من القائمة أو اكتب اسم مورد جديد…"); f.Add("no", "رقم الإذن", Ui.Hint("يتولّد تلقائيًا عند الحفظ (PU-تسلسلي)"), () => ""); f.Text("ref", "رقم الفاتورة", ph: "رقم فاتورة المورد (اختياري)"); f.Date("date", "تاريخ الاستلام"); var deal = f.Combo("deal", "طبيعة التعامل", () => rates.Select(r => r.Key), rates[0].Key);
            var g = LinesGrid.Purchase(); var x = new Fields(2); var vat = x.Money("vat", "ض.ق.م %", 14, 0, 100, "0.##"); var wht = x.Money("wht", "خصم أ.ت.ص (نموذج 41) %", rates[0].Value, 0, 100, "0.####"); var tot = Ui.Text("", 13.5, bold: true); var tf = Ui.Text("", 13, "#065F46", true);
            void Calc() { double b = g.Lines().Sum(l => { bool gen = l.S("code") is "" or "0"; double q = l.N("qty"); return (q != 0 ? q : gen ? 1 : 0) * l.N("unit_cost"); }), v = Fin.R(b * x.N("vat") / 100), w = Fin.R(b * x.N("wht") / 100), n = Fin.R(b + v - w); tot.Text = $"قبل الضريبة {Fin.M(b)}  +  ض.ق.م {Fin.M(v)}  −  خصم {Fin.M(w)}  =  صافي {Fin.M(n)} ج.م"; tf.Text = "التفقيط: " + Tafqeet.Of(n, "EGP"); } g.Changed = Calc; vat.ValueChanged += (_, _) => Calc(); wht.ValueChanged += (_, _) => Calc(); deal.Changed += () => { foreach (var r in rates) if (r.Key == deal.Value) wht.Value = (decimal)r.Value; Calc(); }; g.Reset(1);
            string num = ""; var d = new Form($"إذن إضافة — {PurTitles[kind]}", 860, "💾 حفظ الإذن", () =>
            {
                string who = f.S("sup"); if (who == "") throw new FinError("اختار المورد من القائمة أو اكتب اسمه"); var L = g.Lines().Where(l => !(l.S("code") is "" or "0") || l.N("qty") > 0 || l.N("unit_cost") > 0).Select(l => new Fin.PLine(l.S("code"), l.S("name"), l.N("qty"), l.N("unit_cost"))).ToList(); if (L.Count == 0) throw new FinError("ضيف سطر واحد على الأقل");
                var hit = sup.FirstOrDefault(s => Lb(s) == who) ?? Fin.Suppliers().FirstOrDefault(s => s.S("name").Trim() == who); long sid = hit?.L("id") ?? Fin.SaveSupplier(new() { ["name"] = who, ["category"] = Fin.SupCategories.Contains(kind) ? kind : "خام" }, 0, true); num = Fin.AddPurchase(sid, L, Session.Name, f.D("date"), f.S("ref"), "", kind, f.S("deal"), x.N("vat"), x.N("wht")); Fin.RememberDeal(f.S("deal"), x.N("wht")); return Task.CompletedTask;
            }); async void PickItems() { var it = Fin.ItemsOfKind(kind); if (it.Count == 0) { Say("مفيش أصناف مسجّلة في المخزن ده لسه."); return; } var pk = new Picker("اختر صنف — " + PurTitles[kind], it.Select(i => ($"{i.Code} — {i.Name}", false)).ToList(), true); await pk.ShowDialog(d); foreach (int i in pk.Chosen) g.PutCode(it[i].Code); Calc(); }
            d.KeyDown += (_, e) => { if (e.Key == Key.F2 && !e.Handled) { e.Handled = true; PickItems(); } }; d.Body.Children.Add(f); d.Body.Children.Add(GridBar(g, "➕ سطر", Ui.Text(""), Ui.Btn("📋 اختر صنف (F2)", "primary", PickItems))); d.Body.Children.Add(Ui.Hint("كود الصنف: دوس F2 تختار من أصناف المخزن، أو اكتب كود جديد (هيتضاف تلقائي)، أو سيبه فاضي / 0 = بند بدون صنف.")); foreach (var c in new Control[] { x, tot, tf }) d.Body.Children.Add(c); if (await ShowForm(d)) { Say($"تم حفظ إذن الإضافة رقم {num}"); p.Reload(); }
        }
        void Preview(Row r) => Safe(async () => { var sb = new System.Text.StringBuilder(); sb.AppendLine($"إذن إضافة {r.S("number")} — {r.S("supplier")}"); sb.AppendLine(); sb.AppendLine($"رقم فاتورة المورد: {(r.S("ref") == "" ? "—" : r.S("ref"))}"); sb.AppendLine($"التاريخ: {r.S("date")}"); sb.AppendLine($"الرقم الضريبي: {(r.S("supplier_tax") == "" ? "—" : r.S("supplier_tax"))}"); sb.AppendLine($"المبلغ قبل الضريبة: {Fin.M(r.D("before_tax"))}"); sb.AppendLine($"ض.ق.م: {Fin.M(r.D("vat"))}"); sb.AppendLine($"الخصم أ.ت.ص (نموذج 41): {Fin.M(r.D("wht"))}"); sb.AppendLine($"صافي المستحق: {Fin.M(r.D("total"))}"); sb.AppendLine($"عدد الأصناف: {r.L("items")}"); sb.Append($"الحالة: {r.S("status")}"); await InfoAsync(sb.ToString()); });
        p = new(this, "يومية مشتريات " + PurTitles[kind], "تسجيل ومتابعة فواتير المشتريات واحتساب ض.ق.م والخصم أ.ت.ص (نموذج 41)", Navy, "مشتريات " + kind, Ui.Btn("➕ إذن إضافة جديد", "primary", New)); p.Dates(0, true).FilterRow();
        p.View(new[] { Ui.Btn("👁 معاينة الفاتورة", "", () => { if (Need(p, "اختار فاتورة الأول.") is { } r) Preview(r); }), Ui.Btn("🚫 إلغاء فاتورة", "", async () => { if (Need(p, "اختار فاتورة الأول.") is not { } r) return; var why = await Prompt("إلغاء", "سبب الإلغاء:"); if (!string.IsNullOrWhiteSpace(why)) Do(p, () => $"اتلغت الفاتورة {Fin.CancelPurchase(r.L("id"), why, Session.Name)}"); }) }.Concat(ImportBtns(p, "مشتريات " + PurTitles[kind], (f, a) => Fin.ImportPurchases(f, a, kind), new[] { "اسم المورد", "الرقم الضريبي", "رقم فاتورة المورد", "التاريخ", "طبيعة التعامل", "المبلغ قبل الضريبة", "نسبة ض.ق.م", "نسبة الخصم", "ملاحظات" }, new object[] { "المتحدة للتوريدات العمومية", "625800214", "6122", "2026-10-03", "زيوت ومحروقات", 8000, 14, 3, "" }, new[] { "المبلغ قبل الضريبة إجباري. المورد بيتعرّف بالرقم الضريبي أو الاسم (لو مش موجود بيتضاف تلقائياً).", "طبيعة التعامل بتحدّد نسبة الخصم أ.ت.ص (نموذج 41) لو سبت «نسبة الخصم» فاضية.", "التاريخ بصيغة DD/MM/YYYY." }, new() { ["طبيعة التعامل"] = Fin.DealRates.Select(r => r.Name).ToArray() })).ToArray());
        var t = p.Table(new[] { FinPage.S("رقم الإذن", 90, "number"), FinPage.S("رقم الفاتورة", 100, "ref"), FinPage.S("التاريخ", 100, "date"), FinPage.S("المورد", 220, "supplier"), FinPage.S("الرقم الضريبي", 110, "supplier_tax"), FinPage.M("المبلغ قبل الضريبة", 130, "before_tax"), FinPage.M("ض.ق.م 14%", 110, "vat"), FinPage.M("الخصم أ.ت.ص", 110, "wht"), FinPage.M("صافي المستحق", 120, "total"), FinPage.S("الحالة", 95, "status", "s") }, new() { ActV(r => Preview(r)) }, style: r => (r.S("status") == "ملغاة" ? "#B91C1C" : null, null, false), open: r => Preview(r));
        p.Reload = () => { p.Fill(t, Fin.Purchases(p.D1, p.D2, kind)); var s = Fin.PurchaseStats(p.D1, p.D2, kind); Ui.Kpis(p.Kpi, ("إجمالي الفواتير", $"{s.Count:N0}", Navy), ("إجمالي المشتريات", Ui.Money(s.Base), Green), ("ض.ق.م المضافة", Ui.Money(s.Vat), "#0E7490"), ("الخصم والتحصيل (أ.ت.ص)", Ui.Money(s.Wht), Red), ("مشتريات اليوم", Ui.Money(s.Today), Amber)); }; p.Reload(); return p;
    }
    static readonly string[] MonthNames = { "يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر" };
    (NumericUpDown Y, ComboBox C) Period(FinPage p, string yl, string cl, IEnumerable<string> items, int ix) { var y = p.AddFilter(yl, Ui.Num(Fin.Today.Year, 2020, 2100, "0")); y.Width = 150; y.ShowButtonSpinner = true; y.ValueChanged += (_, _) => p.Reload(); var c = p.AddFilter(cl, new ComboBox { ItemsSource = items.ToList(), SelectedIndex = ix }); c.SelectionChanged += (_, _) => p.Reload(); p.FilterRow(); return (y, c); }
    Control FinMonthly()
    {
        var p = new FinPage(this, "اليومية الشهرية للمشتريات", "كشف إجمالي وتفصيلي لحركات وفواتير المشتريات والضرائب والخصومات خلال الشهر", Navy, "اليومية الشهرية"); var (y, mo) = Period(p, "السنة", "الشهر", MonthNames.Select((n, i) => $"{i + 1:00} - {n}"), Fin.Today.Month - 1); p.View(Ui.Btn("📊 استعراض اليومية", "primary", () => p.Reload()));
        var t = p.Table(new[] { FinPage.S("#", 50, "n"), FinPage.F("النوع", 130, r => PurTitles.GetValueOrDefault(r.S("kind"), r.S("kind"))), FinPage.S("رقم الإذن", 90, "number"), FinPage.S("رقم الفاتورة", 100, "invoice"), FinPage.S("التاريخ", 100, "date"), FinPage.S("المورد", 210, "supplier"), FinPage.S("الرقم الضريبي", 110, "tax_no"), FinPage.M("المبلغ الأساسي", 120, "base"), FinPage.M("ض.ق.م", 100, "vat"), FinPage.M("الخصم أ.ت.ص", 110, "wht"), FinPage.M("صافي المستحق", 120, "net") });
        p.Reload = () => { var (r, k) = Fin.MonthlyPurchases((int)y.Val(), mo.SelectedIndex + 1); p.Fill(t, r); Ui.Kpis(p.Kpi, ("عدد الفواتير", $"{r.Count:N0}", Navy), ("إجمالي المشتريات", Ui.Money(k.D("base")), Green), ("ض.ق.م المضافة", Ui.Money(k.D("vat")), "#0E7490"), ("صافي المستحق للموردين", Ui.Money(k.D("net")), Red)); }; p.Reload(); return p;
    }
    Control FinForm41()
    {
        NumericUpDown y = null!; ComboBox q = null!; var p = new FinPage(this, "إقرار الخصم والتحصيل الربع سنوي (نموذج 41)", "تقرير مبالغ الخصم تحت حساب الضريبة المسددة للموردين لتقديمها لمصلحة الضرائب المصرية", "#991B1B", "نموذج 41", Ui.Btn("🖨 طباعة نموذج 41 المعتمد", "", () => Doc(() => FinPrint.Form41((int)y.Val(), q.SelectedIndex + 1)))); (y, q) = Period(p, "السنة الضريبية", "الربع السنوي", Fin.Quarters, (Fin.Today.Month - 1) / 3); p.View(Ui.Btn("⤓ استخراج نموذج 41", "primary", () => p.Reload()));
        var t = p.Table(new[] { FinPage.S("#", 50, "n"), FinPage.S("الرقم الضريبي للممول", 150, "tax_no"), FinPage.S("اسم الممول (المورد)", 230, "supplier"), FinPage.S("رقم الفاتورة", 100, "invoice"), FinPage.S("تاريخ التعامل", 110, "date"), FinPage.S("طبيعة التعامل", 130, "deal_type"), FinPage.M("القيمة الإجمالية للتعامل", 160, "base"), FinPage.F("النسبة", 80, r => r.D("rate").ToString("0.####") + "%", "c"), FinPage.M("الضريبة المحصلة", 130, "tax") });
        p.Reload = () => { var (r, k) = Fin.Form41((int)y.Val(), q.SelectedIndex + 1); p.Fill(t, r); Ui.Kpis(p.Kpi, ("عدد العمليات الخاضعة للخصم", $"{r.Count:N0}", "#991B1B"), ("إجمالي وعاء الخصم (القيمة الأساسية)", Ui.Money(k.D("base")), Green), ("إجمالي الضريبة المستقطعة (الواجب توريدها)", Ui.Money(k.D("tax")), Amber)); }; p.Reload(); return p;
    }

    // ------------------------------------------------------------------ المحذوفات (كل البرنامج)
    Control TrashScreen()
    {
        bool can = Session.Has("trash_restore"); FinPage p = null!; p = new(this, "المحذوفات", "أي حاجة اتمسحت أو اتلغت أو اتوقفت من أي قسم — مين وإمتى وليه — وترجع من هنا", "#475569", "المحذوفات", Refresh(() => p)); p.Search("بحث بالاسم / الرقم / النوع / الموظف / السبب…");
        var sec = p.AddFilter("", new ComboBox { ItemsSource = Fin.Trash.Sections().Prepend("كل الأقسام").ToList(), SelectedIndex = 0 }); var mode = p.AddFilter("", new ComboBox { ItemsSource = Fin.Trash.Modes.Prepend("مسح وإلغاء وإيقاف").ToList(), SelectedIndex = 0 }); var done = p.AddFilter("", new CheckBox { Content = "وريني اللي رجع" }); sec.SelectionChanged += (_, _) => p.Reload(); mode.SelectionChanged += (_, _) => p.Reload(); done.IsCheckedChanged += (_, _) => p.Reload(); p.Dates(0, true).FilterRow();
        async void View(Row r)
        {
            var (title, fields, lines) = Fin.Trash.Preview(r.L("id")); var d = new Form(title, 860, "", null); TextBlock C(string t, bool b = false) => new() { Text = t, FontWeight = b ? FontWeight.Bold : FontWeight.Normal, TextWrapping = TextWrapping.Wrap, FontSize = 13 }; Border Cell(string t, bool b = false) => new() { BorderBrush = Ui.C("#E2E8F0"), BorderThickness = new Thickness(0, 0, 1, 1), Background = b ? Ui.C("#F1F5F9") : Brushes.White, Padding = new Thickness(9, 6), Child = C(t, b) };
            Grid Tbl(List<string[]> rows, string cols, bool head) { var g = new Grid { ColumnDefinitions = new ColumnDefinitions(cols) }; for (int i = 0; i < rows.Count; i++) { g.RowDefinitions.Add(new RowDefinition(GridLength.Auto)); for (int k = 0; k < rows[i].Length; k++) { var c = Cell(rows[i][k], head ? i == 0 : k == 0); Grid.SetRow(c, i); Grid.SetColumn(c, k); g.Children.Add(c); } } return g; }
            var body = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 14, 0) }; if (fields.Count > 0) body.Children.Add(Tbl(fields.Select(f => new[] { f.Item1, f.Item2 }).ToList(), "170,*", false));
            if (lines.Count > 0) { var h = lines.SelectMany(l => l.Select(x => x.Item1)).Distinct().ToArray(); body.Children.Add(Ui.Text($"السطور ({lines.Count})", 14, bold: true)); body.Children.Add(Tbl(lines.Take(200).Select(l => h.Select(k => l.FirstOrDefault(x => x.Item1 == k).Item2 ?? "").ToArray()).Prepend(h).ToList(), string.Join(",", h.Select(_ => "*")), true)); }
            d.Body.Children.Add(new ScrollViewer { MaxHeight = 560, Content = body }); await ShowForm(d);
        }
        var back = Ui.Btn(can ? "♻ استرجاع" : "🔒 استرجاع", "primary", async () =>
        {
            if (done.IsChecked == true) { Say("السجلات دي رجعت خلاص."); return; } var t0 = p.Tables[0]; var rows = t0.T.CheckedRows.Select(c => t0.Map[c]).ToList(); if (rows.Count == 0 && Need(p, "اختار سجل من الجدول الأول.") is { } one) rows.Add(one); if (rows.Count == 0) return;
            if (!await Ask(rows.Count == 1 ? $"استرجاع «{rows[0].S("title")}»؟" : $"استرجاع {rows.Count} سجل؟")) return; var (ok, bad) = Fin.Trash.RestoreMany(rows.Select(r => r.L("id")), Session.Name); p.Reload(); Say(string.Join("\n", (ok.Count == 1 ? ok : ok.Count > 0 ? new() { $"رجع {ok.Count} سجل ✓" } : new List<string>()).Concat(bad.Take(8))));
        }); back.IsEnabled = can;
        p.View(Ui.Btn("👁 معاينة", "", () => { if (Need(p, "اختار سجل من الجدول الأول.") is { } r) View(r); }), back);
        var t = p.Table(new[] { FinPage.S("النوع", 120, "kind"), FinPage.S("السجل", 330, "title"), FinPage.S("القسم", 170, "section"), FinPage.S("العملية", 80, "mode"), FinPage.S("السبب", 180, "reason"), FinPage.S("الموظف", 100, "user"), FinPage.S("التاريخ والوقت", 140, "at"), FinPage.S("ملاحظات", 230, "note") }, open: View);
        p.Reload = () => { p.Fill(t, Fin.Trash.Rows(sec.SelectedIndex > 0 ? (string)sec.SelectedItem! : "", mode.SelectedIndex > 0 ? (string)mode.SelectedItem! : "", p.Query, p.D1, p.D2, done.IsChecked == true)); var k = Fin.Trash.Stats(); Ui.Kpis(p.Kpi, ("في المحذوفات دلوقتي", $"{k.Total:N0}", "#475569"), ("اتمسح", $"{k.Del:N0}", Red), ("اتلغى / اتوقف", $"{k.Other:N0}", Amber), ("رجع قبل كده", $"{k.Back:N0}", Green)); }; p.Reload(); return p;
    }
}
