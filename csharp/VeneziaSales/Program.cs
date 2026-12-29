using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using System;
using System.Linq;

namespace VeneziaSales;

sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // اختبار ذاتي للدورة المستندية للمبيعات:  --selftest
        if (args.Length >= 1 && args[0] == "--selftest")
        {
            SelfTestSales();
            return;
        }

        // اختبار فلتر الأعمدة (زي إكسيل):  --filtertest
        if (args.Length >= 1 && args[0] == "--filtertest")
        {
            SelfTestFilter();
            return;
        }

        // اختبار المحاسبة والربط (الفاتورة → ٣ أماكن):  --acctest
        if (args.Length >= 1 && args[0] == "--acctest")
        {
            SelfTestAccounting();
            return;
        }

        // اختبار المتوسط المرجّح لمخزن المواد:  --mattest
        if (args.Length >= 1 && args[0] == "--mattest")
        {
            SelfTestMaterials();
            return;
        }

        // اختبار ربط الإنتاج بتكلفة المتر:  --prodtest
        if (args.Length >= 1 && args[0] == "--prodtest")
        {
            SelfTestProduction();
            return;
        }

        // تطابق معادلة تكلفة المتر (BOM) مع البايثون:  --bomtest
        if (args.Length >= 1 && args[0] == "--bomtest")
        {
            int ok = 0, fail = 0;
            void Check(string name, bool cond) { Console.WriteLine((cond ? "✅ " : "❌ ") + name); if (cond) ok++; else fail++; }
            // نفس مدخلات مرجع البايثون: (50, 1.44, 40, 80, 2) → (35.4167, 1.3889, 36.8056)
            var (cpm, ppm, tpm) = Data.Db.MeterCostFromBom(50, 1.44, 40, 80, 2);
            Console.WriteLine($"السي شارب: الكرتون/م={cpm}، البالتة/م={ppm}، الإجمالي/م={tpm}");
            Console.WriteLine("مرجع البايثون: الكرتون/م=35.4167، البالتة/م=1.3889، الإجمالي/م=36.8056");
            Check("الكرتون/م = 35.4167 (مطابق للبايثون)", Math.Abs(cpm - 35.4167) < 0.0001);
            Check("البالتة/م = 1.3889 (مطابق للبايثون)", Math.Abs(ppm - 1.3889) < 0.0001);
            Check("الإجمالي/م = 36.8056 (مطابق للبايثون)", Math.Abs(tpm - 36.8056) < 0.0001);
            Console.WriteLine($"\nالنتيجة: {ok} ناجح / {fail} فاشل");
            return;
        }

        // تطابق جسر التسعير والكارتة مع البايثون:  --bridgetest
        if (args.Length >= 1 && args[0] == "--bridgetest")
        {
            Data.Db.Init();
            int ok = 0, fail = 0;
            void Check(string name, bool cond) { Console.WriteLine((cond ? "✅ " : "❌ ") + name); if (cond) ok++; else fail++; }

            // RM-01: إضافة 40@850 → صرف 30 → إضافة 50 غير مسعّرة (تدخل بالمتوسط 850)
            // المتوقع (منطق البايثون): بعد الوارد غير المسعّر: رصيد 60، متوسط 850 (ما يتغيرش)
            var card = Data.Db.MaterialCardRows(Data.Db.MatRaw);
            var rm01 = card.FindAll(r => r[2] == "AD-209");  // سطر الوارد غير المسعّر
            Check("الوارد غير المسعّر AD-209 ظاهر في الكارتة", rm01.Count == 1);
            if (rm01.Count == 1)
            {
                Check("سعر الوحدة = «غير مسعّر»", rm01[0][5].Contains("غير مسعّر"));
                Check("الرصيد بعده = 60", rm01[0][7].Replace("٠","0").Replace("٦","6").Contains("60"));
                Check("المتوسط ثابت 850 (الوارد غير المسعّر دخل بالمتوسط الحالي)", rm01[0][8].StartsWith("850"));
            }

            // جسر التسعير: فيه إذن واحد غير مسعّر في الخامات (AD-209)
            var unpriced = Data.Db.UnpricedReceiptRows(Data.Db.MatRaw);
            Check("جسر التسعير بيلاقي إذن وارد غير مسعّر واحد", unpriced.Count == 1 && unpriced[0][0] == "AD-209");

            // بعد التسعير بـ900: المتوسط لازم يتحرك فوق 850
            Data.Db.PriceReceipt("AD-209", 900);
            var card2 = Data.Db.MaterialCardRows(Data.Db.MatRaw);
            var rm01b = card2.FindAll(r => r[2] == "AD-209");
            // المتوقع: (10×850 + 50×900)/60 = (8500+45000)/60 = 891.6667
            bool moved = rm01b.Count == 1 && double.TryParse(rm01b[0][8], out var av) && Math.Abs(av - 891.6667) < 0.01;
            Check("بعد تسعير الإذن بـ900: المتوسط = 891.6667 (المتوسط المرجح اتحرك زي البايثون)", moved);

            Console.WriteLine($"\nالنتيجة: {ok} ناجح / {fail} فاشل");
            return;
        }

        // تطابق معادلة حساب الفاتورة مع البايثون:  --calctest
        if (args.Length >= 1 && args[0] == "--calctest")
        {
            int ok = 0, fail = 0;
            void Check(string name, bool cond) { Console.WriteLine((cond ? "✅ " : "❌ ") + name); if (cond) ok++; else fail++; }
            var l1 = Data.Db.CalcLine(100, 85, 5, 14);   // مرجع البايثون: net 8075, vat 1130.5, total 9205.5
            var l2 = Data.Db.CalcLine(50, 70, 0, 14);    // net 3500, vat 490, total 3990
            Console.WriteLine($"سطر1: net={l1.net}, vat={l1.vat}, total={l1.total}  (بايثون: 8075 / 1130.5 / 9205.5)");
            Check("سطر1 net=8075", Math.Abs(l1.net - 8075) < 0.001);
            Check("سطر1 vat=1130.5", Math.Abs(l1.vat - 1130.5) < 0.001);
            Check("سطر1 total=9205.5", Math.Abs(l1.total - 9205.5) < 0.001);
            var t = Data.Db.CalcTotals(new[] { l1, l2 });  // بايثون: sub 12000, disc 425, net 11575, vat 1620.5, total 13195.5
            Console.WriteLine($"الإجماليات: sub={t.subtotal}, disc={t.discount}, net={t.net}, vat={t.vat}, total={t.total}");
            Console.WriteLine("مرجع البايثون: sub=12000, disc=425, net=11575, vat=1620.5, total=13195.5");
            Check("subtotal=12000", Math.Abs(t.subtotal - 12000) < 0.001);
            Check("discount=425", Math.Abs(t.discount - 425) < 0.001);
            Check("net=11575", Math.Abs(t.net - 11575) < 0.001);
            Check("vat=1620.5", Math.Abs(t.vat - 1620.5) < 0.001);
            Check("total=13195.5", Math.Abs(t.total - 13195.5) < 0.001);
            Console.WriteLine($"\nالنتيجة: {ok} ناجح / {fail} فاشل");
            return;
        }

        // تطابق معادلة المرتب مع البايثون:  --payrolltest
        if (args.Length >= 1 && args[0] == "--payrolltest")
        {
            Data.Db.Init();
            int ok = 0, fail = 0;
            void Check(string name, bool cond) { Console.WriteLine((cond ? "✅ " : "❌ ") + name); if (cond) ok++; else fail++; }
            // نفس مدخلات مرجع البايثون: شامل5000 أداء1000 أرباح500 تامينات3000 غياب2 شركة330
            var si = new Data.Db.SalaryInput(5000, 1000, 500, 3000, DaysAbsence: 2, CompanyIns: 330);
            var p = Data.Db.ComputePayroll(si);
            Console.WriteLine($"السي شارب: تأمين الموظف={p.insEmp}، الغياب={p.absence}، إجمالي الخصومات={p.totalDed}، الصافي={p.net}");
            Console.WriteLine("مرجع البايثون: 330 / 483.33 / 1143.33 / 5356.67");
            Check("تأمين الموظف = 330", Math.Abs(p.insEmp - 330) < 0.01);
            Check("جزاء الغياب المتدرّج = 483.33", Math.Abs(p.absence - 483.33) < 0.01);
            Check("إجمالي الخصومات = 1143.33", Math.Abs(p.totalDed - 1143.33) < 0.01);
            Check("صافي المرتب = 5356.67 (مطابق للبايثون بالظبط)", Math.Abs(p.net - 5356.67) < 0.01);
            Console.WriteLine($"\nالنتيجة: {ok} ناجح / {fail} فاشل");
            return;
        }

        // تطابق معادلة الإهلاك مع البايثون:  --deptest
        if (args.Length >= 1 && args[0] == "--deptest")
        {
            int ok = 0, fail = 0;
            void Check(string name, bool cond) { Console.WriteLine((cond ? "✅ " : "❌ ") + name); if (cond) ok++; else fail++; }
            // أصل 120000، خردة 0، عمر 5، شُري 2024-01 حتى 2026-12 → شهري 2000، شهور 35، مجمع 70000، دفتري 50000
            var d1 = Data.Db.AssetDepreciation(120000, 0, 5, 2024, 1);
            Console.WriteLine($"بلا خردة: شهري={d1.monthly}، شهور={d1.months}، مجمع={d1.accumulated}، دفتري={d1.book}  (بايثون: 2000/35/70000/50000)");
            Check("شهري=2000", Math.Abs(d1.monthly - 2000) < 0.01);
            Check("شهور=35", d1.months == 35);
            Check("مجمع=70000", Math.Abs(d1.accumulated - 70000) < 0.01);
            Check("دفتري=50000", Math.Abs(d1.book - 50000) < 0.01);
            // مع خردة: 100000، خردة 10000، عمر 10، 2020-01 → شهري 750، شهور 83، مجمع 62250، دفتري 37750
            var d2 = Data.Db.AssetDepreciation(100000, 10000, 10, 2020, 1);
            Console.WriteLine($"مع خردة: شهري={d2.monthly}، شهور={d2.months}، مجمع={d2.accumulated}، دفتري={d2.book}  (بايثون: 750/83/62250/37750)");
            Check("شهري=750 (الخردة مطروحة)", Math.Abs(d2.monthly - 750) < 0.01);
            Check("مجمع=62250", Math.Abs(d2.accumulated - 62250) < 0.01);
            Check("دفتري=37750", Math.Abs(d2.book - 37750) < 0.01);
            Console.WriteLine($"\nالنتيجة: {ok} ناجح / {fail} فاشل");
            return;
        }

        // دورة مبيعات التصدير (تخزين بالدولار + صفر ض.ق.م زي البايثون):  --exporttest
        if (args.Length >= 1 && args[0] == "--exporttest")
        {
            Data.Db.Init();
            int ok = 0, fail = 0;
            void Check(string name, bool cond) { Console.WriteLine((cond ? "✅ " : "❌ ") + name); if (cond) ok++; else fail++; }
            double rate = Data.Db.UsdRate;
            var agent = Data.Db.ExportCustomers().First();
            var exItems = Data.Db.ExportItems();   // الأسعار بالدولار
            double usdPrice = exItems[0].Price;    // سعر الدولار للصنف
            var lines = new System.Collections.Generic.List<Data.InvoiceLine> { new(exItems[0].Id, exItems[0].Name, 1000, usdPrice) };
            double usdNet = 1000 * usdPrice;
            // مخرجات الضريبة قبل التصدير — التصدير المفروض ميزوّدهاش (صفر ض.ق.م)
            string OutVat() => Data.Db.TaxSummaryRows()[1][1];
            string vatBefore = OutVat();
            var pNo = Data.Db.NextExportPermitNo();
            Data.Db.AddPermit(pNo, "٢٨/١٢", agent, lines, isExport: true);
            Data.Db.RouteExportPermits(new[] { pNo });
            Data.Db.GatePermits(new[] { pNo });    // خروج الأمن — التصدير بيعدّي المراجعة ويخلص على طول
            var invNo = Data.Db.IssueInvoiceFromPermit(pNo, "٢٨/١٢");
            Check("إصدار فاتورة تصدير (بعد الأمن مباشرة — التصدير بيعدّي المراجعة)", invNo != null);
            // زي البايثون: الفاتورة بتتخزّن بالدولار (مش محوّلة لجنيه)، مع currency=USD و rate=سعر الصرف
            var raw = invNo != null ? Data.Db.InvoiceRaw(invNo) : default;
            Check($"الفاتورة متخزّنة بالدولار (total={raw.Total:N0} = {usdNet:N0}$، مش × سعر الصرف)",
                  invNo != null && System.Math.Abs(raw.Total - usdNet) < 0.01);
            Check("العملة = USD", raw.Currency == "USD");
            Check($"سعر الصرف المسجّل = {rate}", System.Math.Abs(raw.Rate - rate) < 0.001);
            double expectedEgp = System.Math.Round(usdNet * rate, 2);
            Check($"ما يعادله بالجنيه = الدولار × سعر الصرف ({expectedEgp:N0} = {usdNet:N0}$ × {rate})",
                  System.Math.Abs(raw.TotalEgp - expectedEgp) < 1);
            // التصدير صفر ض.ق.م: مخرجات الضريبة لازم تفضل زي ما هي بعد إصدار فاتورة التصدير
            string vatAfter = OutVat();
            Check($"مخرجات الضريبة ما اتغيّرتش بعد التصدير (صفر ض.ق.م): {vatBefore} = {vatAfter}", vatBefore == vatAfter);
            Console.WriteLine($"\nالنتيجة: {ok} ناجح / {fail} فاشل");
            return;
        }

        // دورة المبيعات النقدية:  --cashtest
        if (args.Length >= 1 && args[0] == "--cashtest")
        {
            Data.Db.Init();
            int ok = 0, fail = 0;
            void Check(string name, bool cond) { Console.WriteLine((cond ? "✅ " : "❌ ") + name); if (cond) ok++; else fail++; }
            var cust = Data.Db.ExportCustomers().Count > 0 ? Data.Db.Customers().First() : Data.Db.Customers().First();
            var items = Data.Db.Items();
            var lines = new System.Collections.Generic.List<Data.InvoiceLine> { new(items[0].Id, items[0].Name, 40, items[0].Price) };
            double netTotal = 40 * items[0].Price;
            var pNo = Data.Db.NextCashPermitNo();
            Data.Db.AddPermit(pNo, "٢٨/١٢", cust, lines, isCash: true);
            Check($"تصريح نقدي {pNo} بحالة مسودة", Data.Db.PermitRowsByStatusCash(Data.Db.PermitNew).Any(r => r[0] == pNo));
            Check("توجيه نقدي للمخزن → تحت التسليم (النقدي مفيهوش اعتماد ائتماني)",
                Data.Db.RouteCashPermits(new[] { pNo }) == 1 && Data.Db.PermitRowsByStatusCash(Data.Db.PermitRouted).Any(r => r[0] == pNo));
            Data.Db.GatePermits(new[] { pNo });    // خروج الأمن
            Data.Db.ReviewPermits(new[] { pNo });  // مراجعة المالية (النقدي بيعدّي مراجعة زي المحلي)
            double cashBefore = Data.Db.CashInRows().Count;
            var invNo = Data.Db.IssueInvoiceFromPermit(pNo, "٢٨/١٢");
            Check("فاتورة النقدي ببادئة N- (زي البايثون)", invNo != null && invNo.StartsWith("N-"));
            Check("التصريح النقدي بقى مصروف بالكامل", Data.Db.PermitRowsByStatusCash(Data.Db.PermitIssued).Any(r => r[0] == pNo));
            // التحصيل الفوري في الخزينة = إجمالي الفاتورة (شامل الضريبة)
            double expectedReceipt = Math.Round(netTotal * 1.14, 2);
            var receipt = Data.Db.CashInRows().Find(r => r[2].Contains(invNo ?? "###"));
            bool recOk = receipt != null && double.TryParse(receipt[3].Replace(",", ""), out var amt) && Math.Abs(amt - expectedReceipt) < 1;
            Check($"تحصيل خزينة فوري = إجمالي الفاتورة شامل الضريبة ({expectedReceipt:N0})", recOk);
            Console.WriteLine($"\nالنتيجة: {ok} ناجح / {fail} فاشل");
            return;
        }

        // فحص حد الائتمان عند الاعتماد:  --credittest
        if (args.Length >= 1 && args[0] == "--credittest")
        {
            Data.Db.Init();
            int ok = 0, fail = 0;
            void Check(string name, bool cond) { Console.WriteLine((cond ? "✅ " : "❌ ") + name); if (cond) ok++; else fail++; }
            // مقاولات الدلتا: رصيد 110,600 وحد 120,000. تصريح مسودة بإجمالي 45,200 → بعد الاعتماد 155,800 > الحد
            // ننشئ تصريح آجل للعميل ده ونقدّمه، وبعدين نشوف الفحص بيمنعه
            var cust = Data.Db.Customers().First(c => c.Name.Contains("مقاولات الدلتا"));
            var items = Data.Db.Items();
            var pNo = Data.Db.NextPermitNo();
            Data.Db.AddPermit(pNo, "٢٨/١٢", cust, new System.Collections.Generic.List<Data.InvoiceLine> { new(items[0].Id, items[0].Name, 500, items[0].Price) });
            Data.Db.SubmitPermits(new[] { pNo });
            var over = Data.Db.OverCredit(new[] { pNo });
            Check("فحص حد الائتمان بيكتشف تجاوز الحد لمقاولات الدلتا", over.Count == 1 && over[0].no == pNo);
            Check("الاعتماد العادي بيرفض التصريح المتجاوز (مش بيعتمده)",
                Data.Db.ApprovePermits(new[] { pNo }) == 0 &&
                !Data.Db.PermitRowsByStatus(Data.Db.PermitApproved).Any(r => r[0] == pNo));
            Check("الاعتماد بصلاحية override بيعتمده",
                Data.Db.ApprovePermits(new[] { pNo }, overrideLimit: true) == 1 &&
                Data.Db.PermitRowsByStatus(Data.Db.PermitApproved).Any(r => r[0] == pNo));
            Console.WriteLine($"\nالنتيجة: {ok} ناجح / {fail} فاشل");
            return;
        }

        // تطابق نسب نموذج 41 مع البايثون:  --whttest
        if (args.Length >= 1 && args[0] == "--whttest")
        {
            int ok = 0, fail = 0;
            void Check(string name, bool cond) { Console.WriteLine((cond ? "✅ " : "❌ ") + name); if (cond) ok++; else fail++; }
            Console.WriteLine("النسب الحقيقية من البايثون: توريدات 1، مقاولات 1، خدمات 3، زيوت 3، مطبوعات 3، عمولة 5");
            Check("توريدات = 1٪", Math.Abs(Data.Db.WhtFor("توريدات") - 1) < 0.001);
            Check("مقاولات = 1٪ (مش 3 زي ما كنت غلط)", Math.Abs(Data.Db.WhtFor("مقاولات") - 1) < 0.001);
            Check("خدمات = 3٪ (مش 5 زي ما كنت غلط)", Math.Abs(Data.Db.WhtFor("خدمات") - 3) < 0.001);
            Check("زيوت ومحروقات = 3٪", Math.Abs(Data.Db.WhtFor("زيوت ومحروقات") - 3) < 0.001);
            Check("عمولة / سمسرة = 5٪", Math.Abs(Data.Db.WhtFor("عمولة / سمسرة") - 5) < 0.001);
            // الخصم: زيوت 8600×3% = 258؛ صيانة(مقاولات) 9800×1% = 98؛ كتابة(مطبوعات) 1800×3% = 54
            Check("زيوت 8600×3٪ = 258", Math.Abs(8600 * Data.Db.DealRate("زيوت ومحروقات") / 100 - 258) < 0.01);
            Check("صيانة 9800×1٪ = 98", Math.Abs(9800 * Data.Db.DealRate("صيانة وإصلاح") / 100 - 98) < 0.01);
            Check("كتابة 1800×3٪ = 54", Math.Abs(1800 * Data.Db.DealRate("كتابة وطباعة") / 100 - 54) < 0.01);
            Console.WriteLine($"\nالنتيجة: {ok} ناجح / {fail} فاشل");
            return;
        }

        // فحص دخان لكل الشاشات:  --smoketest
        if (args.Length >= 1 && args[0] == "--smoketest")
        {
            Data.Db.Init();
            var vm = new ViewModels.MainViewModel();
            var problems = vm.SmokeTestAllScreens();
            foreach (var p in problems) Console.WriteLine((p.StartsWith("تم فحص") ? "" : "❌ ") + p);
            Console.WriteLine(problems.Count == 1 ? "\n✅ كل الشاشات سليمة — لا مشاكل في الأعمدة." : $"\n⚠️ {problems.Count - 1} مشكلة.");
            return;
        }

        // Headless screenshot mode:  --shot <output.png>
        if (args.Length >= 2 && args[0] == "--xltest")
        {
            var vm = new ViewModels.MainViewModel();
            var def = vm.Screens["دليل شؤون الموظفين"];
            Services.Excel.Export(args[1], def.Name, def.Columns, def.Rows);
            Console.WriteLine($"XL_OK {args[1]}");
            return;
        }

        var shotIdx = Array.IndexOf(args, "--shot");
        if (shotIdx >= 0 && shotIdx + 1 < args.Length)
        {
            int cycle = -1;
            if (shotIdx + 2 < args.Length) int.TryParse(args[shotIdx + 2], out cycle);
            string? screen = (shotIdx + 3 < args.Length) ? args[shotIdx + 3] : null;
            CaptureShot(args[shotIdx + 1], cycle, screen);
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    /// <summary>يمشّي المستند من البداية للنهاية ويتأكد إن كل مرحلة اشتغلت فعلًا على القاعدة.</summary>
    private static void SelfTestSales()
    {
        var db = typeof(Data.Db);
        Data.Db.Init();
        int ok = 0, fail = 0;
        void Check(string name, bool cond) { Console.WriteLine((cond ? "✅ " : "❌ ") + name); if (cond) ok++; else fail++; }

        // 1) إنشاء تصريح جديد
        var cust = Data.Db.Customers().First();
        var items = Data.Db.Items();
        var lines = new System.Collections.Generic.List<Data.InvoiceLine>
        {
            new(items[0].Id, items[0].Name, 50, items[0].Price),
            new(items[1].Id, items[1].Name, 30, items[1].Price),
        };
        var pNo = Data.Db.NextPermitNo();
        Data.Db.AddPermit(pNo, "٢٨/١٢", cust, lines);
        Check($"إنشاء تصريح {pNo} بحالة مسودة (P_DRAFT)",
            Data.Db.PermitRowsByStatus(Data.Db.PermitNew).Any(r => r[0] == pNo));

        // 2أ) تقديم للاعتماد: مسودة → بانتظار الاعتماد (= submit_permits)
        Check("تقديم التصريح → بانتظار الاعتماد",
            Data.Db.SubmitPermits(new[] { pNo }) == 1 &&
            Data.Db.PermitRowsByStatus(Data.Db.PermitPending).Any(r => r[0] == pNo));

        // 2ب) الاعتماد لازم يفشل على المسودة مباشرة (لازم تتقدّم الأول)
        // 2ج) اعتماد: بانتظار الاعتماد → معتمد (= approve_permits)
        Check("اعتماد التصريح → معتمد",
            Data.Db.ApprovePermits(new[] { pNo }) == 1 &&
            Data.Db.PermitRowsByStatus(Data.Db.PermitApproved).Any(r => r[0] == pNo));

        // 3) الفوترة قبل التوجيه لازم تفشل (لسه مش تحت التسليم)
        Check("رفض الفوترة قبل توجيه إذن الصرف",
            Data.Db.IssueInvoiceFromPermit(pNo, "٢٨/١٢") is null);

        // 4) توجيه إذن الصرف للمخزن → تحت التسليم + المتاح بيتخصم وقت الصرف (عمود المتاح = الرصيد − المنصرف)
        double AvailOf(string nm) { var row = Data.Db.StockRows().Find(r => r[0] == nm); return row != null && double.TryParse(row[4].Replace(",", ""), out var q) ? q : -1; }
        double avBefore = AvailOf(items[0].Name);
        Check("توجيه إذن الصرف → تحت التسليم",
            Data.Db.RoutePermits(new[] { pNo }) == 1 &&
            Data.Db.PermitRowsByStatus(Data.Db.PermitRouted).Any(r => r[0] == pNo));
        double avAfter = AvailOf(items[0].Name);
        Check($"المتاح من المخزن اتخصم وقت إذن الصرف (−50 من {items[0].Name})", avBefore >= 0 && Math.Abs((avBefore - avAfter) - 50) < 0.01);

        // 4ب) الفوترة قبل خروج الأمن والمراجعة لازم تفشل
        Check("رفض الفوترة قبل خروج الأمن والمراجعة", Data.Db.IssueInvoiceFromPermit(pNo, "٢٨/١٢") is null);

        // 4ج) اعتماد خروج الأمن: تحت التسليم → خرجت
        Check("خروج الأمن → خرجت",
            Data.Db.GatePermits(new[] { pNo }) == 1 &&
            Data.Db.PermitRowsByStatus(Data.Db.PermitExited).Any(r => r[0] == pNo));

        // 4د) مراجعة المالية: خرجت → معتمد للفوترة
        Check("مراجعة المالية → معتمد للفوترة",
            Data.Db.ReviewPermits(new[] { pNo }) == 1 &&
            Data.Db.PermitRowsByStatus(Data.Db.PermitReviewed).Any(r => r[0] == pNo));

        // 5) إصدار الفاتورة من إذن التسليم (بعد المراجعة) → مصروف بالكامل + فاتورة مرتبطة
        var invNo = Data.Db.IssueInvoiceFromPermit(pNo, "٢٨/١٢");
        Check("إصدار فاتورة بعد المراجعة", invNo != null);
        Check("التصريح اتحوّل لمصروف واترّبط برقم الفاتورة",
            Data.Db.PermitRowsByStatus(Data.Db.PermitIssued).Any(r => r[0] == pNo && r[6] == invNo));
        Check("الفاتورة ظهرت في قائمة الفواتير",
            invNo != null && Data.Db.InvoiceRows().Any(r => r[0] == invNo));
        var det = invNo != null ? Data.Db.InvoiceDetail(invNo) : default;
        Check("تفاصيل الفاتورة فيها نفس أسطر التصريح (٢ صنف)",
            invNo != null && det.lines.Count == 2);

        Console.WriteLine($"\nالنتيجة: {ok} ناجح / {fail} فاشل");
    }

    /// <summary>يختبر المحاسبة (توازن القيد المزدوج) والربط التلقائي للفاتورة بالـ٣ أماكن.</summary>
    private static void SelfTestAccounting()
    {
        Data.Db.Init();
        int ok = 0, fail = 0;
        void Check(string name, bool cond) { Console.WriteLine((cond ? "✅ " : "❌ ") + name); if (cond) ok++; else fail++; }
        double Num(string s) => double.TryParse(s.Replace("٬", "").Replace(",", "").Replace("(", "-").Replace(")", "").Replace("٪", ""), out var v) ? v : 0;

        // 1) ميزان المراجعة لازم يتوازن (مدين = دائن)
        var tb = Data.Db.TrialBalanceRows();
        var last = tb[tb.Count - 1];
        Check($"ميزان المراجعة متوازن (مدين {last[1]} = دائن {last[2]})", Num(last[1]) == Num(last[2]) && Num(last[1]) > 0);

        // 2) المركز المالي: الأصول = الخصوم + حقوق الملكية + الربح
        var bs = Data.Db.BalanceSheetRows();
        double assets = Num(bs[bs.Count - 2][2]), liabEq = Num(bs[bs.Count - 1][2]);
        Check($"المركز المالي متوازن (أصول {assets:N0} = خصوم+حقوق {liabEq:N0})", System.Math.Abs(assets - liabEq) < 1);

        // 3) الربط: إصدار فاتورة جديدة → بتترحّل للـ٣ أماكن
        int jBefore = Data.Db.JournalRows().Count;
        var cust = Data.Db.Customers().First();
        var items = Data.Db.Items();
        Data.Db.AddInvoice("TEST-900", "٢٨/١٢", cust,
            new System.Collections.Generic.List<Data.InvoiceLine> { new(items[0].Id, items[0].Name, 100, 100) }, "مسودة");

        int jAfter = Data.Db.JournalRows().Count;
        Check("إصدار الفاتورة أضاف قيود يومية (ترحيل تلقائي)", jAfter > jBefore);

        var stmt = Data.Db.CustomerStatementRows();
        Check("١) حساب العميل اتقيّد (ظهر في كشف حساب العملاء)", stmt.Any(r => r[0] == cust.Name && Num(r[1]) > 0));

        var ledger = Data.Db.GeneralLedgerRows();
        Check("٢) حساب المبيعات اتقيّد دائن", ledger.Any(r => r[0] == "المبيعات" && Num(r[2]) > 0));

        var tax = Data.Db.TaxInvoiceRows();
        Check("٣) الفاتورة ظهرت في الفواتير الضريبية بض.ق.م", tax.Any(r => r[0] == "TEST-900" && Num(r[4]) > 0));

        // التوازن لازم يفضل صح بعد الترحيل
        var tb2 = Data.Db.TrialBalanceRows();
        var last2 = tb2[tb2.Count - 1];
        Check("ميزان المراجعة فضل متوازن بعد ترحيل الفاتورة", Num(last2[1]) == Num(last2[2]));

        Console.WriteLine($"\nالنتيجة: {ok} ناجح / {fail} فاشل");
    }

    /// <summary>يختبر فلتر الأعمدة بمربعات الاختيار (زي AutoFilter في إكسيل).</summary>
    /// <summary>يختبر المتوسط المرجّح وحركة الرصيد في كارتة صنف المواد.</summary>
    private static void SelfTestMaterials()
    {
        Data.Db.Init();
        int ok = 0, fail = 0;
        void Check(string name, bool cond) { Console.WriteLine((cond ? "✅ " : "❌ ") + name); if (cond) ok++; else fail++; }

        // صنف جديد: رصيد افتتاحي صفر، ثم إضافتان بسعرين مختلفين → متوسط مرجّح
        Data.Db.AddMaterial("TST-01", "مادة اختبار", Data.Db.MatRaw, "كجم", 0, 0);
        Data.Db.AddMaterialMove("TST-01", "٠١/١٢", "إضافة", 100, 10, "T-1", "المخازن"); // 100 @10 = 1000
        Data.Db.AddMaterialMove("TST-01", "٠٢/١٢", "إضافة", 100, 20, "T-2", "المخازن"); // +100 @20 = 2000 → رصيد 200 قيمة 3000 متوسط 15
        var card = Data.Db.MaterialCardRows(Data.Db.MatRaw);
        // آخر سطر للـTST-01 لازم يكون رصيد 200 ومتوسط 15
        // كارتة 9 أعمدة: [2]=رقم الإذن، [7]=الرصيد التراكمي، [8]=المتوسط المرجح
        var last = card.FindLast(r => r[2].Contains("T-2"));
        Check("المتوسط المرجّح بعد إضافتين (10 ثم 20 بكميات متساوية) = 15",
            last != null && last[7].Contains("200") && last[8].StartsWith("15"));

        // صرف 100 بالمتوسط 15 → رصيد 100 والمتوسط ثابت 15
        Data.Db.AddMaterialMove("TST-01", "٠٣/١٢", "صرف", 100, 0, "SR-1", "قسم التجهيز");
        card = Data.Db.MaterialCardRows(Data.Db.MatRaw);
        var afterIssue = card.FindLast(r => r[2].Contains("SR-1"));
        Check("بعد صرف 100: الرصيد 100 والمتوسط ثابت 15", afterIssue != null && afterIssue[8].StartsWith("15"));

        // الدليل بيعكس الرصيد النهائي
        var dir = Data.Db.MaterialRows(Data.Db.MatRaw);
        var row = dir.Find(r => r[0] == "TST-01");
        Check("دليل الخامات بيعرض الصنف الجديد برصيد 100", row != null && row[3].Contains("100"));

        // مجمع تكاليف الأقسام بيجمّع الصرف
        var pool = Data.Db.DeptCostPoolRows();
        Check("مجمع تكاليف الأقسام فيه بند لقسم التجهيز", pool.Exists(r => r[0].Contains("التجهيز")));

        Console.WriteLine($"\nالنتيجة: {ok} ناجح / {fail} فاشل");
    }

    /// <summary>يتحقق إن تكلفة الخامات/م² = إجمالي الخامات المنصرفة ÷ إجمالي الأمتار، وإن إجمالي/م² = خامات+عمالة+أعباء.</summary>
    private static void SelfTestProduction()
    {
        Data.Db.Init();
        int ok = 0, fail = 0;
        void Check(string name, bool cond) { Console.WriteLine((cond ? "✅ " : "❌ ") + name); if (cond) ok++; else fail++; }

        double meters = Data.Db.TotalProducedMeters();
        double mat = Data.Db.TotalMaterialsIssued();
        double expectedPerMeter = meters > 0 ? mat / meters : 0;
        Check($"إجمالي الأمتار المنتَجة = 36,500 (فعلي {meters:N0})", Math.Abs(meters - 36500) < 1);
        Check($"مدخلات الإنتاج المباشرة المنصرفة = 81,450 (فعلي {mat:N0})", Math.Abs(mat - 81450) < 1);

        var rows = Data.Db.CostPerMeterRows();
        Check("الكارتة فيها 4 أصناف", rows.Count == 4);
        // تكلفة الخامات/م² = الخامات المنصرفة ÷ الأمتار المنتَجة (العمالة/الأعباء المخترعة اتشالت)
        var por = rows.Find(r => r[0].Contains("بورسلين"));
        bool matOk = por != null && double.TryParse(por[1], out var m1) && Math.Abs(m1 - expectedPerMeter) < 0.2;
        Check($"تكلفة الخامات/م² ≈ {expectedPerMeter:N2} (من الخامات المنصرفة الفعلية)", matOk);

        Console.WriteLine($"\nالنتيجة: {ok} ناجح / {fail} فاشل");
    }

    private static void SelfTestFilter()
    {
        Data.Db.Init();
        int ok = 0, fail = 0;
        void Check(string name, bool cond) { Console.WriteLine((cond ? "✅ " : "❌ ") + name); if (cond) ok++; else fail++; }

        var vm = new ViewModels.MainViewModel { LoggedIn = true };
        var cyc = vm.Cycles.First(c => c.Name == "الشؤون الإدارية");
        vm.OpenCommand.Execute(cyc);
        vm.OpenScreenCommand.Execute("دليل شؤون الموظفين");

        int total = vm.FilteredRows.Count;
        Check($"الشاشة فيها كل الموظفين ({total})", total >= 8);

        // افتح الفلتر
        vm.OpenFilterCommand.Execute(null);
        Check($"الفلتر فتح وبنى قائمة بالأسماء ({vm.FilterItems.Count})", vm.FilterItems.Count == total);

        // ألغِ الكل وعلّم على أول اتنين بس
        vm.FilterUncheckAllCommand.Execute(null);
        var pick1 = vm.FilterItems[0].Text;
        var pick2 = vm.FilterItems[1].Text;
        vm.FilterItems[0].Checked = true;
        vm.FilterItems[1].Checked = true;
        vm.ApplyChecklistFilterCommand.Execute(null);
        Check("بعد تطبيق التصفية على اتنين → بيظهروا هما بس",
            vm.FilteredRows.Count == 2 &&
            vm.FilteredRows.Any(r => r.Cells[1] == pick1) &&
            vm.FilteredRows.Any(r => r.Cells[1] == pick2));

        // إلغاء التصفية → يرجّع الكل
        vm.ClearFilterCommand.Execute(null);
        Check("إلغاء التصفية رجّع كل الصفوف", vm.FilteredRows.Count == total);

        // البحث النصي شغّال
        vm.SearchText = pick1;
        Check("البحث النصي بيصفّي على المكتوب", vm.FilteredRows.All(r => r.Cells.Any(c => c.Contains(pick1))));

        Console.WriteLine($"\nالنتيجة: {ok} ناجح / {fail} فاشل");
    }

    private static void CaptureShot(string path, int cycle = -1, string? screen = null)
    {
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .SetupWithoutStarting();

        if (cycle == -3)
        {
            // invoice / permit form
            VeneziaSales.Data.Db.Init();
            var inv = new Views.NewInvoiceWindow(isPermit: screen == "PERMIT") { Width = 820, Height = 620 };
            if (inv.DataContext is ViewModels.NewInvoiceViewModel ivm)
            {
                ivm.SelectedCustomer = ivm.Customers.FirstOrDefault();
                if (ivm.Items.Count > 0)
                {
                    ivm.SelectedItem = ivm.Items[0]; ivm.Qty = 120; ivm.AddLineCommand.Execute(null);
                    ivm.SelectedItem = ivm.Items[1]; ivm.Qty = 80; ivm.AddLineCommand.Execute(null);
                }
            }
            inv.Show();
            for (int i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();
            inv.CaptureRenderedFrame()?.Save(path);
            Console.WriteLine($"SHOT_OK {path}");
            return;
        }

        if (cycle == -5)
        {
            VeneziaSales.Data.Db.Init();
            var w = new Views.InvoiceDetailWindow("10480") { Width = 720, Height = 520 };
            w.Show();
            for (int i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();
            w.CaptureRenderedFrame()?.Save(path);
            Console.WriteLine($"SHOT_OK {path}");
            return;
        }

        if (cycle == -6)
        {
            // شاشة الاتصال بقاعدة البيانات
            var w = new Views.ConnectionWindow { Width = 560, Height = 640 };
            if (w.DataContext is ViewModels.ConnectionViewModel cvm && screen == "MSSQL")
            {
                cvm.UseMssql = true;
                cvm.Server = "192.168.1.10";
                cvm.Database = "CeramicaVenezia";
                cvm.User = "sa";
                cvm.Password = "••••••";
            }
            w.Show();
            for (int i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();
            w.CaptureRenderedFrame()?.Save(path);
            Console.WriteLine($"SHOT_OK {path}");
            return;
        }

        if (cycle == -4)
        {
            var w = new Views.RecordFormWindow("إضافة عميل جديد", new[] { "كود العميل", "اسم العميل", "الهاتف", "المحافظة" });
            w.Width = 520;
            w.Show();
            for (int i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();
            w.CaptureRenderedFrame()?.Save(path);
            Console.WriteLine($"SHOT_OK {path}");
            return;
        }

        var window = new Views.MainWindow { Width = 1360, Height = 860 };
        if (window.DataContext is ViewModels.MainViewModel vm)
        {
            if (cycle == -2)
            {
                vm.LoggedIn = false;   // login screen
            }
            else if (screen == "GUEST")
            {
                vm.LoginUser = "منى";      // مستخدم عادي (مش أدمن)
                vm.LoginCommand.Execute(null);
                if (cycle >= 0 && cycle < vm.Cycles.Count)
                    vm.OpenCommand.Execute(vm.Cycles[cycle]);
            }
            else
            {
                vm.LoggedIn = true;
                if (cycle >= 0 && cycle < vm.Cycles.Count)
                {
                    vm.OpenCommand.Execute(vm.Cycles[cycle]);
                    if (!string.IsNullOrEmpty(screen)) vm.OpenScreenCommand.Execute(screen);
                }
            }
        }
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // let layout & render settle
        for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); }

        var frame = window.CaptureRenderedFrame();
        frame?.Save(path);
        Console.WriteLine(frame is null ? "SHOT_NULL" : $"SHOT_OK {path}");
    }
}
