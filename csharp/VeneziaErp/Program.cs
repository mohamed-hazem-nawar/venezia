using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using VeneziaErp.Data;
using VeneziaErp.Logic;

namespace VeneziaErp;

static class Program
{
    /// <summary>محطة الكارت والوسيط بيرسموا من غير كارت الشاشة (أضمن على الأجهزة القديمة)، و --soft للبرنامج كله لو طلع أسود.</summary>
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>().UsePlatformDetect().With(new Win32PlatformOptions { RenderingMode = Environment.GetCommandLineArgs().Any(a => a is "--soft" or "--kiosk" or "--agent") ? new[] { Win32RenderingMode.Software } : new[] { Win32RenderingMode.AngleEgl, Win32RenderingMode.Software } }).WithInterFont().LogToTrace();

    [STAThread]
    static void Main(string[] args)
    {
        // SQL Server بيرفض InvariantGlobalization، فبنثبّت الثقافة بإيدنا: ويندوز عربي مايغيّرش شكل الأرقام والتواريخ (٫ أو هجري)
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.InvariantCulture;
        if (args.Length >= 1 && args[0].StartsWith("--"))
        {
            switch (args[0])
            {
                case "--sqltest": { using var rep = args.Length > 1 ? new StreamWriter(args[1], false, new System.Text.UTF8Encoding(true)) { AutoFlush = true } : null; if (rep != null) Console.SetOut(rep); try { Environment.ExitCode = SqlTests.Run(); } catch (Exception e) { Console.WriteLine("❌ وقع: " + e); Environment.ExitCode = 1; } return; }
                case "--schematest": Tests.Schema(); return;
                case "--migtest": Tests.MigT(); return;
                case "--whtest": Tests.WhT(); return;
                case "--costtest": Tests.Cost(); return;
                case "--salestest": Tests.Sales(); return;
                case "--cycletest": Tests.CycleT(); return;
                case "--financetest": Tests.FinanceT(); return;
                case "--hrtest": Tests.HrT(); return;
                case "--tafqeettest": Tests.TafqeetT(); return;
                case "--saledump": SaleTests.Dump(args[1], args[2], args[3]); return;
                case "--etadump": SaleTests.EtaDump(args[1], args[2], args[3], args[4]); return;
                case "--etaflow": Environment.ExitCode = SaleTests.EtaFlow(args[1], args[2], args[3], args[4], args[5]); return;
                case "--etaui": FinUiTests.EtaUi(args[1], args[2], args[3], args[4], args[5], args[6]); return;
                case "--xlsdump": SaleTests.XlsDump(args[1], args[2], args[3..]); return;
                case "--saleimp": SaleTests.Imp(args[1]); return;
                case "--saleflow": Db.SetDbPath(args[1]); Session.Login("admin", "admin1234"); Environment.ExitCode = SaleTests.Flow(); return;
                case "--fix43": Db.SetDbPath(args[1]); Session.Login("admin", "admin1234"); Environment.ExitCode = Batch43Tests.Run(); return;
                case "--fix44": Db.SetDbPath(args[1]); Db.Init(); Session.Login("admin", "admin1234"); Environment.ExitCode = Batch44Tests.Run(); return;
                case "--fix45": Db.SetDbPath(args[1]); Db.Init(); Session.Login("admin", "admin1234"); Environment.ExitCode = Batch45Tests.Run(); return;
                case "--saleui": FinUiTests.SaleRun(args[1], args[2], args[3]); return;
                case "--hrui": FinUiTests.HrRun(args[1], args[2]); return;
                case "--repdump": HrTests.Reports(args[1], args[2], args[3]); return;
                case "--hrdump": HrTests.Dump(args[1], args[2]); return;
                case "--finops": FinTests.Ops(args[1], args[2]); return;
                case "--findump": FinTests.Dump(args[1], args[2]); return;
                case "--finimport": FinTests.Import(args[1], args[2], args[3], args[4]); return;
                case "--trashall": FinTests.TrashAll(args[1]); return;
                case "--finui": FinUiTests.Run(args[1], args[2]); return;
                case "--opsui": FinUiTests.Ops(args[1], args[2], args[3]); return;
                case "--shot":
                    CaptureShot(args.Length > 1 ? args[1] : "/tmp/venezia.png",
                                args.Length > 2 ? args[2] : null, args.Length > 3 ? args[3] : null);
                    return;
                case "--shotpicker":
                    CapturePicker(args.Length > 1 ? args[1] : "/tmp/picker.png");
                    return;
                case "--shotacct":
                    CaptureShot(args.Length > 1 ? args[1] : "/tmp/acct.png", "المالية", "شجرة التوجيه الحسابي");
                    return;
                case "--recovertest":                                  // مفتاح الطوارئ على قاعدة فاضية: دورة كاملة
                    {
                        Db.Init(); Session.CreateFirstAdmin("Hossam", "x", "old-pass"); int bad = 0; void Ck(string m, bool ok) { Console.WriteLine((ok ? "✅ " : "❌ ") + m); if (!ok) bad++; } bool Err(Action a, string has) { try { a(); return false; } catch (Data.FinError e) { return e.Message.Contains(has); } }
                        Ck("مفيش مفتاح", Err(() => Data.Fin.Adm.RecoveryReset("x", "hossam", "new-pass"), "مفيش مفتاح")); string k = Data.Fin.Adm.RecoveryKey(); Ck("المفتاح متشفّر", !Data.Fin.Setting("recovery_hash").Contains(k));
                        Ck("كلمة قصيرة", Err(() => Data.Fin.Adm.RecoveryReset(k, "hossam", "123"), "6 حروف")); Ck("مش مدير", Err(() => Data.Fin.Adm.RecoveryReset(k, "nobody", "new-pass"), "مش مدير")); Ck("مفتاح غلط", Err(() => Data.Fin.Adm.RecoveryReset("WRONG", "hossam", "new-pass"), "غلط"));
                        Data.Fin.Adm.RecoveryReset(k.ToLowerInvariant().Replace("-", " "), "hossam", "new-pass"); Ck("الجديدة بتدخل", Session.Login("Hossam", "new-pass")); Ck("القديمة لأ", !Session.Login("Hossam", "old-pass")); Ck("مرة واحدة بس", Err(() => Data.Fin.Adm.RecoveryReset(k, "hossam", "again-pass"), "مفيش مفتاح"));
                        k = Data.Fin.Adm.RecoveryKey(); for (int i = 0; i < 5; i++) Err(() => Data.Fin.Adm.RecoveryReset("WRONG", "hossam", "new-pass"), ""); Ck("قفل بعد 5 غلط حتى بالمفتاح الصح", Err(() => Data.Fin.Adm.RecoveryReset(k, "hossam", "new-pass"), "محاولات غلط كتير")); Console.WriteLine(bad == 0 ? "RECOVER_OK" : "RECOVER_BAD"); return;
                    }
                case "--shotlogin":                                    // شاشة الدخول وفيها أسماء متسيّفة
                    Logins.File_ = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "logins_shot.txt"); Logins.Remember("Mona"); Logins.Remember("Hossam"); Logins.Remember("mona");
                    if (string.Join(",", Logins.Names()) != "mona,Hossam") throw new Exception("أسماء الدخول");
                    CaptureSimple(args.Length > 1 ? args[1] : "/tmp/login.png", () => { if (Session.NoUsers()) Session.CreateFirstAdmin("Hossam", "x", "test1234"); return new MainWindow { Width = 1100, Height = 720 }; });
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
            }
        }
        if (!One.First(args)) return;   // مفتوح قبل كده: اتفتح نفس الشباك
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




    static void SetHead(ClosedXML.Excel.IXLWorksheet ws, string label, string value)
    {
        for (int r = 1; r <= 20; r++)
            for (int cexist = 1; cexist <= 6; cexist++)
                if (ws.Cell(r, cexist).GetString().Trim() == label)
                { ws.Cell(r, cexist + 1).Value = value; return; }
    }


    static string Q1(string sql)
    {
        using var c = Db.Open(); using var cmd = c.CreateCommand(); cmd.CommandText = sql;
        return cmd.ExecuteScalar()?.ToString() ?? "";
    }


}
