using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using VeneziaErp.Data;
using VeneziaErp.Logic;

namespace VeneziaErp;

static class Program
{
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length >= 1 && args[0].StartsWith("--"))
        {
            switch (args[0])
            {
                case "--schematest": Tests.Schema(); return;
                case "--costtest": Tests.Cost(); return;
                case "--salestest": Tests.Sales(); return;
                case "--cycletest": Tests.CycleT(); return;
                case "--financetest": Tests.FinanceT(); return;
                case "--hrtest": Tests.HrT(); return;
                case "--tafqeettest": Tests.TafqeetT(); return;
                case "--savecheck": SaveCheck(); return;
                case "--cycledbtest": CycleDbTest(); return;
                case "--printsample": PrintSample(); return;
                case "--exceltest": ExcelTest(); return;
                case "--itemcrudtest": ItemCrudTest(); return;
                case "--itemsiotest": ItemsIoTest(); return;
                case "--shot":
                    CaptureShot(args.Length > 1 ? args[1] : "/tmp/venezia.png",
                                args.Length > 2 ? args[2] : null, args.Length > 3 ? args[3] : null);
                    return;
                case "--shotform":
                    CaptureForm(args.Length > 1 ? args[1] : "/tmp/form.png",
                                args.Length > 2 ? args[2] : "local");
                    return;
                case "--shotpicker":
                    CapturePicker(args.Length > 1 ? args[1] : "/tmp/picker.png");
                    return;
                case "--shotacct":
                    CaptureShot(args.Length > 1 ? args[1] : "/tmp/acct.png", "المالية", "شجرة التوجيه الحسابي");
                    return;
                case "--shotconn":
                    CaptureSimple(args.Length > 1 ? args[1] : "/tmp/conn.png", () => new ConnectionDialog());
                    return;
                case "--shotitemdialog":
                    CaptureSimple(args.Length > 1 ? args[1] : "/tmp/itemdialog.png", () => new ItemDialog(0) { Width = 580, Height = 700 });
                    return;
                case "--shotpreview":
                    CaptureSimple(args.Length > 1 ? args[1] : "/tmp/preview.png",
                        () => new ItemDialog(Data.Db.AllItems().First().Id, readOnly: true) { Width = 580, Height = 700 });
                    return;
                case "--shotsales":
                    CaptureSales(args.Length > 1 ? args[1] : "/tmp/sales");
                    return;
                case "--shotdelivery":
                    CaptureDelivery(args.Length > 1 ? args[1] : "/tmp/delivery.png");
                    return;
            }
        }
        AutoUpdate.CheckAndApply();   // تحديث تلقائي من فولدر السيرفر المحلي قبل فتح الواجهة
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static void CaptureShot(string path, string? cycle = null, string? screen = null)
    {
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .SetupWithoutStarting();
        var w = new MainWindow { Width = 1600, Height = 840 };
        w.Show();
        if (cycle != null && screen != null) w.OpenScreen(cycle, screen);
        for (int i = 0; i < 8; i++) Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame()?.Save(path);
        Console.WriteLine($"SHOT_OK {path}");
    }

    private static void CycleDbTest()
    {
        Db.Init(); Db.SeedDemo();
        int ok = 0, fail = 0;
        void C(string msg, bool cond) { Console.WriteLine((cond ? "✅ " : "❌ ") + msg); if (cond) ok++; else fail++; }
        string Q(string sql, params (string, object)[] ps)
        {
            using var c = Db.Open(); using var cmd = c.CreateCommand(); cmd.CommandText = sql;
            foreach (var (k, v) in ps) { var p = cmd.CreateParameter(); p.ParameterName = k; p.Value = v; cmd.Parameters.Add(p); }
            return cmd.ExecuteScalar()?.ToString() ?? "";
        }

        // 1) تصريح مقدّم للاعتماد: سطر واحد كراتين 100 (متر 144) سعر 85
        var (pid, pno) = Db.SavePermit("2026-12-28", 1, "آجل", "", "local",
            new[] { new Cycle.PermitLineInput { Code = "F6030011S", MPerBox = 1.44, Boxes = 100, ItemPrice = 85 } }, submit: true);
        C($"تصريح {pno} حالته بانتظار الاعتماد", Q("SELECT status FROM permits WHERE id=@i", ("@i", pid)) == Cycle.P_PENDING);

        // 2) اعتماد
        Db.ApprovePermit(pid, "محاسب");
        C("بعد الاعتماد: معتمد", Q("SELECT status FROM permits WHERE id=@i", ("@i", pid)) == Cycle.P_APPROVED);

        // 3) توجيه للمخزن
        C("التوجيه للمخزن اشتغل", Db.DirectToWarehouse(pid, "مبيعات"));
        C("wh_released=1", Q("SELECT wh_released FROM permits WHERE id=@i", ("@i", pid)) == "1");

        // 4) إذن تسليم: صرف 60 (جزئي)
        long lineId = long.Parse(Q("SELECT id FROM permit_lines WHERE permit_id=@i", ("@i", pid)));
        var (did, dno) = Db.CreateDelivery(pid, new Dictionary<long, double> { [lineId] = 60 }, user: "أمين مخزن");
        C($"إذن تسليم {dno} اتعمل", did > 0);
        C("التصريح بقى مصروف جزئي", Q("SELECT status FROM permits WHERE id=@i", ("@i", pid)) == Cycle.P_PARTIAL);
        C("المصروف في السطر=60", Q("SELECT delivered_boxes FROM permit_lines WHERE id=@i", ("@i", lineId)) == "60");
        C("إجمالي الإذن=8372.16", Q("SELECT total FROM deliveries WHERE id=@i", ("@i", did)) == "8372.16");
        C("خصم المخزون سالب (-86.4 متر)", Q("SELECT SUM(qty) FROM stock_moves WHERE notes LIKE @n", ("@n", $"%{dno}%")) == "-86.4");

        // 5) المبيعات تطلّع الفاتورة (مسودة) → الإذن للأمن
        string invNo = Db.SalesIssue(did, "مبيعات");
        C($"فاتورة {invNo} اتعملت مسودة", Q("SELECT status FROM invoices WHERE number=@n", ("@n", invNo)) == "مسودة");
        C("الإذن بقى بانتظار الخروج", Q("SELECT status FROM deliveries WHERE id=@i", ("@i", did)) == Cycle.D_WAIT);

        // 6) بوابة الأمن: خروج
        Db.GateExit(did, "أمن");
        C("الإذن خرج", Q("SELECT status FROM deliveries WHERE id=@i", ("@i", did)) == Cycle.D_OUT);

        // 7) المراجعة: اعتماد للفوترة
        Db.ReviewApprove(did, "مراجع");
        C("الإذن معتمد للفوترة", Q("SELECT status FROM deliveries WHERE id=@i", ("@i", did)) == Cycle.D_APPROVED);

        // 8) إصدار الفاتورة النهائية
        string fin = Db.IssueInvoice(did, "مبيعات");
        C($"الفاتورة {fin} بقت نهائية", Q("SELECT status FROM invoices WHERE number=@n", ("@n", fin)) == "نهائية");
        C("الإذن تمت فوترته", Q("SELECT status FROM deliveries WHERE id=@i", ("@i", did)) == Cycle.D_INVOICED);
        C("إجمالي الفاتورة=8372.16", Q("SELECT total FROM invoices WHERE number=@n", ("@n", fin)) == "8372.16");

        Console.WriteLine($"\nنتيجة دورة المبيعات الكاملة: {ok} ناجح / {fail} فاشل");
        Console.WriteLine(fail == 0 ? "CYCLEDB_OK ✓" : "CYCLEDB_FAIL ✗");
    }

    private static void CaptureSales(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        AppBuilder.Configure<App>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont().SetupWithoutStarting();
        Db.Init(); Db.SeedDemo();   // كتالوج حقيقي + معاملات ديمو للمعاينة
        var w = new MainWindow { Width = 1360, Height = 840 };
        w.Show();
        var screens = new (string Cyc, string Scr)[]
        {
            ("المبيعات المحلية","دليل أصناف المبيعات"),
            ("المبيعات المحلية","تعديل أسعار الأصناف"),
            ("المبيعات المحلية","دليل أصناف المبيعات (GS1)"),
            ("المبيعات المحلية","الوكلاء محلي (العملاء)"),
            ("المبيعات المحلية","تصاريح مبيعات آجل"),
            ("المبيعات المحلية","اعتماد تصاريح البيع المحلي"),
            ("المبيعات المحلية","توجيه إذن الصرف للمخزن"),
            ("المبيعات المحلية","إذون تسليم مبيعات محلي"),
            ("المبيعات المحلية","إصدار إذن التسليم والفاتورة"),
            ("المبيعات المحلية","مراجعة إذون تسليم المبيعات آجل"),
            ("المبيعات المحلية","إذون تسليم محلي (الأرشيف)"),
            ("المبيعات المحلية","استعلام منصرف الأصناف بإذون"),
            ("المبيعات المحلية","فواتير المبيعات المحلية"),
            ("المبيعات المحلية","بيان المبيعات"),
            ("المبيعات المحلية","المرتجعات"),
            ("النقدية","فواتير المبيعات النقدية"),
            ("النقدية","تصاريح مبيعات نقدي"),
            ("التصدير","الوكلاء تصدير (العملاء)"),
            ("التصدير","تصاريح مبيعات التصدير"),
            ("التصدير","فواتير التصدير"),
        };
        int i = 0;
        foreach (var (cyc, scr) in screens)
        {
            i++;
            w.OpenScreen(cyc, scr);
            for (int k = 0; k < 6; k++) Dispatcher.UIThread.RunJobs();
            string safe = scr.Replace(" ", "_").Replace("(", "").Replace(")", "");
            string path = System.IO.Path.Combine(dir, $"{i:D2}_{safe}.png");
            w.CaptureRenderedFrame()?.Save(path);
            Console.WriteLine($"SHOT {i:D2} {scr}");
        }
        Console.WriteLine("SALES_DONE");
    }

    private static void CaptureDelivery(string path)
    {
        AppBuilder.Configure<App>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont().SetupWithoutStarting();
        Db.Init(); Db.SeedDemo();
        // اعمل تصريح معتمد عشان يبقى فيه سطور للصرف
        var (pid, _) = Db.SavePermit("2026-12-28", 1, "آجل", "", "local",
            new[] {
                new Cycle.PermitLineInput { Code="F6030011S", MPerBox=1.62, Boxes=100, ItemPrice=87.72 },
                new Cycle.PermitLineInput { Code="F6565011S", MPerBox=1.46, Boxes=50, ItemPrice=87.72 },
            }, submit: true);
        Db.ApprovePermit(pid, "محاسب"); Db.DirectToWarehouse(pid, "مبيعات");
        var w = new DeliveryForm(pid) { Width = 1300, Height = 760 };
        w.Show(); w.DemoPartial();
        for (int i = 0; i < 10; i++) Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame()?.Save(path);
        Console.WriteLine($"SHOT_OK {path}");
    }

    private static void CaptureSimple(string path, Func<Avalonia.Controls.Window> make)
    {
        AppBuilder.Configure<App>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont().SetupWithoutStarting();
        Db.Init(); Db.SeedCatalog();
        var w = make(); w.Show();
        for (int i = 0; i < 10; i++) Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame()?.Save(path);
        Console.WriteLine($"SHOT_OK {path}");
    }

    private static void CapturePicker(string path)
    {
        AppBuilder.Configure<App>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont().SetupWithoutStarting();
        Db.Init(); Db.SeedDemo();
        var w = new ItemPicker(false) { Width = 980, Height = 620 };
        w.Show();
        for (int i = 0; i < 10; i++) Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame()?.Save(path);
        Console.WriteLine($"SHOT_OK {path}");
    }

    private static void ItemsIoTest()
    {
        Db.Init(); Db.SeedCatalog();
        int ok = 0, fail = 0;
        void C(string m, bool c) { Console.WriteLine((c ? "✅ " : "❌ ") + m); if (c) ok++; else fail++; }

        // 1) تصدير الأصناف الظاهرة (النشط بس)
        var rows = Db.ItemRowsFiltered(true, false);
        string xls = "/tmp/items_export_test.xlsx";
        ExcelImport.ExportItems(xls, rows);
        C($"اتصدّر ملف فيه {rows.Count} صنف", System.IO.File.Exists(xls) && rows.Count > 1000);

        // 2) تصدير نموذج ثم استيراده: صنف جديد + تحديث سعر صنف موجود
        string tpl = "/tmp/items_import_test.xlsx";
        using (var wb = new ClosedXML.Excel.XLWorkbook())
        {
            var ws = wb.Worksheets.Add("دليل الأصناف"); ws.RightToLeft = true;
            string[] head = { "كود الصنف", "اسم الصنف", "باركود GS1", "المقاس", "الفئة العامة", "النوع", "الفرز", "مواصفات التسعير", "اللون", "البلاطات", "المتر", "السعر", "السعر بالدولار", "حد الطلب (م2)", "الحالة" };
            for (int i = 0; i < head.Length; i++) ws.Cell(1, i + 1).Value = head[i];
            // صنف جديد
            string[] nw = { "IOTEST-9", "صنف استيراد اختبار", "6221999999999", "30×60", "بورسلين", "حوائط", "تاني", "عادي", "أزرق", "6", "1.8", "120", "4.5", "100", "نشط" };
            for (int i = 0; i < nw.Length; i++) ws.Cell(2, i + 1).Value = nw[i];
            // تحديث سعر أول صنف موجود (نفس الكود، سعر جديد 777)
            string exCode = rows[0][0];
            string[] up = { exCode, "", "", "", "", "", "", "", "", "", "", "777", "", "", "" };
            for (int i = 0; i < up.Length; i++) ws.Cell(3, i + 1).Value = up[i];
            wb.SaveAs(tpl);
        }
        double oldMeters = Db.ItemFullById(Db.ItemByCode(rows[0][0])!.Id)!.MetersPerBox;
        var res = ExcelImport.ImportItems(tpl);
        C($"الاستيراد: اتضاف {res.Added} واتحدّث {res.Updated} (أخطاء={res.Errors.Count})", res.Added == 1 && res.Updated == 1);
        var created = Db.ItemByCode("IOTEST-9");
        C($"الصنف الجديد اتضاف بالفرز «ثاني» (={created?.Sorting})", created?.Sorting == "ثاني");
        var upd = Db.ItemFullById(Db.ItemByCode(rows[0][0])!.Id)!;
        C($"سعر الصنف الموجود اتحدّث لـ777 (={upd.Price})", Math.Abs(upd.Price - 777) < 0.001);
        C($"الحقول اللي اتسابت فاضية ماتمسحتش (المتر={upd.MetersPerBox}=القديم {oldMeters})", Math.Abs(upd.MetersPerBox - oldMeters) < 0.001);

        // 3) طباعة الدليل → HTML اتكتب
        string html = Print.ItemsList(rows);
        C("ملف الطباعة HTML اتكتب", System.IO.File.Exists(html));

        Console.WriteLine($"\nنتيجة استيراد/تصدير/طباعة الأصناف: {ok} ناجح / {fail} فاشل");
        Console.WriteLine(fail == 0 ? "ITEMSIO_OK ✓" : "ITEMSIO_FAIL ✗");
    }

    private static void ItemCrudTest()
    {
        Db.Init(); Db.SeedCatalog();
        int ok = 0, fail = 0;
        void C(string m, bool c) { Console.WriteLine((c ? "✅ " : "❌ ") + m); if (c) ok++; else fail++; }

        // إضافة صنف جديد
        var it = new Db.ItemFull { Code = "TEST-1", Name = "صنف اختبار", Size = "٦٠×٦٠", Kind = "أرضيات", Sorting = "اول", Color = "أبيض", MetersPerBox = 1.44, Price = 90 };
        string? e1 = Db.SaveItem(it);
        C($"إضافة صنف جديد (خطأ={e1 ?? "لا"})", e1 == null);
        var saved = Db.ItemByCode("TEST-1");
        C($"اتحفظ بالفرز المتوحّد «أول» (={saved?.Sorting})", saved?.Sorting == "أول");

        // كود مكرر يترفض
        string? e2 = Db.SaveItem(new Db.ItemFull { Code = "TEST-1", Name = "تاني" });
        C($"الكود المكرر بيترفض ({e2})", e2 == "الكود ده موجود");

        // كود فاضي يترفض
        string? e3 = Db.SaveItem(new Db.ItemFull { Code = "", Name = "x" });
        C($"الكود الفاضي بيترفض ({e3})", e3 == "الكود مطلوب");

        // GS1 حروف يترفض
        string? e4 = Db.SaveItem(new Db.ItemFull { Code = "TEST-2", Name = "y", Gs1 = "ABC" });
        C($"GS1 بحروف بيترفض ({e4})", e4 == "باركود GS1 لازم أرقام بس");

        // تعديل
        var full = Db.ItemFullById(saved!.Id)!; full.Price = 120;
        Db.SaveItem(full);
        C($"التعديل اتحفظ (السعر={Db.ItemByCode("TEST-1")?.Price})", Math.Abs((Db.ItemByCode("TEST-1")?.Price ?? 0) - 120) < 0.001);

        // حذف (من غير حركات → بيتحذف فعلًا)
        var (del, deact) = Db.DeleteItems(new[] { saved.Id });
        C($"الحذف بدون حركات بيحذف فعلًا (محذوف={del} معطّل={deact})", del == 1 && deact == 0);
        C("الصنف اتشال", Db.ItemByCode("TEST-1") == null);

        Console.WriteLine($"\nنتيجة CRUD الأصناف: {ok} ناجح / {fail} فاشل");
        Console.WriteLine(fail == 0 ? "ITEMCRUD_OK ✓" : "ITEMCRUD_FAIL ✗");
    }

    private static void ExcelTest()
    {
        Db.Init(); Db.SeedCatalog();
        string tpl = "/tmp/نموذج_فاتورة.xlsx";
        ExcelImport.SaveTemplate(tpl);
        Console.WriteLine("TEMPLATE " + tpl);
        // املأ النموذج: فاتورة IMP-900 لعميل كوده القديم=1، صنفين
        using (var wb = new ClosedXML.Excel.XLWorkbook(tpl))
        {
            var ws = wb.Worksheet("فاتورة 1");
            // الخانات الصفرا: C4=رقم الفاتورة ... نحدد صفوف الهيدر (العنوان في B، القيمة في C)
            // رقم الفاتورة
            SetHead(ws, "رقم الفاتورة", "IMP-900");
            SetHead(ws, "كود العميل", "1");
            SetHead(ws, "طريقة الدفع", "آجل");
            // صفوف الأصناف تبدأ بعد صف العناوين (نلاقيه)
            int hr = 0;
            for (int r = 1; r <= 40; r++) if (ws.Cell(r, 2).GetString().Trim() == "كود الصنف" || ws.Cell(r, 1).GetString().Trim() == "م") { hr = r; break; }
            // اكتب في عمود «كود الصنف» و«الكراتين»
            int cCode = 2, cBox = 6;
            for (int i = 0; i < 40; i++) { if (ws.Cell(hr, i + 1).GetString().Trim() == "كود الصنف") cCode = i + 1; if (ws.Cell(hr, i + 1).GetString().Trim() == "الكراتين") cBox = i + 1; }
            ws.Cell(hr + 1, cCode).Value = "F6030011S"; ws.Cell(hr + 1, cBox).Value = 100;
            ws.Cell(hr + 2, cCode).Value = "F6565011S"; ws.Cell(hr + 2, cBox).Value = 50;
            wb.Save();
        }
        var res = ExcelImport.Import(tpl, apply: true);
        Console.WriteLine($"استورد: {res.New} فاتورة، {res.Errors.Count} خطأ");
        foreach (var e in res.Errors) Console.WriteLine("  ✗ " + e);
        // تأكيد
        string total = Q1("SELECT total FROM invoices WHERE number='IMP-900'");
        string nlines = Q1("SELECT COUNT(*) FROM invoice_lines WHERE invoice_id=(SELECT id FROM invoices WHERE number='IMP-900')");
        string stock = Q1("SELECT COUNT(*) FROM stock_moves WHERE notes='IMP-900' AND qty<0");
        string gs1 = Q1("SELECT gs1 FROM invoice_lines WHERE invoice_id=(SELECT id FROM invoices WHERE number='IMP-900') LIMIT 1");
        Console.WriteLine($"فاتورة IMP-900: إجمالي={total} سطور={nlines} حركات مخزون سالبة={stock} GS1={gs1}");
        bool ok = res.New == 1 && nlines == "2" && stock == "2" && gs1.Length > 0;
        Console.WriteLine(ok ? "EXCEL_OK ✓" : "EXCEL_FAIL ✗");
    }

    static void SetHead(ClosedXML.Excel.IXLWorksheet ws, string label, string value)
    {
        for (int r = 1; r <= 20; r++)
            for (int cexist = 1; cexist <= 6; cexist++)
                if (ws.Cell(r, cexist).GetString().Trim() == label)
                { ws.Cell(r, cexist + 1).Value = value; return; }
    }

    private static void PrintSample()
    {
        Db.Init(); Db.SeedDemo();
        // اعمل دورة كاملة عشان يبقى فيه تصريح وإذن وفاتورة حقيقيين للطباعة
        var (pid, _) = Db.SavePermit("2026-12-28", 1, "آجل", "عينة طباعة", "local",
            new[] {
                new Cycle.PermitLineInput { Code="F6030011S", MPerBox=1.62, Boxes=100, ItemPrice=87.72 },
                new Cycle.PermitLineInput { Code="F6565011S", MPerBox=1.46, Boxes=50, ItemPrice=87.72, DiscountPct=5 },
            }, submit: true);
        Db.ApprovePermit(pid, "أحمد المحاسب"); Db.DirectToWarehouse(pid, "المبيعات");
        long lid = long.Parse(Q1($"SELECT id FROM permit_lines WHERE permit_id={pid} LIMIT 1"));
        var (did, _) = Db.CreateDelivery(pid, new Dictionary<long, double> { [lid] = 100 }, "س ١٢٣٤", "محمود السائق", "01000000000", "", "أمين المخزن");
        string invNo = Db.SalesIssue(did, "المبيعات");
        long invId = Db.InvoiceIdByNumber(invNo);
        Console.WriteLine("PERMIT_HTML " + Print.Permit(pid));
        Console.WriteLine("DELIVERY_HTML " + Print.Delivery(did));
        Console.WriteLine("INVOICE_HTML " + Print.Invoice(invId));
    }

    static string Q1(string sql)
    {
        using var c = Db.Open(); using var cmd = c.CreateCommand(); cmd.CommandText = sql;
        return cmd.ExecuteScalar()?.ToString() ?? "";
    }

    private static void SaveCheck()
    {
        Db.Init(); Db.SeedDemo();
        var inputs = new[]
        {
            new Cycle.PermitLineInput { Code="F6030011S", MPerBox=1.44, Boxes=100, ItemPrice=85 },
            new Cycle.PermitLineInput { Code="F6565011S", MPerBox=1.6,  Boxes=50,  ItemPrice=65, DiscountPct=10 },
        };
        var (id, number) = Db.SavePermit("2026-12-28", 1, "آجل", "فحص", "local", inputs, submit: true);
        // اقرأ الإجمالي المحفوظ من قاعدة البيانات
        using var c = Db.Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT total,boxes,meters,status,(SELECT COUNT(*) FROM permit_lines WHERE permit_id=@id) FROM permits WHERE id=@id";
        var p = cmd.CreateParameter(); p.ParameterName = "@id"; p.Value = id; cmd.Parameters.Add(p);
        using var r = cmd.ExecuteReader(); r.Read();
        double total = r.GetDouble(0), boxes = r.GetDouble(1), meters = r.GetDouble(2);
        string status = r.GetString(3); long nLines = r.GetInt64(4);
        bool ok = Math.Abs(total - 19288.8) < 0.001 && Math.Abs(boxes - 150) < 0.001
                  && Math.Abs(meters - 224) < 0.001 && status == Cycle.P_PENDING && nLines == 2;
        Console.WriteLine($"حُفظ تصريح {number}: إجمالي={total} كراتين={boxes} أمتار={meters} حالة={status} سطور={nLines}");
        Console.WriteLine(ok ? "SAVECHECK_OK ✓ — الأرقام المحفوظة مطابقة" : "SAVECHECK_FAIL ✗");
    }

    private static void CaptureForm(string path, string channel)
    {
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .SetupWithoutStarting();
        Db.Init();
        Db.SeedDemo();
        var w = new PermitForm(channel) { Width = 1240, Height = 860 };
        w.Show();
        if (Environment.GetCommandLineArgs().Any(a => a == "many")) w.DemoFillMany(50);
        else w.DemoFill();
        for (int i = 0; i < 10; i++) Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame()?.Save(path);
        Console.WriteLine($"SHOT_OK {path}");
    }
}
