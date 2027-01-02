using VeneziaErp.Data;
using Sa = VeneziaErp.Data.Fin.Sa;
using Wh = VeneziaErp.Data.Fin.Wh;

namespace VeneziaErp;

/// <summary>إصلاحات 1.1.43 على نسخة من قاعدة نضيفة: --fix43 db</summary>
static class Batch43Tests
{
    public static int Run()
    {
        int bad = 0; void C(string m, bool ok) { Console.WriteLine((ok ? "✅ " : "❌ ") + m); if (!ok) bad++; } string Err(Action f) { try { f(); return ""; } catch (FinError e) { return e.Message; } } Session.Current = new Session.User(1, "test43", "مختبر", true, Array.Empty<string>(), new()); string u = Session.Name; var t = Fin.Today;
        // التوجيه
        Fin.Route R(string m, string s, double a) => new(m, s, a); var x = Fin.SplitRouting(new() { R("المرتبات", "", 100.5), R("صيانة وإصلاحات", "ورشة", 50), R("", "", 10) }, 170.5, "ف");
        C("التوجيه على كذا حساب", x.Count == 3 && x[0].V == 110.5 && x[1].V == 50 && x[2] == (Fin.AcPending, "", 10.0)); C("من غير توجيه خالص", Fin.SplitRouting(new(), 5, "ف", "ص")[0] == ("ف", "ص", 5.0));
        string ex = Fin.AddExpense("مصروفات", 150.75, u, t, routing: new() { R("المرتبات", "", 100.5), R("صيانة وإصلاحات", "ورشة", 50.25) }); Fin.ApproveExpense(Fin.Expenses(q: ex)[0].L("id"), u); string cm = Fin.AddCash("منصرف", 30.3, "اختبار", u, t, routing: new() { R("المرتبات", "", 20.1), R("مبالغ تحت التسوية", "", 10.2) });
        var (tb, tot) = Fin.TrialBalance(); double A(string a) => tb.FirstOrDefault(r => r.S("account") == a)?.D("debit") ?? 0; C("الأستاذ موزّع", A("المرتبات") == 120.6 && A("صيانة وإصلاحات") == 50.25 && A("مبالغ تحت التسوية") == 10.2); C("الميزان متوازن", tot.D("debit") == tot.D("credit"));
        C("تصنيف الحسابات", Fin.AccountClass("المرتبات") == "مصروف" && Fin.AccountClass("مباني وإنشاءات") == "أصل");
        // العملاء: الدولار لوحده
        long lc = Sa.Customers(false)[0].L("id"), ag = Sa.Customers(true)[0].L("id"); var (_, k0) = Fin.AllCustomerBalances(); string p1 = Fin.AddPayment(lc, 100.25, u), p2 = Fin.AddPayment(ag, 7, u); var (rows, k) = Fin.AllCustomerBalances();
        C("الدولار مابيتجمعش", Math.Abs(k.D("credit") - k0.D("credit") - 100.25) < .001 && Math.Abs(k.D("usd_net") - k0.D("usd_net") + 7) < .001 && rows.First(r => r.L("id") == ag).S("cur") == "$"); Fin.CancelPayment(Fin.PaymentByNumber(p1)!.L("id"), "تجربة", u);
        long sup = Fin.SaveSupplier(new() { ["name"] = "مورد 43", ["tax_id"] = "123456789", ["category"] = "خام" }, 0, true); string sp = Fin.PaySupplier(sup, 12.5, u); var au = Fin.AuditRows(t, t).Select(r => r.S("target")).ToHashSet(); C("سجل الرقابة فيه التحصيل والمورد", au.Contains(p1) && au.Contains(p2) && au.Contains(sp)); C("الإلغاء في السجل", Fin.AuditRows(t, t, q: p1).Count == 2);
        C("أول تاريخ", Fin.FirstDate() <= t);
        // المخازن
        long fw = Wh.Id("finished"), rw = Wh.Id("raw"); using (var s = new Fin.Sess(true)) { s.Exec("INSERT INTO items(extra,code,gs1,name,size,category,kind,sorting,pricing_spec,color,tiles_per_box,meters_per_box,price,active,added_at,price_usd,min_stock,cost) VALUES('','T43','','صنف 43','60*120','','','','','',0,1.44,100,1,'',0,0,0)"); s.Commit(); } long it = Wh.Item("T43").Id;
        Wh.AddMove(it, fw, 14.4, 10, "رصيد أول المدة", t, "", u); Wh.Stocktake(it, fw, 7, true, u); var b = Wh.Balances(fw, "T43", "")[0]; C($"جرد بالكرتونة {b.D("boxes")}/{b.D("qty")}", Math.Abs(b.D("boxes") - 7) < .001 && Math.Abs(b.D("qty") - 10.08) < .001); Wh.Stocktake(it, fw, 14.4, false, u); b = Wh.Balances(fw, "T43", "")[0]; C($"جرد بالمتر {b.D("boxes")}/{b.D("qty")}", Math.Abs(b.D("boxes") - 10) < .001 && Math.Abs(b.D("qty") - 14.4) < .001);
        using (var s = new Fin.Sess(true)) { s.Exec("UPDATE items SET meters_per_box=1.625 WHERE id=@i", ("i", it)); s.Exec("INSERT INTO stock_moves(date,item_id,warehouse_id,qty,boxes,kind,notes,created_by,supplier,ref_no,unit_cost) VALUES(@d,@i,@w,-24.525,-15,'منصرف','','u','','',0)", ("d", t), ("i", it), ("w", fw)); s.Commit(); }
        Wh.Stocktake(it, fw, 0, true, u); b = Wh.Balances(fw, "T43", "")[0]; using (var s = new Fin.Sess()) C("جرد سالب على صفر من غير كسور", Math.Abs(s.Num("SELECT SUM(qty) FROM stock_moves WHERE item_id=@i", ("i", it))) < .00005 && b.S("state") == "نافد"); Wh.Stocktake(it, fw, 10, true, u);
        string o1 = Wh.AddInternal(fw, Wh.OutCh, t, new() { new(it, "T43", "صنف 43", 4, 0) }, "", "", u); C("إلغاء من غير سبب", Err(() => Wh.CancelInternal(fw, o1, "", u)) != ""); Wh.CancelInternal(fw, o1, "غلط", u); b = Wh.Balances(fw, "T43", "")[0]; C("إلغاء الصرف الداخلي رجّع الرصيد", Math.Abs(b.D("boxes") - 10) < .001 && Wh.InternalMoves(fw, "", t, t, o1).Count == 0);
        string i1 = Wh.AddInternal(fw, Wh.InCh, t, new() { new(it, "T43", "صنف 43", 5, 0) }, "", "", u); Wh.AddInternal(fw, Wh.OutIn, t, new() { new(it, "T43", "صنف 43", 14, 0) }, "", "", u); C("إضافة اتصرف منها ماتتلغيش", Err(() => Wh.CancelInternal(fw, i1, "غلط", u)).Contains("بالسالب"));
        C("مخزن فيه رصيد مايتعطلش", Err(() => Wh.SetActive(fw, false)).Contains("فيه رصيد")); long nw = Wh.Add("مخزن 43"); Wh.SetActive(nw, false); C("الفاضي بيتعطل", Wh.All().First(w => w.L("id") == nw).L("active") == 0);
        // الربحية + حد الائتمان + استيراد ملف البرنامج نفسه
        C("من غير تكلفة مفيش ربح", !Fin.ItemCostProfit("T43")[0].B("known") && Fin.ItemCostProfit("T43")[0].D("margin") == 0);
        var all = Sa.Customers(false); var gv = all.Select(r => r.S("city")).FirstOrDefault(g => g.Contains('ة')); if (gv != null) C($"المحافظة «{gv}» بأي كتابة", Sa.CreditIds(gv.Replace('ة', 'ه')).Count == Sa.CreditIds(gv).Count && Sa.CreditIds(gv).Count > 0); C("محافظة غلط مابتغيّرش حاجة", Err(() => Sa.BulkCredit("مفيش كده", 5, u)) != "");
        string f = Path.Combine(Path.GetTempPath(), "x43.xlsx"); using (var wb = new ClosedXML.Excel.XLWorkbook()) { var ws = wb.AddWorksheet("الأصناف"); void W(int r, params object[] v) { for (int i = 0; i < v.Length; i++) ws.Cell(r, i + 1).Value = ClosedXML.Excel.XLCellValue.FromObject(v[i]); } W(1, "الكود", "الاسم", "المقاس", "م²/كرتونة", "سعر التصدير ($)", "سعر المتر", "الحالة"); W(2, "T43", "صنف 43", "60*120", 1.44, "—", 123.45, "نشط"); W(3, "T44", "صنف 44", "60*60", 1.5, 3.2, 90, "نشط"); wb.SaveAs(f); }
        var im = Sa.ImportItems(f, true); var g3 = Sa.Items(true, "T4"); C($"استيراد ملف البرنامج (جديد {im.New} تحديث {im.Updated})", im.New == 1 && im.Updated == 1 && im.Errors.Count == 0 && g3.Any(r => r.S("code") == "T43" && r.D("price") == 123.45) && g3.Any(r => r.S("code") == "T44" && r.D("price_usd") == 3.2 && r.D("mpb") == 1.5));
        // وارد لحسابات أخرى: البيانات كلها بتتعرض وتتعدّل
        string cn = Fin.AddCash("وارد", 75.5, "فلان — سلفة", u, t, "104", "مبالغ تحت التسوية", null, new() { ["payer"] = "فلان", ["phone"] = "0100", ["nat"] = "104", ["desc"] = "سلفة" }); long ci = Fin.CashReceipts(t, t).First(r => r.S("number") == cn).L("cid"); var ri = Fin.Rec.Get("cash_moves", ci);
        C("بيانات الدافع في المعاينة", ri.Pairs.Contains(("الاسم", "فلان")) && ri.Pairs.Contains(("التليفون", "0100")) && ri.Fields.Count == 4); C("تليفون بحروف مرفوض", Err(() => Fin.Rec.Update("cash_moves", ci, new() { ["phone"] = "abc" }, u)) != "");
        C("تعديل بيانات الدافع", Fin.Rec.Update("cash_moves", ci, new() { ["payer"] = "علان", ["phone"] = "0111" }, u) == 2 && Fin.CashReceipts(t, t).First(r => r.L("cid") == ci).S("party") == "علان — سلفة" && Fin.Rec.Get("cash_moves", ci).Pairs.Contains(("التليفون", "0111")));
        return bad;
    }
}
