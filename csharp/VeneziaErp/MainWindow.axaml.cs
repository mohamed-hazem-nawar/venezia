using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;

namespace VeneziaErp;

public partial class MainWindow : Window
{
    // تعريف شاشة: أعمدتها (من البايثون) + مصدر بياناتها
    private record Col(string Title, string Width);
    private record ScreenDef(string Name, Col[] Columns, Func<List<string[]>>? Data);

    // الدورات وشاشاتها — الأسماء والأعمدة من مصدر البايثون (RTL: الكود يمين)
    private readonly Dictionary<string, ScreenDef[]> _cycles = new();
    private string _activeCycle = "المبيعات المحلية";
    private string _activeScreen = "فواتير المبيعات المحلية";

    private static Col[] InvoiceCols() => new[]
    {
        new Col("كود","90"), new Col("اسم العميل","*"), new Col("التاريخ","120"),
        new Col("عدد الأصناف","120"), new Col("الإجمالي (ج.م)","150"), new Col("الحالة","130")
    };

    public MainWindow()
    {
        AvaloniaXamlLoader.Load(this);
        // لو الاتصال فشل (SQL Server مش موصول/بيانات غلط) → نفتح شاشة الاتصال بدل ما البرنامج يقع.
        try
        {
            Data.Db.Init();
            Data.Db.SeedCatalog();   // الداتا الحقيقية (12,933 صنف + GS1 + 116 عميل) أول تشغيل — المعاملات تبدأ فاضية زي الأصل
        }
        catch (Exception ex)
        {
            Opened += async (_, _) =>
            {
                var dlg = new ConnectionDialog();
                await dlg.ShowDialog(this);
            };
            Console.WriteLine("DB init failed: " + ex.Message);
        }
        BuildRegistry();
        BuildCycles();
        ShowCycle(_activeCycle);

        var newBtn = this.FindControl<Button>("NewPermitBtn");
        if (newBtn != null)
            newBtn.Click += (_, _) =>
            {
                string channel = _activeCycle == "التصدير" ? "export" : "local";
                new PermitForm(channel).Show();
            };

        // زرار إعدادات الاتصال → شاشة الاتصال بقاعدة البيانات
        var connBtn = this.FindControl<Button>("ConnBtn");
        if (connBtn != null)
            connBtn.Click += async (_, _) => { await new ConnectionDialog().ShowDialog(this); };

        // F2 → تركيز البحث · F9 → شاشة الاتصال
        KeyDown += async (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.F2) _table?.FocusSearch();
            else if (e.Key == Avalonia.Input.Key.F9) await new ConnectionDialog().ShowDialog(this);
        };
    }

    /// <summary>فتح شاشة معيّنة (للمعاينة): يختار الدورة والشاشة.</summary>
    public void OpenScreen(string cycle, string screen)
    {
        if (_cycles.ContainsKey(cycle)) { ShowCycle(cycle); ShowScreen(screen); }
    }

    private void BuildRegistry()
    {
        // دورة المبيعات المحلية — الـ16 شاشة بأسمائها وأعمدتها الحقيقية من البايثون
        Col[] itemCols = { new("الكود","95"), new("الاسم","175"), new("المقاس","82"), new("النوع","80"), new("الفرز","72"),
                           new("اللون","92"), new("م²/كرتونة","86"), new("سعر المتر","88"), new("مواصفات التسعير","150"),
                           new("GS1","115"), new("الحالة","78"), new("الرصيد (كرتونة)","96"), new("العمليات","112") };
        Col[] permitCols = { new("رقم التصريح","130"), new("التاريخ","110"), new("العميل","*"), new("الإجمالي (ج.م)","150"), new("الحالة","160") };
        Col[] delivCols = { new("رقم الإذن","120"), new("رقم CP","120"), new("العميل","*"), new("التاريخ","110"), new("الحالة","150") };
        _cycles["المبيعات المحلية"] = new[]
        {
            new ScreenDef("دليل أصناف المبيعات", itemCols, Data.Db.ItemRows),
            new ScreenDef("تعديل أسعار الأصناف", itemCols, Data.Db.ItemRows),
            new ScreenDef("دليل أصناف المبيعات (GS1)",
                new[]{ new Col("كود","110"), new Col("GS1","150"), new Col("اسم الصنف","*"), new Col("المقاس","120") }, Data.Db.Gs1Rows),
            new ScreenDef("الوكلاء محلي (العملاء)",
                new[]{ new Col("كود","100"), new Col("اسم العميل","*"), new Col("الهاتف","150"),
                       new Col("المحافظة","140"), new Col("الرصيد (ج.م)","140") }, Data.Db.CustomerRows),
            new ScreenDef("تصاريح مبيعات آجل", permitCols, Data.Db.PermitRows),
            new ScreenDef("إنشاء تصريح آجل", permitCols, Data.Db.PermitDraft),
            new ScreenDef("اعتماد تصاريح البيع المحلي",
                new[]{ new Col("رقم التصريح","120"), new Col("وقت الإرسال","150"), new Col("العميل","*"), new Col("الكراتين","85"),
                       new Col("الإجمالي (ج.م)","120"), new Col("رصيد العميل","120"), new Col("حد الائتمان","110"), new Col("الرصيد بعد التصريح","140") },
                Data.Db.ApprovalRows),
            new ScreenDef("توجيه إذن الصرف للمخزن", permitCols, Data.Db.PermitApproved),
            new ScreenDef("إذون تسليم مبيعات محلي", delivCols, Data.Db.DeliveryAll),
            new ScreenDef("إصدار إذن التسليم والفاتورة", delivCols, Data.Db.DeliveryIssue),
            new ScreenDef("بوابة الأمن (خروج الشحنات)", delivCols, Data.Db.DeliveryWait),
            new ScreenDef("مراجعة إذون تسليم المبيعات آجل", delivCols, Data.Db.DeliveryReview),
            new ScreenDef("إذون تسليم محلي (الأرشيف)",
                new[]{ new Col("رقم الإذن","120"), new Col("المرجع","110"), new Col("العميل","*"), new Col("المحافظة","130"),
                       new Col("التاريخ","100"), new Col("الإجمالي","130"), new Col("حالة الخروج","110") }, Data.Db.ArchiveRows),
            new ScreenDef("استعلام منصرف الأصناف بإذون",
                new[]{ new Col("كود","110"), new Col("الصنف","*"), new Col("الكمية (م²)","130"), new Col("رقم الإذن","130") }, Data.Db.DispensedRows),
            new ScreenDef("فواتير المبيعات المحلية", InvoiceCols(), Data.Db.InvoiceRows),
            new ScreenDef("بيان المبيعات",
                new[]{ new Col("اسم العميل","*"), new Col("أول (م²)","120"), new Col("ثاني (م²)","120"),
                       new Col("تجاري (م²)","120"), new Col("رابع (م²)","120"), new Col("الإجمالي (م²)","140") }, Data.Db.SalesStatementRows),
            new ScreenDef("المرتجعات",
                new[]{ new Col("رقم","110"), new Col("العميل","*"), new Col("الفاتورة الأصلية","140"),
                       new Col("القيمة (ج.م)","140"), new Col("التاريخ","110") }, Data.Db.ReturnRows),
        };
        // النقدية
        _cycles["النقدية"] = new[]
        {
            new ScreenDef("تصاريح مبيعات نقدي", permitCols, Data.Db.CashPermitRows),
            new ScreenDef("توجيه إذن الصرف للمخزن (نقدي)", permitCols, Data.Db.CashPermitApproved),
            new ScreenDef("إصدار إذن التسليم والفاتورة نقدي", delivCols, Data.Db.CashDeliveryIssue),
            new ScreenDef("بوابة الأمن النقدي (خروج)", delivCols, Data.Db.CashDeliveryWait),
            new ScreenDef("مراجعة وفوترة النقدي", delivCols, Data.Db.CashDeliveryReview),
            new ScreenDef("فواتير المبيعات النقدية", InvoiceCols(), Data.Db.CashInvoiceRows),
        };
        // التصدير
        _cycles["التصدير"] = new[]
        {
            new ScreenDef("الوكلاء تصدير (العملاء)",
                new[]{ new Col("كود","100"), new Col("اسم الوكيل","*"), new Col("الدولة","150"), new Col("الهاتف","150") }, Data.Db.ExportAgentRows),
            new ScreenDef("دليل أصناف التصدير",
                new[]{ new Col("كود","100"), new Col("الاسم","*"), new Col("المقاس","90"), new Col("الفرز","75"),
                       new Col("اللون","100"), new Col("م²/كرتونة","90"), new Col("سعر التصدير ($)","120"), new Col("GS1","120"), new Col("الحالة","78") }, Data.Db.ExportItemRows),
            new ScreenDef("قائمة أسعار التصدير",
                new[]{ new Col("كود","110"), new Col("الصنف","*"), new Col("المقاس","110"), new Col("الفرز","90"), new Col("سعر التصدير ($)","140") }, Data.Db.ExportPriceRows),
            new ScreenDef("سعر صرف العملة (الدولار)",
                new[]{ new Col("التاريخ","140"), new Col("العملة","100"), new Col("السعر (ج/$)","140"), new Col("بواسطة","*") }, Data.Db.ExchangeRateRows),
            new ScreenDef("تصاريح مبيعات التصدير", permitCols, Data.Db.ExportPermitRows),
            new ScreenDef("توجيه إذن الصرف للمخزن (تصدير)", permitCols, Data.Db.ExportPermitApproved),
            new ScreenDef("إصدار إذن التسليم والفاتورة تصدير", delivCols, Data.Db.ExportDeliveryIssue),
            new ScreenDef("إذون مخزن التصدير (CPS)",
                new[]{ new Col("CPS","110"), new Col("التاريخ","100"), new Col("العملاء","*"), new Col("الدولة","120"),
                       new Col("العربية","120"), new Col("السائق","120"), new Col("الكراتين","90"), new Col("الأمتار م²","100"), new Col("القيمة ($)","120") },
                Data.Db.CpsRows),
            new ScreenDef("مراجعة وفوترة التصدير", delivCols, Data.Db.ExportDeliveryReview),
            new ScreenDef("فواتير التصدير",
                new[]{ new Col("رقم","110"), new Col("الوكيل","*"), new Col("الدولة","140"), new Col("التاريخ","110"),
                       new Col("الإجمالي ($)","140"), new Col("الحالة","130") }, Data.Db.ExportInvoiceRows),
        };
        // المخازن
        _cycles["المخازن"] = new[]
        {
            new ScreenDef("أرصدة المخازن",
                new[]{ new Col("كود","110"), new Col("الصنف","*"), new Col("الرصيد (م²)","160") }, Data.Db.StockRows),
        };
        // المالية — بالمنطق المتحقّق
        _cycles["المالية"] = new[]
        {
            new ScreenDef("شجرة التوجيه الحسابي",
                new[]{ new Col("الحساب","*"), new Col("النوع","160") }, Data.Db.AccountRows),
            new ScreenDef("الأصول الثابتة والإهلاك",
                new[]{ new Col("رقم","100"), new Col("الأصل","*"), new Col("التكلفة","130"), new Col("الشهري","120"),
                       new Col("المجمع","130"), new Col("الدفترية","130") }, Data.Db.AssetRows),
        };
        // التكاليف — بالمنطق المتحقّق
        _cycles["التكاليف"] = new[]
        {
            new ScreenDef("حاسبة تكلفة التعبئة للمتر",
                new[]{ new Col("المقاس","*"), new Col("كرتون/م²","160"), new Col("بالتة/م²","160"), new Col("إجمالي التعبئة/م²","180") }, Data.Db.CostBomRows),
        };
        // الشؤون — المرتب بالمنطق المتحقّق
        _cycles["الشؤون"] = new[]
        {
            new ScreenDef("دليل شؤون الموظفين",
                new[]{ new Col("كود","90"), new Col("الاسم","*"), new Col("القسم","150"), new Col("الوظيفة","150"), new Col("الوردية","120") }, Data.Db.EmployeeRows),
            new ScreenDef("المرتب الشهري",
                new[]{ new Col("كود","90"), new Col("اسم الموظف","*"), new Col("الشامل","120"), new Col("الأداء","120"),
                       new Col("تأمين الموظف","130"), new Col("الصافي (ج.م)","140") }, Data.Db.PayrollRows),
        };
    }

    private static readonly string[] CycleOrder =
        { "المبيعات المحلية","النقدية","التصدير","المخازن","المالية","التكاليف","الشؤون" };

    private void BuildCycles()
    {
        var bar = this.FindControl<WrapPanel>("CycleBar")!;
        bar.Children.Clear();
        foreach (var name in CycleOrder)
        {
            var b = new Button { Content = name };
            b.Classes.Add("cyc");
            if (name == _activeCycle) b.Classes.Add("on");
            var cycleName = name;
            b.Click += (_, _) => ShowCycle(cycleName);
            bar.Children.Add(b);
        }
    }

    private void ShowCycle(string cycle)
    {
        _activeCycle = cycle;
        // تحديث تمييز الدورة
        foreach (var child in this.FindControl<WrapPanel>("CycleBar")!.Children)
            if (child is Button b) { b.Classes.Remove("on"); if ((string)b.Content! == cycle) b.Classes.Add("on"); }
        var screens = _cycles.TryGetValue(cycle, out var s) ? s : Array.Empty<ScreenDef>();
        _activeScreen = screens.Length > 0 ? screens[0].Name : "";
        BuildTabs(screens);
        ShowScreen(_activeScreen);
    }

    private void BuildTabs(ScreenDef[] screens)
    {
        var bar = this.FindControl<WrapPanel>("TabBar")!;
        bar.Children.Clear();
        foreach (var sc in screens)
        {
            var b = new Button { Content = sc.Name, Margin = new Avalonia.Thickness(0, 0, 6, 6) };
            b.Classes.Add("tab");
            if (sc.Name == _activeScreen) b.Classes.Add("on");
            var scName = sc.Name;
            b.Click += (_, _) => ShowScreen(scName);
            bar.Children.Add(b);
        }
    }

    private FilterTable? _table;

    private void ShowScreen(string screen)
    {
        _activeScreen = screen;
        foreach (var child in this.FindControl<WrapPanel>("TabBar")!.Children)
            if (child is Button b) { b.Classes.Remove("on"); if ((string)b.Content! == screen) b.Classes.Add("on"); }

        var def = _cycles[_activeCycle].FirstOrDefault(d => d.Name == screen) ?? _cycles[_activeCycle][0];

        // جدول موحّد (FilterTable): فلترة على العواميد + إلغاؤها + بحث + تشيك بوكس — نفس الشكل في كل الشاشات
        var cols = def.Columns.Select(c => new FilterTable.Col(c.Title, c.Width == "*" ? 280 : double.Parse(c.Width))).ToList();
        _table = new FilterTable(cols, checkable: true)
        {
            StatusColumn = Array.FindIndex(def.Columns, c => c.Title == "الحالة"),
            KindColumn = Array.FindIndex(def.Columns, c => c.Title == "النوع"),
            SortColumn = Array.FindIndex(def.Columns, c => c.Title == "الفرز"),
            TagColumn = Array.FindIndex(def.Columns, c => c.Title == "مواصفات التسعير"),
            ActionsColumn = Array.FindIndex(def.Columns, c => c.Title == "العمليات")
        };
        for (int ci = 0; ci < def.Columns.Length; ci++)   // الأعمدة الرقمية: توسيط
        {
            var t = def.Columns[ci].Title;
            if (t.Contains("م²") || t.Contains("سعر") || t.Contains("الرصيد") || t.Contains("الإجمالي") || t.Contains("القيمة") || t.Contains("الكمية"))
                _table.NumericColumns.Add(ci);
        }

        var host = this.FindControl<Panel>("TableHost")!;
        host.Children.Clear();

        // شاشة دليل الأصناف: تخطيط كامل (KPIs + فلاتر + أزرار + جدول)
        if (screen is "دليل أصناف المبيعات" or "دليل أصناف المبيعات (GS1)" or "دليل أصناف التصدير")
        {
            host.Children.Add(BuildItemsScreen(gs1Mode: screen.Contains("GS1"), export: screen.Contains("التصدير")));
            this.FindControl<StackPanel>("ActionBar")!.Children.Clear();
            return;
        }

        // شجرة التوجيه الحسابي: شجرة (رئيسي/فرعي) + أزرار إضافة/تسمية/تفعيل/حذف — نقل AccountTreePage
        if (screen == "شجرة التوجيه الحسابي")
        {
            host.Children.Add(BuildAccountTreeScreen());
            this.FindControl<StackPanel>("ActionBar")!.Children.Clear();
            return;
        }

        var rows = def.Data?.Invoke() ?? new List<string[]>();
        _table.SetData(rows);
        host.Children.Add(_table);

        BuildActionBar(screen);
    }

    // ======================= شجرة التوجيه الحسابي (نقل AccountTreePage) =======================
    private record AcctTag(long Id, string Name, bool Active, bool IsMain, long ParentId);

    private Control BuildAccountTreeScreen()
    {
        var tree = new TreeView { Margin = new Thickness(0, 10, 0, 0) };

        void Reload()
        {
            tree.Items.Clear();
            foreach (var m in Data.Db.AccountTree())
            {
                var mi = new TreeViewItem
                {
                    IsExpanded = true,
                    Tag = new AcctTag(m.Id, m.Name, m.Active, true, 0),
                    Header = new TextBlock { Text = $"{m.Name}      ·  {(m.Active ? "نشط" : "موقوف")}", FontWeight = FontWeight.Bold, FontSize = 14 }
                };
                foreach (var s in m.Subs)
                    mi.Items.Add(new TreeViewItem
                    {
                        Tag = new AcctTag(s.Id, s.Name, s.Active, false, m.Id),
                        Header = new TextBlock
                        {
                            Text = $"↳ {s.Name}   ·  {(s.Active ? "نشط" : "موقوف")}   ·  مركز تكلفة",
                            Foreground = new SolidColorBrush(Color.Parse(s.Active ? "#0F172A" : "#94A3B8"))
                        }
                    });
                tree.Items.Add(mi);
            }
        }
        Reload();

        AcctTag? Sel() => (tree.SelectedItem as TreeViewItem)?.Tag as AcctTag;

        async void AddMain()
        {
            var n = await PromptText("حساب رئيسي جديد", "اسم الحساب الرئيسي:");
            if (!string.IsNullOrWhiteSpace(n)) { Data.Db.AddAccount(n, false, null); Reload(); }
        }
        async void AddSub()
        {
            var t = Sel();
            if (t == null) { await InfoAsync("اختار الحساب الرئيسي اللي هتضيف تحته الفرعي."); return; }
            long parent = t.IsMain ? t.Id : t.ParentId;
            var n = await PromptText("حساب فرعي جديد", "اسم مركز التكلفة الفرعي:");
            if (!string.IsNullOrWhiteSpace(n)) { Data.Db.AddAccount(n, true, parent); Reload(); }
        }
        async void Rename()
        {
            var t = Sel(); if (t == null) return;
            var n = await PromptText("إعادة تسمية", "الاسم الجديد:", t.Name);
            if (!string.IsNullOrWhiteSpace(n)) { Data.Db.RenameAccount(t.Id, n); Reload(); }
        }
        void Toggle()
        {
            var t = Sel(); if (t == null) return;
            Data.Db.ToggleAccount(t.Id, !t.Active); Reload();
        }
        async void Remove()
        {
            var t = Sel(); if (t == null) return;
            string extra = t.IsMain ? " (ومعاه كل حساباته الفرعية)" : "";
            if (await ConfirmAsync("تأكيد الحذف", $"تحذف «{t.Name}»{extra}؟\nالحركات القديمة مش هتتأثر (بتحتفظ باسم التوجيه).")) { Data.Db.DeleteAccount(t.Id); Reload(); }
        }

        var bar = new WrapPanel { Orientation = Orientation.Horizontal };
        void B(string txt, string color, Action on)
        {
            var b = new Button { Content = txt, Margin = new Thickness(0, 0, 7, 7), Padding = new Thickness(12, 6) };
            if (color.Length > 0) { b.Background = new SolidColorBrush(Color.Parse(color)); b.Foreground = Brushes.White; }
            b.Click += (_, _) => on();
            bar.Children.Add(b);
        }
        B("＋ حساب رئيسي", "#16A34A", AddMain);
        B("＋ حساب فرعي", "#1D4ED8", AddSub);
        B("✎ إعادة تسمية", "", Rename);
        B("🚫 تفعيل/إيقاف", "", Toggle);
        B("🗑 حذف", "#C0392B", Remove);
        B("↻ تحديث", "", () => Reload());

        var hint = new TextBlock
        {
            Text = "الحساب الرئيسي = بند أساسي (المرتبات، موردين، مباني...). الفرعي = مركز تكلفة تحته. دي اللي بتظهر كـ «التوجيه الحسابي» في وارد/صادر الصندوق والمصروفات.",
            Foreground = new SolidColorBrush(Color.Parse("#64748B")), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), FontSize = 12
        };

        var panel = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top); panel.Children.Add(bar);
        DockPanel.SetDock(hint, Dock.Top); panel.Children.Add(hint);
        panel.Children.Add(tree);
        return panel;
    }

    private async Task<string?> PromptText(string title, string label, string initial = "")
    {
        var tb = new TextBox { Text = initial, MinWidth = 320 };
        string? result = null;
        var dlg = new Window { Title = title, Width = 420, SizeToContent = SizeToContent.Height, FlowDirection = FlowDirection.RightToLeft, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var ok = new Button { Content = "موافق", Background = new SolidColorBrush(Color.Parse("#16A34A")), Foreground = Brushes.White };
        var cancel = new Button { Content = "إلغاء", Margin = new Thickness(8, 0, 0, 0) };
        ok.Click += (_, _) => { result = tb.Text; dlg.Close(); };
        cancel.Click += (_, _) => { result = null; dlg.Close(); };
        var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        btns.Children.Add(ok); btns.Children.Add(cancel);
        dlg.Content = new StackPanel { Margin = new Thickness(20), Children = { new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 8) }, tb, btns } };
        await dlg.ShowDialog(this);
        return result;
    }

    private async Task<bool> ConfirmAsync(string title, string msg)
    {
        bool yes = false;
        var dlg = new Window { Title = title, Width = 440, SizeToContent = SizeToContent.Height, FlowDirection = FlowDirection.RightToLeft, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var ok = new Button { Content = "نعم", Background = new SolidColorBrush(Color.Parse("#C0392B")), Foreground = Brushes.White };
        var cancel = new Button { Content = "إلغاء", Margin = new Thickness(8, 0, 0, 0) };
        ok.Click += (_, _) => { yes = true; dlg.Close(); };
        cancel.Click += (_, _) => { yes = false; dlg.Close(); };
        var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        btns.Children.Add(ok); btns.Children.Add(cancel);
        dlg.Content = new StackPanel { Margin = new Thickness(20), Children = { new TextBlock { Text = msg, TextWrapping = TextWrapping.Wrap }, btns } };
        await dlg.ShowDialog(this);
        return yes;
    }

    private async Task InfoAsync(string msg)
    {
        var dlg = new Window { Title = "تنبيه", Width = 400, SizeToContent = SizeToContent.Height, FlowDirection = FlowDirection.RightToLeft, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var ok = new Button { Content = "تمام", Margin = new Thickness(0, 12, 0, 0) };
        ok.Click += (_, _) => dlg.Close();
        dlg.Content = new StackPanel { Margin = new Thickness(20), Children = { new TextBlock { Text = msg, TextWrapping = TextWrapping.Wrap }, ok } };
        await dlg.ShowDialog(this);
    }

    // حالة فلاتر دليل الأصناف
    private bool _itemsActiveOnly = true, _itemsNoGs1 = false;

    /// <summary>
    /// شاشة دليل الأصناف الكاملة — نقل ItemsPage: KPIs (6) + بحث + «النشط بس» + «من غير GS1 بس»
    /// + «إلغاء التصفية» + «＋ إضافة/✎ تعديل/🗑 حذف صنف» + «نموذج الاستيراد» + الجدول.
    /// </summary>
    private bool _exportShowAll = false;   // دليل التصدير: إظهار التجاري والرابع

    private Control BuildItemsScreen(bool gs1Mode, bool export = false)
    {
        _itemsNoGs1 = gs1Mode;   // شاشة GS1 بتبدأ على «من غير GS1 بس»
        if (export) _exportShowAll = false;
        var dock = new DockPanel { LastChildFill = true };

        // KPIs
        var kpi = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Avalonia.Thickness(0, 0, 0, 10) };
        void RefreshKpis()
        {
            kpi.Children.Clear();
            var s = Data.Db.ItemStats();
            void Chip(string label, int val, string color)
            {
                var b = new Border { Background = Avalonia.Media.Brushes.White, CornerRadius = new Avalonia.CornerRadius(10), Padding = new Avalonia.Thickness(16, 10), BorderBrush = new SolidColorBrush(Color.Parse("#E3E8EF")), BorderThickness = new Avalonia.Thickness(1) };
                var sp = new StackPanel { Spacing = 2 };
                sp.Children.Add(new TextBlock { Text = $"{val:N0}", FontSize = 20, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(color)) });
                sp.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#8A94A6")) });
                b.Child = sp; kpi.Children.Add(b);
            }
            Chip("إجمالي الأصناف", s.Total, "#0F172A"); Chip("أصناف نشطة", s.Active, "#1F9D55");
            Chip("أصناف موقوفة", s.Disabled, "#C0392B"); Chip("أرضيات", s.Floors, "#1D4ED8");
            Chip("حوائط", s.Walls, "#7C3AED"); Chip("ديكور", s.Decor, "#C77700");
        }
        RefreshKpis();
        DockPanel.SetDock(kpi, Dock.Top); dock.Children.Add(kpi);

        // شريط الفلاتر والأزرار
        var toolbar = new Avalonia.Controls.WrapPanel { Orientation = Orientation.Horizontal, Margin = new Avalonia.Thickness(0, 0, 0, 10) };
        void Reload()
        {
            _table!.SetData(export
                ? Data.Db.ExportItemRowsFiltered(_itemsActiveOnly, _exportShowAll)
                : Data.Db.ItemRowsFiltered(_itemsActiveOnly, _itemsNoGs1));
            RefreshKpis();
        }
        var onlyActive = new CheckBox { Content = "النشط بس", IsChecked = _itemsActiveOnly, Margin = new Avalonia.Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
        onlyActive.IsCheckedChanged += (_, _) => { _itemsActiveOnly = onlyActive.IsChecked == true; Reload(); };
        toolbar.Children.Add(onlyActive);
        CheckBox? noGs1 = null, showAll = null;
        if (export)
        {
            showAll = new CheckBox { Content = "إظهار الفرز التجاري والرابع", IsChecked = _exportShowAll, Margin = new Avalonia.Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            showAll.IsCheckedChanged += (_, _) => { _exportShowAll = showAll.IsChecked == true; Reload(); };
            toolbar.Children.Add(showAll);
        }
        else
        {
            noGs1 = new CheckBox { Content = "من غير GS1 بس", IsChecked = _itemsNoGs1, Margin = new Avalonia.Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            noGs1.IsCheckedChanged += (_, _) => { _itemsNoGs1 = noGs1.IsChecked == true; Reload(); };
            toolbar.Children.Add(noGs1);
        }

        // أنماط الأزرار زي بايثون: primary (أزرق) / excel (أخضر فاتح) / danger (أحمر فاتح) / plain
        void TBtn(string label, string kind, Action run)
        {
            var b = new Button { Content = label, Margin = new Avalonia.Thickness(0, 0, 7, 7) };
            switch (kind)
            {
                case "primary": b.Background = new SolidColorBrush(Color.Parse("#2B6CFF")); b.Foreground = Avalonia.Media.Brushes.White; b.BorderThickness = new Avalonia.Thickness(0); break;
                case "excel": b.Background = new SolidColorBrush(Color.Parse("#F0FDF4")); b.Foreground = new SolidColorBrush(Color.Parse("#166534")); b.BorderBrush = new SolidColorBrush(Color.Parse("#BBF7D0")); b.BorderThickness = new Avalonia.Thickness(1); break;
                case "danger": b.Background = new SolidColorBrush(Color.Parse("#FEF2F2")); b.Foreground = new SolidColorBrush(Color.Parse("#DC2626")); b.BorderBrush = new SolidColorBrush(Color.Parse("#FECACA")); b.BorderThickness = new Avalonia.Thickness(1); break;
                default: b.Background = Avalonia.Media.Brushes.White; b.BorderBrush = new SolidColorBrush(Color.Parse("#E3E8EF")); b.BorderThickness = new Avalonia.Thickness(1); b.Foreground = new SolidColorBrush(Color.Parse("#334155")); break;
            }
            b.Padding = new Avalonia.Thickness(13, 8); b.CornerRadius = new Avalonia.CornerRadius(8); b.FontWeight = FontWeight.SemiBold;
            b.Click += (_, _) => run();
            toolbar.Children.Add(b);
        }
        TBtn("🧹 إلغاء التصفية", "plain", () => { _itemsActiveOnly = true; _itemsNoGs1 = gs1Mode; _exportShowAll = false; onlyActive.IsChecked = true; if (noGs1 != null) noGs1.IsChecked = gs1Mode; if (showAll != null) showAll.IsChecked = false; Reload(); });
        TBtn("＋ إضافة صنف جديد", "primary", async () => { var d = new ItemDialog(0); await d.ShowDialog(this); if (d.Saved) { Reload(); Toast("اتضاف الصنف ✓"); } });
        TBtn("✎ تعديل الصنف", "plain", async () =>
        {
            var key = _table!.SelectedId ?? _table.CheckedIds.FirstOrDefault();
            if (string.IsNullOrEmpty(key)) { Toast("علّم الصنف بالمربع أو اختر سطر، وبعدين «تعديل»"); return; }
            var it = Data.Db.ItemByCode(key); if (it == null) { Toast("مش لاقي الصنف"); return; }
            var d = new ItemDialog(it.Id); await d.ShowDialog(this); if (d.Saved) { Reload(); Toast("اتعدّل الصنف ✓"); }
        });
        TBtn("🗑 حذف أصناف", "danger", () =>
        {
            var keys = _table!.CheckedIds.ToList();
            if (keys.Count == 0 && _table.SelectedId != null) keys.Add(_table.SelectedId);
            if (keys.Count == 0) { Toast("علّم الأصناف اللي عايز تحذفها بالمربع الأول"); return; }
            var idList = keys.Select(k => Data.Db.ItemByCode(k)?.Id ?? 0).Where(x => x != 0).ToList();
            var (del, deact) = Data.Db.DeleteItems(idList);
            Reload();
            Toast($"اتحذف {del} صنف" + (deact > 0 ? $"، و{deact} عليهم حركات اتعملوا «معطل»" : ""));
        });
        TBtn("استيراد Excel", "excel", ImportItemsExcel);
        TBtn("تصدير Excel", "excel", ExportItemsExcel);
        TBtn("🖨 طباعة", "plain", PrintItemsList);
        TBtn("نموذج الاستيراد", "plain", DownloadItemsTemplate);
        DockPanel.SetDock(toolbar, Dock.Top); dock.Children.Add(toolbar);

        // أزرار العمليات لكل صف: معاينة 👁 / تعديل ✎ / حذف 🗑
        _table!.RowPreview += cells =>
        {
            var it = Data.Db.ItemByCode(cells[0]); if (it == null) return;
            new ItemDialog(it.Id, readOnly: true).ShowDialog(this);
        };
        _table.RowEdit += async cells =>
        {
            var it = Data.Db.ItemByCode(cells[0]); if (it == null) return;
            var d = new ItemDialog(it.Id); await d.ShowDialog(this); if (d.Saved) { Reload(); Toast("اتعدّل الصنف ✓"); }
        };
        _table.RowDelete += cells =>
        {
            var it = Data.Db.ItemByCode(cells[0]); if (it == null) return;
            var (del, deact) = Data.Db.DeleteItems(new List<long> { it.Id });
            Reload();
            Toast(del > 0 ? "اتحذف الصنف ✓" : "الصنف عليه حركات — اتعمل «معطل» بدل الحذف");
        };

        _table.SetData(Data.Db.ItemRowsFiltered(_itemsActiveOnly, _itemsNoGs1));
        dock.Children.Add(_table);
        return dock;
    }

    private async void DownloadItemsTemplate()
    {
        try
        {
            var sp = Avalonia.Controls.TopLevel.GetTopLevel(this)?.StorageProvider;
            if (sp == null) { Toast("مش قادر أفتح منتقي الملفات"); return; }
            var file = await sp.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
            { Title = "حفظ نموذج دليل الأصناف", SuggestedFileName = "نموذج_الأصناف", DefaultExtension = "xlsx",
              FileTypeChoices = new[] { new Avalonia.Platform.Storage.FilePickerFileType("Excel") { Patterns = new[] { "*.xlsx" } } } });
            if (file == null) return;
            ExcelImport.SaveItemsTemplate(file.Path.LocalPath);
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file.Path.LocalPath) { UseShellExecute = true }); } catch { }
            Toast("اتنزّل نموذج الأصناف");
        }
        catch (Exception e) { Toast("خطأ: " + e.Message); }
    }

    private static void OpenFile(string path)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }

    /// <summary>تصدير Excel: بيصدّر دليل الأصناف الظاهر (بنفس الفلاتر) لملف xlsx — نقل export_view.</summary>
    private async void ExportItemsExcel()
    {
        try
        {
            var sp = Avalonia.Controls.TopLevel.GetTopLevel(this)?.StorageProvider;
            if (sp == null) { Toast("مش قادر أفتح منتقي الملفات"); return; }
            var file = await sp.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
            { Title = "تصدير دليل الأصناف", SuggestedFileName = "دليل_الأصناف", DefaultExtension = "xlsx",
              FileTypeChoices = new[] { new Avalonia.Platform.Storage.FilePickerFileType("Excel") { Patterns = new[] { "*.xlsx" } } } });
            if (file == null) return;
            ExcelImport.ExportItems(file.Path.LocalPath, Data.Db.ItemRowsFiltered(_itemsActiveOnly, _itemsNoGs1));
            OpenFile(file.Path.LocalPath);
            Toast("اتصدّر دليل الأصناف ✓");
        }
        catch (Exception e) { Toast("خطأ: " + e.Message); }
    }

    /// <summary>استيراد Excel: بيقرا نموذج الأصناف ويعمل upsert بالكود (موجود=تحديث، جديد=إضافة) — نقل import_items.</summary>
    private async void ImportItemsExcel()
    {
        try
        {
            var sp = Avalonia.Controls.TopLevel.GetTopLevel(this)?.StorageProvider;
            if (sp == null) { Toast("مش قادر أفتح منتقي الملفات"); return; }
            var files = await sp.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
            { Title = "استيراد دليل الأصناف", AllowMultiple = false,
              FileTypeFilter = new[] { new Avalonia.Platform.Storage.FilePickerFileType("Excel") { Patterns = new[] { "*.xlsx" } } } });
            var f = files?.FirstOrDefault();
            if (f == null) return;
            var res = ExcelImport.ImportItems(f.Path.LocalPath);
            ShowScreen(_activeScreen);   // إعادة بناء الشاشة = تحديث الجدول والـKPIs
            if (res.Errors.Count > 0 && res.Added == 0 && res.Updated == 0)
                Toast("مشكلة في الاستيراد: " + res.Errors[0]);
            else
                Toast($"اتضاف {res.Added}، واتحدّث {res.Updated} صنف" + (res.Errors.Count > 0 ? $" — {res.Errors.Count} سطر فيهم مشكلة" : ""));
        }
        catch (Exception e) { Toast("خطأ: " + e.Message); }
    }

    /// <summary>طباعة: بيطبع دليل الأصناف الظاهر (بنفس الفلاتر) — نقل print_view.</summary>
    private void PrintItemsList()
    {
        try { OpenFile(Print.ItemsList(Data.Db.ItemRowsFiltered(_itemsActiveOnly, _itemsNoGs1))); }
        catch (Exception e) { Toast("خطأ: " + e.Message); }
    }

    /// <summary>أزرار الأفعال حسب الشاشة (تشتغل على الصف المختار) — اعتماد/رفض/توجيه/خروج/مراجعة/فاتورة.</summary>
    private void BuildActionBar(string screen)
    {
        var bar = this.FindControl<StackPanel>("ActionBar")!;
        bar.Children.Clear();

        // key = قيمة أول عمود للصف المختار (رقم التصريح/الإذن). resolve بيحوّله لـ id الحقيقي.
        void Act(string label, bool primary, Func<string, long> resolve, Action<long> op, string okMsg)
        {
            var btn = new Button { Content = label };
            if (primary) btn.Classes.Add("primary");
            else { btn.Background = Avalonia.Media.Brushes.White; btn.BorderBrush = new SolidColorBrush(Color.Parse("#E3E8EF")); btn.BorderThickness = new Avalonia.Thickness(1); btn.Padding = new Avalonia.Thickness(14, 9); btn.CornerRadius = new Avalonia.CornerRadius(8); btn.Foreground = new SolidColorBrush(Color.Parse("#334155")); }
            btn.Click += (_, _) =>
            {
                var key = _table?.SelectedId;
                if (string.IsNullOrEmpty(key)) { Toast("اختار صف الأول"); return; }
                try
                {
                    long id = resolve(key);
                    if (id == 0) { Toast("مش لاقي الصف ده"); return; }
                    op(id); Toast(okMsg); ShowScreen(_activeScreen);
                }
                catch (VeneziaErp.Logic.Cycle.CycleError e) { Toast(e.Message); }
                catch (Exception e) { Toast("خطأ: " + e.Message); }
            };
            bar.Children.Add(btn);
        }

        Func<string, long> byPermit = Data.Db.PermitIdByNumber;
        Func<string, long> byDelivery = Data.Db.DeliveryIdByNumber;
        Func<string, long> byInvoice = Data.Db.InvoiceIdByNumber;

        void AddFlatBtn(string label, Action run)
        {
            var btn = new Button { Content = label };
            btn.Background = Avalonia.Media.Brushes.White; btn.BorderBrush = new SolidColorBrush(Color.Parse("#E3E8EF"));
            btn.BorderThickness = new Avalonia.Thickness(1); btn.Padding = new Avalonia.Thickness(14, 9);
            btn.CornerRadius = new Avalonia.CornerRadius(8); btn.Foreground = new SolidColorBrush(Color.Parse("#334155"));
            btn.Click += (_, _) => run();
            bar.Children.Add(btn);
        }

        // زرار طباعة: بيولّد مستند HTML للصف المختار ويفتحه
        void ActPrint(string label, Func<long, string> gen, Func<string, long> resolve)
        {
            var btn = new Button { Content = label };
            btn.Background = Avalonia.Media.Brushes.White; btn.BorderBrush = new SolidColorBrush(Color.Parse("#E3E8EF"));
            btn.BorderThickness = new Avalonia.Thickness(1); btn.Padding = new Avalonia.Thickness(14, 9);
            btn.CornerRadius = new Avalonia.CornerRadius(8); btn.Foreground = new SolidColorBrush(Color.Parse("#334155"));
            btn.Click += (_, _) =>
            {
                var key = _table?.SelectedId;
                if (string.IsNullOrEmpty(key)) { Toast("اختار صف الأول"); return; }
                long id = resolve(key);
                if (id == 0) { Toast("مش لاقي الصف ده"); return; }
                try
                {
                    string path = gen(id);
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
                    Toast("اتجهّز المستند للطباعة");
                }
                catch (Exception e) { Toast("خطأ: " + e.Message); }
            };
            bar.Children.Add(btn);
        }

        // زرار بيفتح فورمة (صرف إذن التسليم) للصف المختار
        void ActForm(string label, Func<long, Window> open, Func<string, long> resolve)
        {
            var btn = new Button { Content = label }; btn.Classes.Add("primary");
            btn.Click += (_, _) =>
            {
                var key = _table?.SelectedId;
                if (string.IsNullOrEmpty(key)) { Toast("اختار صف الأول"); return; }
                long id = resolve(key);
                if (id == 0) { Toast("مش لاقي الصف ده"); return; }
                var w = open(id); w.Closed += (_, _) => ShowScreen(_activeScreen); w.Show();
            };
            bar.Children.Add(btn);
        }

        switch (screen)
        {
            case "تصاريح مبيعات آجل":
                ActPrint("🖨 طباعة التصريح", Print.Permit, byPermit);
                break;
            case "اعتماد تصاريح البيع المحلي":
                Act("✓ اعتماد", true, byPermit, id => Data.Db.ApprovePermit(id, "محاسب"), "تم الاعتماد");
                Act("✗ رفض", false, byPermit, id => Data.Db.RejectPermit(id, "مرفوض من المحاسبة", "محاسب"), "تم رفض التصريح");
                AddFlatBtn("✓✓ اعتماد كل الظاهر", () => { int n = Data.Db.ApproveAllPendingLocal("محاسب"); Toast($"تم اعتماد {n} تصريح"); ShowScreen(_activeScreen); });
                ActPrint("🖨 طباعة", Print.Permit, byPermit);
                break;
            case "توجيه إذن الصرف للمخزن":
                Act("↪ توجيه للمخزن", false, byPermit, id => Data.Db.DirectToWarehouse(id, "مبيعات"), "تم التوجيه للمخزن");
                ActForm("🏭 صرف (إذن تسليم)", id => new DeliveryForm(id), byPermit);
                break;
            case "إذون تسليم مبيعات محلي":
                ActPrint("🖨 طباعة إذن التسليم", Print.Delivery, byDelivery);
                break;
            case "إصدار إذن التسليم والفاتورة":
                Act("🧾 إصدار إذن + فاتورة مسودة", true, byDelivery, id => Data.Db.SalesIssue(id, "مبيعات"), "تم إصدار الإذن والفاتورة");
                ActPrint("🖨 طباعة الإذن", Print.Delivery, byDelivery);
                break;
            case "بوابة الأمن (خروج الشحنات)":
                Act("✅ تصريح بالخروج", true, byDelivery, id => Data.Db.GateExit(id, "الأمن"), "اتصرّح بخروج الشحنة");
                ActPrint("🖨 طباعة إذن التسليم", Print.Delivery, byDelivery);
                break;
            case "مراجعة إذون تسليم المبيعات آجل":
                Act("✓ اعتماد للفوترة", true, byDelivery, id => Data.Db.ReviewApprove(id, "مراجع"), "تم الاعتماد للفوترة");
                Act("↩ رجوع للتعديل", false, byDelivery, id => Data.Db.ReviewReturn(id, "رجوع من المراجعة للتعديل", "مراجع"), "اترجع للمبيعات للتعديل");
                AddFlatBtn("⚖ كشف الفروق", () =>
                {
                    var key = _table?.SelectedId;
                    if (string.IsNullOrEmpty(key)) { Toast("اختار إذن الأول"); return; }
                    long id = byDelivery(key);
                    if (id == 0) { Toast("مش لاقي الإذن"); return; }
                    new DiffWindow(key, Data.Db.DeliveryVsPermit(id)).Show();
                });
                Act("🧾 فاتورة نهائية", false, byDelivery, id => Data.Db.IssueInvoice(id, "مبيعات"), "تم إصدار الفاتورة النهائية");
                break;
            // ===== النقدي (نفس دوال الدورة بالـid) =====
            case "توجيه إذن الصرف للمخزن (نقدي)":
                Act("↪ توجيه للمخزن", false, byPermit, id => Data.Db.DirectToWarehouse(id, "نقدي"), "تم التوجيه للمخزن");
                ActForm("🏭 صرف (إذن تسليم)", id => new DeliveryForm(id), byPermit);
                break;
            case "إصدار إذن التسليم والفاتورة نقدي":
                Act("🧾 إصدار إذن + فاتورة مسودة", true, byDelivery, id => Data.Db.SalesIssue(id, "نقدي"), "تم إصدار الإذن والفاتورة");
                ActPrint("🖨 طباعة الإذن", Print.Delivery, byDelivery);
                break;
            case "بوابة الأمن النقدي (خروج)":
                Act("✅ تصريح بالخروج", true, byDelivery, id => Data.Db.GateExit(id, "الأمن"), "اتصرّح بخروج الشحنة");
                ActPrint("🖨 طباعة إذن التسليم", Print.Delivery, byDelivery);
                break;
            case "مراجعة وفوترة النقدي":
                Act("✓ اعتماد للفوترة", true, byDelivery, id => Data.Db.ReviewApprove(id, "مراجع"), "تم الاعتماد للفوترة");
                Act("🧾 فاتورة نهائية", false, byDelivery, id => Data.Db.IssueInvoice(id, "مبيعات"), "تم إصدار الفاتورة النهائية");
                break;
            // ===== التصدير (بالدولار، معفى ض.ق.م — نفس دوال الدورة) =====
            case "توجيه إذن الصرف للمخزن (تصدير)":
                Act("↪ توجيه للمخزن", false, byPermit, id => Data.Db.DirectToWarehouse(id, "تصدير"), "تم التوجيه للمخزن");
                ActForm("🏭 صرف (إذن مخزن CPS)", id => new DeliveryForm(id), byPermit);
                break;
            case "إصدار إذن التسليم والفاتورة تصدير":
                Act("🧾 إصدار إذن + فاتورة تصدير", true, byDelivery, id => Data.Db.SalesIssue(id, "تصدير"), "تم إصدار إذن التصدير والفاتورة");
                ActPrint("🖨 طباعة الإذن", Print.Delivery, byDelivery);
                break;
            case "مراجعة وفوترة التصدير":
                Act("✅ تصريح بالخروج", false, byDelivery, id => Data.Db.GateExit(id, "الأمن"), "اتصرّح بخروج الشحنة");
                Act("✓ اعتماد للفوترة", true, byDelivery, id => Data.Db.ReviewApprove(id, "مراجع"), "تم الاعتماد للفوترة");
                Act("🧾 فاتورة نهائية", false, byDelivery, id => Data.Db.IssueInvoice(id, "تصدير"), "تم إصدار الفاتورة النهائية");
                break;
            case "فواتير المبيعات المحلية":
            case "فواتير المبيعات النقدية":
            case "فواتير التصدير":
                ActPrint("🖨 طباعة الفاتورة", Print.Invoice, byInvoice);
                AddFlatBtn("⤓ نموذج فاتورة Excel", DownloadTemplate);
                AddFlatBtn("⤒ استيراد Excel", ImportExcel);
                break;
        }
    }

    private async void DownloadTemplate()
    {
        try
        {
            var sp = Avalonia.Controls.TopLevel.GetTopLevel(this)?.StorageProvider;
            if (sp == null) { Toast("مش قادر أفتح منتقي الملفات"); return; }
            var file = await sp.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
            {
                Title = "حفظ نموذج فاتورة Excel",
                SuggestedFileName = "نموذج_فاتورة",
                DefaultExtension = "xlsx",
                FileTypeChoices = new[] { new Avalonia.Platform.Storage.FilePickerFileType("Excel") { Patterns = new[] { "*.xlsx" } } }
            });
            if (file == null) return;
            string path = file.Path.LocalPath;
            ExcelImport.SaveTemplate(path);
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
            Toast("اتنزّل النموذج — املاه وارجع استورده");
        }
        catch (Exception e) { Toast("خطأ: " + e.Message); }
    }

    private async void ImportExcel()
    {
        try
        {
            var sp = Avalonia.Controls.TopLevel.GetTopLevel(this)?.StorageProvider;
            if (sp == null) { Toast("مش قادر أفتح منتقي الملفات"); return; }
            var files = await sp.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
            {
                Title = "اختار ملف فاتورة Excel",
                AllowMultiple = false,
                FileTypeFilter = new[] { new Avalonia.Platform.Storage.FilePickerFileType("Excel") { Patterns = new[] { "*.xlsx" } } }
            });
            if (files.Count == 0) return;
            var res = ExcelImport.Import(files[0].Path.LocalPath, apply: true);
            if (res.Errors.Count > 0) Toast($"استورد {res.New} — فيه {res.Errors.Count} خطأ: {res.Errors[0]}");
            else Toast($"تم استيراد {res.New} فاتورة ✓");
            ShowScreen(_activeScreen);
        }
        catch (Exception e) { Toast("خطأ: " + e.Message); }
    }

    private void Toast(string msg)
    {
        var host = this.FindControl<Panel>("TableHost")!;
        var tb = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#1C2635")), CornerRadius = new Avalonia.CornerRadius(8),
            Padding = new Avalonia.Thickness(16, 10), HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Avalonia.Thickness(0, 0, 0, 20),
            Child = new TextBlock { Text = msg, Foreground = Avalonia.Media.Brushes.White, FontWeight = FontWeight.SemiBold }
        };
        host.Children.Add(tb);
    }
}
