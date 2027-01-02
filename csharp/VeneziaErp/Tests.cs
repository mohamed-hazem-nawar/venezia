using VeneziaErp.Data;
using VeneziaErp.Logic;

namespace VeneziaErp;

/// <summary>اختبارات تثبت إن أرقام السي شارب = أرقام البايثون بالظبط.</summary>
static class Tests
{
    static int _ok, _fail;
    static void C(string name, bool cond) { Console.WriteLine((cond ? "✅ " : "❌ ") + name); if (cond) _ok++; else _fail++; }
    static void Reset() { _ok = 0; _fail = 0; }
    static void Done() => Console.WriteLine($"\nالنتيجة: {_ok} ناجح / {_fail} فاشل");
    static bool Eq(double a, double b) => Math.Abs(a - b) < 0.005;

    public static void Schema()
    {
        Reset();
        var tmp = Path.Combine(Path.GetTempPath(), "venezia_schema_test.db");
        if (File.Exists(tmp)) File.Delete(tmp);
        Db.SetDbPath(tmp); Db.Init();
        C($"عدد الجداول = 82 (اللي اتعمل: {Db.TableCount()})", Db.TableCount() == 82);
        using var c = Db.Open();
        bool Has(string t)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@t";
            var p = cmd.CreateParameter(); p.ParameterName = "@t"; p.Value = t; cmd.Parameters.Add(p);
            return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
        }
        foreach (var t in new[] { "customers","items","invoices","invoice_lines","permits","permit_lines","deliveries",
                                  "stock_moves","suppliers","purchases","journal_entries","journal_lines","fixed_assets",
                                  "cost_items","cost_moves","cost_bom","design_cards","employees","employee_effects",
                                  "employee_balances","employee_salaries","warnings","certificates","clinic_visits",
                                  "it_custody","postal_letters","employee_exits","payroll_entries","withhold_lines" })
            C($"جدول {t} موجود", Has(t));
        Done();
    }

    /// <summary>اختبار نقل/دمج قاعدة محلية (SQLite→SQLite): المرجعيات تتعاد بالمفتاح الطبيعي، الحركات تتضاف، والمفاتيح الأجنبية (والذاتية) تتربط بالأرقام الجديدة.</summary>
    public static void MigT()
    {
        Reset();
        var src = Path.Combine(Path.GetTempPath(), "venezia_mig_src.db");
        var tgt = Path.Combine(Path.GetTempPath(), "venezia_mig_tgt.db");
        foreach (var f in new[] { src, tgt }) if (File.Exists(f)) File.Delete(f);
        long Cnt(string sql) { using var s = new Fin.Sess(); return Convert.ToInt64(s.One(sql) ?? 0L); }

        Db.SetDbPath(src); Db.Init(); Db.SeedDemo();                 // المصدر: ديمو كامل (مرجعيات + حركات)
        long sItems = Cnt("SELECT COUNT(*) FROM items"), sCust = Cnt("SELECT COUNT(*) FROM customers");
        long sWh = Cnt("SELECT COUNT(*) FROM warehouses"), sPerm = Cnt("SELECT COUNT(*) FROM permits"), sDel = Cnt("SELECT COUNT(*) FROM deliveries");

        Db.SetDbPath(tgt); Db.Init(); Db.SeedCatalog();              // الوجهة: الكتالوج بس (نفس الأصناف/العملاء) بدون حركات — السيرفر الجديد
        long tItems0 = Cnt("SELECT COUNT(*) FROM items"), tCust0 = Cnt("SELECT COUNT(*) FROM customers");
        C($"الكتالوج متطابق في الاتنين (أصناف {sItems}={tItems0})", sItems == tItems0 && sCust == tCust0);

        var st = Mig.Merge(src);                                     // الدمج (الوجهة = tgt)

        // 1) المرجعيات (نفس الكتالوج): اتعادت بالكامل، مفيش تكرار
        C($"الأصناف: اتعادت كلها مفيش إضافة (اتعاد {st["items"].Reused}/اتضاف {st["items"].Inserted})", st["items"].Inserted == 0 && st["items"].Reused == sItems);
        C($"العملاء: اتعادوا كلهم مفيش إضافة (اتعاد {st["customers"].Reused}/اتضاف {st["customers"].Inserted})", st["customers"].Inserted == 0 && st["customers"].Reused == sCust);
        C($"عدد الأصناف في الوجهة ثابت ({Cnt("SELECT COUNT(*) FROM items")}={tItems0})", Cnt("SELECT COUNT(*) FROM items") == tItems0);
        C($"عدد العملاء في الوجهة ثابت", Cnt("SELECT COUNT(*) FROM customers") == tCust0);

        // 2) المخزن (مرجعي بس مش موجود في الوجهة): اتضاف
        C($"المخزن اتضاف (الوجهة مكانش فيها مخازن) (اتضاف {st["warehouses"].Inserted})", st["warehouses"].Inserted == sWh && st["warehouses"].Reused == 0);

        // 3) الحركات: اتضافت كلها (مفيش دمج للحركات)
        C($"التصاريح اتضافت كلها ({st["permits"].Inserted}={sPerm})", st["permits"].Inserted == sPerm && st["permits"].Reused == 0);
        C($"إذون التسليم اتضافت كلها ({st["deliveries"].Inserted}={sDel})", st["deliveries"].Inserted == sDel);
        C($"عدد التصاريح في الوجهة = المصدر ({Cnt("SELECT COUNT(*) FROM permits")}={sPerm})", Cnt("SELECT COUNT(*) FROM permits") == sPerm);

        // 4) سلامة المفاتيح الأجنبية بعد الدمج — مفيش أي سطر يتيم (إثبات إعادة الربط)
        C("مفيش تصاريح بعميل غير موجود", Cnt("SELECT COUNT(*) FROM permits p LEFT JOIN customers c ON c.id=p.customer_id WHERE c.id IS NULL") == 0);
        C("مفيش إذون تسليم بتصريح غير موجود", Cnt("SELECT COUNT(*) FROM deliveries d LEFT JOIN permits p ON p.id=d.permit_id WHERE p.id IS NULL") == 0);
        C("مفيش سطور تسليم بإذن غير موجود", Cnt("SELECT COUNT(*) FROM delivery_lines l LEFT JOIN deliveries d ON d.id=l.delivery_id WHERE d.id IS NULL") == 0);
        C("مفيش حركات مخزون بصنف غير موجود", Cnt("SELECT COUNT(*) FROM stock_moves m LEFT JOIN items i ON i.id=m.item_id WHERE i.id IS NULL") == 0);
        C("مفيش حركات مخزون بمخزن غير موجود", Cnt("SELECT COUNT(*) FROM stock_moves m LEFT JOIN warehouses w ON w.id=m.warehouse_id WHERE w.id IS NULL") == 0);
        C("المرجع الذاتي للفواتير (مرتجع) مربوط صح", Cnt("SELECT COUNT(*) FROM invoices v LEFT JOIN invoices o ON o.id=v.ref_invoice_id WHERE v.ref_invoice_id IS NOT NULL AND o.id IS NULL") == 0);

        Done();
    }

    /// <summary>اختبار إدارة المخازن: إضافة مخزن مخصّص، منع التكرار، تغيير الاسم، التحويل له، وتعطيله.</summary>
    public static void WhT()
    {
        Reset();
        var tmp = Path.Combine(Path.GetTempPath(), "venezia_wh_test.db");
        if (File.Exists(tmp)) File.Delete(tmp);
        Db.SetDbPath(tmp); Db.Init(); Db.SeedCatalog();                 // أصناف بدون مخازن — EnsureWarehouses هيزرع الـ6 أول استدعاء
        var all0 = Fin.Wh.All();
        C($"الـ6 مخازن الأساسية اتزرعت ({all0.Count} ≥ 6)", all0.Count >= 6);
        long fin = Fin.Wh.Id("finished"); long iid;
        using (var s = new Fin.Sess(true)) { iid = Convert.ToInt64(s.One("SELECT MIN(id) FROM items")); s.Insert("stock_moves", ("date", Fin.Today), ("item_id", iid), ("warehouse_id", fin), ("qty", 0.0), ("boxes", 100.0), ("kind", "رصيد افتتاحي"), ("invoice_id", null), ("notes", ""), ("created_by", "t"), ("created_at", DateTime.Now), ("supplier", ""), ("ref_no", ""), ("unit_cost", 0.0)); s.Commit(); }
        long nid = Fin.Wh.Add("مخزن تجريبي");
        C("اتضاف مخزن مخصّص", Fin.Wh.All().Any(w => w.S("name") == "مخزن تجريبي"));
        bool dup = false; try { Fin.Wh.Add("مخزن تجريبي"); } catch { dup = true; }
        C("بيرفض اسم مكرر", dup);
        Fin.Wh.Rename(nid, "مخزن مخصّص 1");
        C("اتغيّر الاسم", Fin.Wh.All().Any(w => w.L("id") == nid && w.S("name") == "مخزن مخصّص 1"));
        Fin.Wh.Transfer(iid, fin, nid, 0, 10, "tester", Fin.Today, "تجربة");
        C($"رصيد المخزن المخصّص بعد التحويل = 10 ({Fin.Wh.Balance(nid)})", Eq(Fin.Wh.Balance(nid), 10));
        bool stop = false; try { Fin.Wh.SetActive(nid, false); } catch (FinError) { stop = true; } C("مخزن فيه رصيد مايتعطلش", stop); Fin.Wh.Stocktake(iid, nid, 0, true, "tester");
        Fin.Wh.SetActive(nid, false);
        C("اتعطّل المخزن (مش ظاهر في النشطة)", Fin.Wh.All(true).All(w => w.L("id") != nid));
        Done();
    }

    public static void Cost()
    {
        Reset();
        var b6060 = Costing.MeterCostFromBom(50, 1.44, 40, 80, 2);
        C($"BOM ٦٠×٦٠: كرتون/م=35.4167 (C#={b6060.CartonPerM})", Eq(b6060.CartonPerM, 35.4167));
        C($"BOM ٦٠×٦٠: بالتة/م=1.3889 (C#={b6060.PalletPerM})", Eq(b6060.PalletPerM, 1.3889));
        C($"BOM ٦٠×٦٠: إجمالي التعبئة/م=36.8056 (C#={b6060.TotalPerM})", Eq(b6060.TotalPerM, 36.8056));
        var b4040 = Costing.MeterCostFromBom(32, 1.6, 48, 70, 2);
        C($"BOM ٤٠×٤٠: إجمالي التعبئة/م=21.3115 (C#={b4040.TotalPerM})", Eq(b4040.TotalPerM, 21.3115));
        var (headA, rowsA) = Costing.ItemCard(new[] { new Costing.Move(40, 850), new Costing.Move(-30, 0), new Costing.Move(50, 0) });
        C($"كارتة A: الرصيد النهائي=60 (C#={headA.Balance})", Eq(headA.Balance, 60));
        C($"كارتة A: المتوسط النهائي=850 (C#={headA.Avg})", Eq(headA.Avg, 850));
        C($"كارتة A: الإذن غير المسعّر دخل بالمتوسط الحالي (قيمة=42500) (C#={rowsA[^1].Value})", Eq(rowsA[^1].Value, 42500));
        C($"كارتة A: قيمة الرصيد=51000 (C#={headA.Value})", Eq(headA.Value, 51000));
        var (headB, _) = Costing.ItemCard(new[] { new Costing.Move(10, 100), new Costing.Move(10, 200) });
        C($"كارتة B: المتوسط المرجّح=150 (C#={headB.Avg})", Eq(headB.Avg, 150));
        C($"كارتة B: الرصيد=20، القيمة=3000 (C#={headB.Value})", Eq(headB.Balance, 20) && Eq(headB.Value, 3000));
        var pm = Costing.ProductMeterCost(7.5, 36.8056);
        C($"تكلفة المتر للمنتج التام=أحبار(7.5)+تعبئة(36.8056)=44.3056 (C#={pm.Total})", Eq(pm.Total, 44.3056));
        Done();
    }

    public static void Sales()
    {
        Reset();
        var l1 = Services.CalcLine(100, 120, 5, 14);
        C($"سطر: إجمالي=12000 (C#={l1.Gross})", Eq(l1.Gross, 12000));
        C($"سطر: صافي=11400 (C#={l1.Net})", Eq(l1.Net, 11400));
        C($"سطر: ضريبة=1596 (C#={l1.Vat})", Eq(l1.Vat, 1596));
        C($"سطر: مستحق=12996 (C#={l1.Total})", Eq(l1.Total, 12996));
        var l2 = Services.CalcLine(50, 80, 0, 14);
        C($"سطر2: مستحق=4560 (C#={l2.Total})", Eq(l2.Total, 4560));
        var t = Services.CalcTotals(new[] { l1, l2 });
        C($"إجمالي قبل الخصم=16000 (C#={t.Subtotal})", Eq(t.Subtotal, 16000));
        C($"الخصم=600 (C#={t.Discount})", Eq(t.Discount, 600));
        C($"الصافي=15400 (C#={t.Net})", Eq(t.Net, 15400));
        C($"الضريبة=2156 (C#={t.Vat})", Eq(t.Vat, 2156));
        C($"المستحق=17556 (C#={t.Total})", Eq(t.Total, 17556));

        // تقريب ROUND_HALF_UP زي services.r2 (مش banker's) — حالات الـ midpoint
        C($"r2(2.675)=2.68 (C#={Services.R2(2.675)})", Eq(Services.R2(2.675), 2.68));
        C($"r2(0.125)=0.13 (C#={Services.R2(0.125)})", Eq(Services.R2(0.125), 0.13));
        C($"r2(2.5)=2.5 (C#={Services.R2(2.5)})", Eq(Services.R2(2.5), 2.5));
        var lm = Services.CalcLine(1, 2.675, 0, 14);
        C($"سطر midpoint: صافي=2.68 (C#={lm.Net})", Eq(lm.Net, 2.68));
        C($"سطر midpoint: ضريبة=0.38 (C#={lm.Vat})", Eq(lm.Vat, 0.38));
        C($"سطر midpoint: مستحق=3.06 (C#={lm.Total})", Eq(lm.Total, 3.06));

        // بناء التصريح (save_permit): سطرين، أرقام أرضية من البايثون
        var pb = Cycle.BuildPermit(new[]
        {
            new Cycle.PermitLineInput { Code="A", MPerBox=1.44, Boxes=100, ItemPrice=50 },
            new Cycle.PermitLineInput { Code="B", MPerBox=1.08, Boxes=50, ItemPrice=80, DiscountPct=10 },
        }, "local");
        C($"تصريح: متر سطر1=144 (C#={pb.Lines[0].Qty})", Eq(pb.Lines[0].Qty, 144));
        C($"تصريح: متر سطر2=54 (C#={pb.Lines[1].Qty})", Eq(pb.Lines[1].Qty, 54));
        C($"تصريح: مستحق سطر2=4432.32 (C#={pb.Lines[1].Total})", Eq(pb.Lines[1].Total, 4432.32));
        C($"تصريح: إجمالي قبل الخصم=11520 (C#={pb.Subtotal})", Eq(pb.Subtotal, 11520));
        C($"تصريح: الخصم=432 (C#={pb.Discount})", Eq(pb.Discount, 432));
        C($"تصريح: الضريبة=1552.32 (C#={pb.Vat})", Eq(pb.Vat, 1552.32));
        C($"تصريح: المستحق=12640.32 (C#={pb.Total})", Eq(pb.Total, 12640.32));
        C($"تصريح: كراتين=150 (C#={pb.Boxes})", Eq(pb.Boxes, 150));
        C($"تصريح: أمتار=198 (C#={pb.Meters})", Eq(pb.Meters, 198));

        // تحقق فرز التصدير (أول/ثاني بس)
        bool exportBlocked = false;
        try { Cycle.BuildPermit(new[] { new Cycle.PermitLineInput { Code="X", MPerBox=1, Boxes=1, ItemPrice=10, ItemSorting="تجاري" } }, "export"); }
        catch (Cycle.CycleError) { exportBlocked = true; }
        C("التصدير بيرفض فرز تجاري", exportBlocked);

        // ---------------- إذن التسليم (create_delivery): تسليم جزئي ثم الباقي بالظبط
        // تصريح سطر واحد: كراتين 100، أمتار 144 (متر/كرتونة 1.44)، سعر 85
        // تسليم 1: صرف 60 (جزئي)
        var d1 = Cycle.BuildDelivery(new[]
        {
            new Cycle.DeliveryLineInput { LineId=1, Code="P-6060", Boxes=100, DeliveredBoxes=0, Qty=144,
                DeliveredQty=0, MPerBox=1.44, UnitPrice=85, DispenseBoxes=60 }
        });
        C($"تسليم1: متر=86.4 (C#={d1.Lines[0].Qty})", Eq(d1.Lines[0].Qty, 86.4));
        C($"تسليم1: مستحق=8372.16 (C#={d1.Lines[0].Total})", Eq(d1.Lines[0].Total, 8372.16));
        C($"تسليم1: ضريبة=1028.16 (C#={d1.Lines[0].Vat})", Eq(d1.Lines[0].Vat, 1028.16));
        C($"تسليم1: خصم مخزون متر=-86.4 (C#={d1.Lines[0].StockQty})", Eq(d1.Lines[0].StockQty, -86.4));
        C($"تسليم1: خصم مخزون كراتين=-60 (C#={d1.Lines[0].StockBoxes})", Eq(d1.Lines[0].StockBoxes, -60));
        C($"تسليم1: مصروف جديد=60 (C#={d1.Lines[0].NewDeliveredBoxes})", Eq(d1.Lines[0].NewDeliveredBoxes, 60));
        C($"تسليم1: الحالة=مصروف جزئي (C#={d1.PermitStatus})", d1.PermitStatus == Cycle.P_PARTIAL);
        // تسليم 2: صرف 40 (الباقي بالظبط) — الكمية = الأمتار الباقية 57.6 (مش m2(40)=57.6 كمان، لكن المنطق بياخد الباقي)
        var d2 = Cycle.BuildDelivery(new[]
        {
            new Cycle.DeliveryLineInput { LineId=1, Code="P-6060", Boxes=100, DeliveredBoxes=60, Qty=144,
                DeliveredQty=86.4, MPerBox=1.44, UnitPrice=85, DispenseBoxes=40 }
        });
        C($"تسليم2: متر=57.6 (الباقي بالظبط) (C#={d2.Lines[0].Qty})", Eq(d2.Lines[0].Qty, 57.6));
        C($"تسليم2: مستحق=5581.44 (C#={d2.Lines[0].Total})", Eq(d2.Lines[0].Total, 5581.44));
        C($"تسليم2: مصروف جديد=100 (C#={d2.Lines[0].NewDeliveredBoxes})", Eq(d2.Lines[0].NewDeliveredBoxes, 100));
        C($"تسليم2: مجموع الأمتار المصروفة=144 (C#={d2.Lines[0].NewDeliveredQty})", Eq(d2.Lines[0].NewDeliveredQty, 144));
        C($"تسليم2: الحالة=مصروف بالكامل (C#={d2.PermitStatus})", d2.PermitStatus == Cycle.P_DONE);
        // رفض الصرف فوق الباقي
        bool over = false;
        try { Cycle.BuildDelivery(new[] { new Cycle.DeliveryLineInput { LineId=1, Code="P-6060", Boxes=100, DeliveredBoxes=60, Qty=144, DeliveredQty=86.4, MPerBox=1.44, UnitPrice=85, DispenseBoxes=50 } }); }
        catch (Cycle.CycleError) { over = true; }
        C("بيرفض صرف أكتر من الباقي", over);
        Done();
    }

    public static void CycleT()
    {
        Reset();
        string s = Cycle.P_DRAFT;
        s = Cycle.Submit(s); C($"مسودة → بانتظار الاعتماد (C#={s})", s == Cycle.P_PENDING);
        s = Cycle.Approve(s); C($"بانتظار الاعتماد → معتمد (C#={s})", s == Cycle.P_APPROVED);
        Cycle.EnsureReleasable(s); C("المعتمد قابل لتوجيه إذن الصرف للمخزن", true);
        string d = Cycle.D_WAIT;
        d = Cycle.GateExit(d); C($"بانتظار الخروج → خرجت (الأمن) (C#={d})", d == Cycle.D_OUT);
        d = Cycle.Review(d); C($"خرجت → معتمد للفوترة (المالية) (C#={d})", d == Cycle.D_APPROVED);
        d = Cycle.Invoice(d); C($"معتمد للفوترة → تمت الفوترة (C#={d})", d == Cycle.D_INVOICED);
        bool blocked = false;
        try { Cycle.Invoice(Cycle.D_OUT); } catch (Cycle.CycleError) { blocked = true; }
        C("الفوترة مرفوضة قبل مراجعة المالية (حاجز الحالة)", blocked);
        blocked = false;
        try { Cycle.Approve(Cycle.P_DRAFT); } catch (Cycle.CycleError) { blocked = true; }
        C("الاعتماد مرفوض وهو لسه مسودة (حاجز الحالة)", blocked);
        C("تجاوز الحد: 100ألف+40ألف+20ألف > 120ألف → مرفوض", Cycle.OverCredit(100000, 40000, 20000, 120000));
        C("تحت الحد: 50ألف+0+10ألف < 120ألف → يعدّي", !Cycle.OverCredit(50000, 0, 10000, 120000));
        C("مفيش حد (0) → ميتفحصش", !Cycle.OverCredit(999999, 0, 999999, 0));
        Done();
    }

    public static void FinanceT()
    {
        Reset();
        var tmp = Path.Combine(Path.GetTempPath(), "venezia_fin_test.db");          // قاعدة نظيفة بكل الجداول (جدول trash ضمنها) + حسابات رئيسية
        if (File.Exists(tmp)) File.Delete(tmp);
        Db.SetDbPath(tmp); Db.Init(); Db.SeedAccountsIfEmpty();
        var d1 = Finance.AssetDepreciation(100000, 10000, 5, 2020, 1, 2026, 12);
        C($"إهلاك1: شهري=1500 (C#={d1.Monthly})", Eq(d1.Monthly, 1500));
        C($"إهلاك1: مجمع=90000 (C#={d1.Accumulated})", Eq(d1.Accumulated, 90000));
        C($"إهلاك1: دفترية=10000 (C#={d1.Book})", Eq(d1.Book, 10000));
        var d2 = Finance.AssetDepreciation(70000, 0, 10, 2024, 6, 2026, 12);
        C($"إهلاك2: شهري=583.33 (C#={d2.Monthly})", Eq(d2.Monthly, 583.33));
        C($"إهلاك2: مجمع=17499.9 (C#={d2.Accumulated})", Eq(d2.Accumulated, 17499.9));
        C($"إهلاك2: دفترية=52500.1 (C#={d2.Book})", Eq(d2.Book, 52500.1));
        C($"نسبة توريدات=1% (C#={Finance.WhtRateFor("توريدات")})", Eq(Finance.WhtRateFor("توريدات"), 1));
        C($"نسبة مقاولات=1% (C#={Finance.WhtRateFor("مقاولات")})", Eq(Finance.WhtRateFor("مقاولات"), 1));
        C($"نسبة خدمات=3% (C#={Finance.WhtRateFor("خدمات")})", Eq(Finance.WhtRateFor("خدمات"), 3));
        C($"نسبة عمولة/سمسرة=5% (C#={Finance.WhtRateFor("عمولة / سمسرة")})", Eq(Finance.WhtRateFor("عمولة / سمسرة"), 5));
        C($"خصم 100000 خدمات = 3000 (C#={Finance.WhtAmount(100000, "خدمات")})", Eq(Finance.WhtAmount(100000, "خدمات"), 3000));
        var post = Finance.InvoicePosting(15400, 2156, 17556);
        C($"قيد: مدين العملاء=17556 (C#={post.DebitCustomer})", Eq(post.DebitCustomer, 17556));
        C("قيد: دائن المبيعات+ض.ق.م = مدين العملاء (متوازن)", Eq(post.CreditSales + post.CreditVat, post.DebitCustomer));

        // --- شجرة التوجيه الحسابي (AccountTreePage) ---
        var tree = Data.Db.AccountTree();
        C($"الحسابات الافتراضية 18 رئيسي (C#={tree.Count})", tree.Count == 18);
        C("أول حساب «حساب رئيسي»", tree[0].Name == "حساب رئيسي");
        long mid = tree[0].Id;
        long sid = Data.Db.AddAccount("مركز تكلفة اختبار", true, mid);
        var t2 = Data.Db.AccountTree();
        C("اتضاف فرعي تحت الرئيسي", t2[0].Subs.Exists(x => x.Id == sid && x.Name == "مركز تكلفة اختبار"));
        C("التوجيه المسطّح: «الرئيسي ← الفرعي»", Data.Db.AccountOptions().Exists(o => o.Id == sid && o.Label == "حساب رئيسي ← مركز تكلفة اختبار"));
        Data.Db.RenameAccount(sid, "مركز معدّل");
        C("إعادة التسمية اشتغلت", Data.Db.AccountTree()[0].Subs.Exists(x => x.Id == sid && x.Name == "مركز معدّل"));
        Data.Db.ToggleAccount(sid, false);
        C("الإيقاف: مش بيظهر في المسطّح النشط", !Data.Db.AccountOptions(true).Exists(o => o.Id == sid));
        long mid2 = Data.Db.AddAccount("رئيسي للحذف", false, null);
        Data.Db.AddAccount("فرعي تابع", true, mid2);
        Data.Db.DeleteAccount(mid2);
        var t3 = Data.Db.AccountTree();
        C("حذف الرئيسي شال فروعه كمان", !t3.Exists(m => m.Id == mid2) && !Data.Db.AccountOptions(false).Exists(o => o.Label.Contains("فرعي تابع")));

        // --- معاينة قيد اليومية + القيد العكسي ---
        string jn = Fin.AddJournalEntry("قيد اختبار", new[] { new Fin.JLine("الصندوق", "", 500, 0, ""), new Fin.JLine("رأس المال", "", 0, 500, "") }, "admin");
        var je = Fin.JournalList().Find(r => (string)r["number"]! == jn)!;
        var det = Fin.JournalEntry((long)je["id"]!)!;
        C($"معاينة القيد: سطرين (C#={det.Lines.Count})", det.Lines.Count == 2);
        C($"معاينة القيد: الإجمالي 500 (C#={det.Total})", Eq(det.Total, 500));
        string rn = Fin.ReverseJournalEntry((long)je["id"]!, "admin");
        var rev = Fin.JournalEntry((long)Fin.JournalList().Find(r => (string)r["number"]! == rn)!["id"]!)!;
        C($"القيد العكسي: مدين الأول=0 دائن الأول=500 (معكوس) (C#={(double)rev.Lines[0]["debit"]!}/{(double)rev.Lines[0]["credit"]!})",
            Eq((double)rev.Lines[0]["debit"]!, 0) && Eq((double)rev.Lines[0]["credit"]!, 500));
        C("القيد العكسي متوازن (مدين=دائن)", Eq(rev.Lines.Sum(l => (double)l["debit"]!), rev.Lines.Sum(l => (double)l["credit"]!)));
        Done();
    }

    public static void TafqeetT()
    {
        Reset();
        void T(double a, string expect) { string got = Logic.Tafqeet.Of(a, "EGP"); C($"تفقيط {a}: {got}", got == expect); }
        T(16200.13, "فقط ستة عشر ألف ومئتان جنيهاً وثلاثة عشر قرشاً لا غير");
        T(23500.19, "فقط ثلاثة وعشرون ألف وخمسمائة جنيهاً وتسعة عشر قرشاً لا غير");
        T(0, "فقط صفر جنيه لا غير");
        T(1, "فقط واحد جنيه لا غير");
        T(2, "فقط اثنان جنيهان لا غير");
        T(1001, "فقط ألف وواحد جنيهاً لا غير");
        T(2000000.50, "فقط مليونان جنيهاً وخمسون قرشاً لا غير");
        T(23135.18, "فقط ثلاثة وعشرون ألف ومائة وخمسة وثلاثون جنيهاً وثمانية عشر قرشاً لا غير");
        Done();
    }

    public static void HrT()
    {
        Reset();
        var p1 = Hr.ComputePayroll(new Hr.SalaryInput { Shamel = 5000, Adaa = 1000, Arbah = 300, Taminat = 2000, CompanyIns = 220 });
        C($"مرتب1: تأمين الموظف=220 (C#={p1.InsEmp})", Eq(p1.InsEmp, 220));
        C($"مرتب1: إجمالي الخصومات=440 (C#={p1.TotalDed})", Eq(p1.TotalDed, 440));
        C($"مرتب1: الصافي=5860 (C#={p1.Net})", Eq(p1.Net, 5860));
        var p2 = Hr.ComputePayroll(new Hr.SalaryInput
        {
            Shamel = 5000, Adaa = 1000, Arbah = 300, Taminat = 2000, CompanyIns = 220,
            DaysAbsence = 2, Delays = 8, Clinic = 4, DaysSick = 1
        });
        C($"مرتب2: الغياب (شرائح)=483.33 (C#={p2.Absence})", Eq(p2.Absence, 483.33));
        C($"مرتب2: المرضى=50 (C#={p2.Sick})", Eq(p2.Sick, 50));
        C($"مرتب2: الجزاءات الإدارية=500 (C#={p2.Admin})", Eq(p2.Admin, 500));
        C($"مرتب2: إجمالي الخصومات=1473.33 (C#={p2.TotalDed})", Eq(p2.TotalDed, 1473.33));
        C($"مرتب2: الصافي=4826.67 (C#={p2.Net})", Eq(p2.Net, 4826.67));
        Done();
    }
}
