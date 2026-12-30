using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using VeneziaErp.Data;

namespace VeneziaErp;

/// <summary>
/// تجربة كاملة على SQL Server حقيقي (GitHub Actions): --sqltest
/// بياخد السيرفر من متغيرات البيئة VSQL_SERVER / VSQL_DB / VSQL_USER / VSQL_PW — واسم القاعدة لازم يبدأ بـ ci_ عشان عمره ما يشتغل على قاعدة حقيقية.
/// </summary>
static class SqlTests
{
    static int _ok, _bad;
    static void C(string m, bool ok, object? x = null) { Console.WriteLine((ok ? "✅ " : "❌ ") + m + (ok ? "" : $"   ← {x}")); if (ok) _ok++; else _bad++; }
    static void T(string name, Action a) { try { a(); } catch (Exception e) { C(name, false, e.GetType().Name + ": " + e.Message.Replace("\n", " ") + " @ " + e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains(".cs:line"))?.Trim()); } }
    static object? One(string sql) { using var c = Db.Open(); using var m = c.CreateCommand(); m.CommandText = sql; return m.ExecuteScalar(); }

    public static int Run()
    {
        string E(string k, string d = "") => Environment.GetEnvironmentVariable(k) is { Length: > 0 } v ? v : d; string db = E("VSQL_DB", "ci_net"); if (!db.StartsWith("ci_")) { Console.WriteLine("اسم القاعدة لازم يبدأ بـ ci_"); return 2; }
        var cfg = new DbConfig { Backend = "mssql", Server = E("VSQL_SERVER", "localhost"), Database = "master", Auth = E("VSQL_USER") == "" ? "windows" : "sql", Username = E("VSQL_USER"), PasswordEnc = DbConfig.Protect(E("VSQL_PW")) };
        T("الاتصال بالسيرفر", () => { Db.Use(cfg); Console.WriteLine(One("SELECT @@VERSION")?.ToString()?.Split('\n')[0]); Console.WriteLine("Collation: " + One("SELECT CONVERT(NVARCHAR(100),SERVERPROPERTY('Collation'))")); One($"IF DB_ID('{db}') IS NOT NULL BEGIN ALTER DATABASE [{db}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{db}]; END; CREATE DATABASE [{db}]"); C("اتصل وعمل قاعدة جديدة", true); });
        if (_bad > 0) return 1; cfg.Database = db;
        T("إنشاء الجداول", () => { Db.Init(); int n = Db.TableCount(); C($"الجداول اتعملت: {n}", n >= 70, n); Db.Init(); C("التشغيل التاني مابيكسرش حاجة", Db.TableCount() == n); });
        T("الكتالوج", () => { var s = Db.SeedCatalog(); C($"أصناف {s.Items} وعملاء {s.Customers}", s.Items > 12000 && s.Customers > 100, s); });
        T("العربي", () => { Fin.SetSetting("ci_ar", "سيراميكا فينيسيا — ٦٠×٦٠ م²"); C("النص العربي بيرجع زي ما هو", Fin.Setting("ci_ar") == "سيراميكا فينيسيا — ٦٠×٦٠ م²", Fin.Setting("ci_ar")); C("العربي جوه الاستعلام", Convert.ToInt64(One("SELECT COUNT(*) FROM settings WHERE value LIKE 'سيراميكا%'")) == 1); });
        T("أول مدير", () => { if (Session.NoUsers()) Session.CreateFirstAdmin("ci", "مدير التجربة", "ci-1234"); C("دخول بالباسورد", Session.Login("ci", "ci-1234")); C("باسورد غلط مرفوض", !Session.VerifyPassword("x")); });
        T("دورة البيع", () => { int b = SaleTests.Flow(); C("دورة البيع كاملة من التصريح للفاتورة النهائية", b == 0, b + " خطوة وقعت"); });
        long cust = 0; T("المالية", () =>
        {
            cust = Fin.Customers().First(c => c.Kind != "export").Id; var d = Fin.Today; double cash = Fin.CashBalance(); string rc = Fin.AddPayment(cust, 1000, "ci", d, "نقدي", "", "", null, "تجربة"); C("تحصيل " + rc, Math.Abs(Fin.CashBalance() - cash - 1000) < .01, Fin.CashBalance());
            string ck = Fin.AddPayment(cust, 500, "ci", d, "شيك", "123", "بنك مصر", d.AddDays(30), ""); long cid = Fin.PaymentByNumber(ck)!.L("id"); Fin.SetCheck(cid, "محصّل", "ci"); C("شيك واتحصّل", Fin.PaymentByNumber(ck)!.S("check_state") == "محصّل");
            string ex = Fin.AddExpense("مصروفات", 200, "ci", d, "نقدي", "", "ورشة", "", new List<Fin.Route> { new("مصروفات عمومية", "", 200, 0, 200) }); long xid = Fin.Expenses().First(r => r.S("number") == ex).L("id"); Fin.ApproveExpense(xid, "ci", true); C("سند صرف واتعمد", Fin.Expenses().First(r => r.L("id") == xid).B("approved"));
            string bk = Fin.AddBankDeposit("بنك مصر", 300, "ci", d, "1", "", "", "إيداع"); C("إيداع بنك " + bk, bk != ""); string je = Fin.AddJournalEntry("قيد تجربة", new[] { new Fin.JLine("مصروفات عمومية", "", 50, 0, ""), new Fin.JLine("إيرادات أخرى", "", 0, 50, "") }, "ci", d); C("قيد يومية " + je, je != "");
            long sup = Convert.ToInt64(Fin.SaveSupplier(new() { ["name"] = "مورد التجربة", ["category"] = "خام" }, 100, true, 0)); string pu = Fin.AddPurchase(sup, new List<Fin.PLine> { new("CI-RAW", "كاولين تجربة", 10, 25) }, "ci", d, "F1", "", "خام"); C("فاتورة مشتريات " + pu, pu != ""); Fin.PaySupplier(sup, 50, "ci", d, "نقدي");
            Fin.AddAsset("ماكينة", 12000, 5, d, 0, "معدات", "ci", ""); C("أصل ثابت", true); string rs = Fin.CancelPayment(Fin.PaymentByNumber(rc)!.L("id"), "تجربة", "ci"); var t = Fin.Trash.Rows().First(); C("إلغاء إيصال نزل المحذوفات", t.S("title").Contains(rc), t.S("title")); Fin.Trash.Restore(t.L("id"), "ci"); C("ورجع", Fin.PaymentByNumber(rc)!.S("status") == "مسجل");
        });
        T("المخازن", () =>
        {
            long w = Fin.Wh.Id("raw"); var it = Fin.Wh.Item("CI-RAW"); Fin.Wh.AddMove(it.Id, w, 40, 40, "وارد", Fin.Today, "تجربة", "ci", "مورد", "R1", 0); Fin.Wh.AddMove(it.Id, w, -15, -15, "منصرف", Fin.Today, "خط 1", "ci"); foreach (var k in Fin.Wh.Kinds) { long x = Fin.Wh.Id(k.Kind); Fin.Wh.Summary(x); Fin.Wh.TodaySales(x); foreach (var m in new[] { "in", "out", "" }) Fin.Wh.Moves(x, m, Fin.Today.AddDays(-9), Fin.Today, ""); Fin.Wh.Balances(x, "", ""); Fin.Wh.Groups(x, ""); }
            var bal = Fin.Wh.Balances(w, "CI-RAW", "")[0]; C("رصيد الخامة 35", bal.D("boxes") == 35, bal.D("boxes")); C("كارتة الصنف", Fin.Wh.BinCard(it.Id, w, null, null).Bal == 35); var u = Fin.Cost.Unpriced("خامات").First(r => r.S("code") == "CI-RAW"); Fin.Cost.Price(u.L("id"), 30); var v = Fin.Cost.Items("خامات", "CI-RAW")[0]; C("المتوسط المرجح 29", Math.Abs(v.D("avg") - 29) < .001, v.D("avg"));
            Fin.Cost.SaveBom("60×60", "ك", 20, 1.44, 40, 150, 2); Fin.Cost.SaveBom("60×60", "ك", 21, 1.44, 40, 150, 2); C("معيار التعبئة اتحدّث مش اتكرر", Fin.Cost.Boms().Count(b => b.S("size") == "60×60") == 1); Fin.Cost.SaveRecipe("R1", "خلطة", "جسم", new[] { ("كاولين", 60.0, 3.0) }); Fin.Cost.SaveDesign("D1", "تصميم", "60×60", "V3", new[] { ("أزرق", 10.0) }, 1000); Fin.Cost.AddRun(Fin.Today, "1", "D1", "60×60", new[] { 100.0, 5, 0, 0 }); C("التصميمات والخلطات والحصر", Fin.Cost.Recipes().Count == 1 && Fin.Cost.Designs().Count == 1 && Fin.Cost.Census(null, null).Count == 1); C("تكلفة المتر", Fin.Cost.Product("D1", "").Total > 0); Fin.Cost.Cps(null, null); Fin.Wh.AddCustody("س", "مقاول", "", "شنيور", 1, "", "", "ci"); foreach (var g in Fin.Wh.Reg.Keys) Fin.Wh.AddRegistry(g, _ => "تجربة", "ci");
        });
        T("سجل لكل جدول", () =>
        {
            int seen = 0, ed = 0, rm = 0; foreach (var t in Fin.Rec.Tables.Keys) T("سجل " + t, () =>
            {
                var id = One($"SELECT MAX(id) FROM {t}"); if (id is null or DBNull) return; seen++; var i = Fin.Rec.Get(t, Convert.ToInt64(id)); if (i.Fields.FirstOrDefault(f => f.F.Kind is "text" or "long" && f.F.Options == null && !f.F.Unique && f.F.Key != "code") is { F: not null } f0) { Fin.Rec.Update(t, i.Id, new() { [f0.F.Key] = "تعديل" }, "ci"); var j = Fin.Rec.Get(t, i.Id); if (j.Fields.First(x => x.F.Key == f0.F.Key).Value != "تعديل" || j.History.Count == 0) throw new Exception("التعديل ماتسجلش"); ed++; }
                if (t is "users" or "invoices" || Fin.Rec.Get(t, i.Id).NoRemove != "") return; try { Fin.Rec.Remove(t, i.Id, "تجربة", "ci"); } catch (FinError) { return; } var tr = Fin.Trash.Rows(); if (tr.Count == 0) throw new Exception("مانزلش المحذوفات"); try { Fin.Trash.Restore(tr[0].L("id"), "ci"); rm++; } catch (FinError e) { throw new Exception("مارجعش: " + e.Message); }
            }); C($"معاينة {seen} نوع سجل، تعديل {ed}، مسح ورجوع {rm}", seen >= 20 && ed >= 12 && rm >= 8, $"{seen}/{ed}/{rm}");
        });
        T("الشاشات", () =>
        {
            AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).WithInterFont().SetupWithoutStarting(); var w = new MainWindow { Width = 1366, Height = 768 }; w.Show(); int n = 0; void Pump() { for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); } } Pump();
            foreach (var (cy, s) in w.AllScreens().ToList()) T($"شاشة {cy}/{s}", () => { w.OpenScreen(cy, s); Pump(); n++; var h = w.FindControl<Panel>("TableHost")!; if (h.GetLogicalDescendants().OfType<TextBlock>().FirstOrDefault(x => x.Text?.StartsWith("تعذّر") == true) is { } bad) throw new Exception(bad.Text); if (h.Children.Count == 0) throw new Exception("فاضية"); }); C($"اتفتحت {n} شاشة", n > 60, n);
            if (E("VSQL_SHOT") is { Length: > 0 } f) { w.OpenScreen("المالية", "يومية حركة الخزينة"); Pump(); w.CaptureRenderedFrame()?.Save(f); }
        });
        Console.WriteLine($"\nالنتيجة على SQL Server: {_ok} ناجح / {_bad} فاشل"); return _bad == 0 ? 0 : 1;
    }
}
