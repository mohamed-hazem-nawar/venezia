using VeneziaErp.Data;
using Hd = VeneziaErp.Data.Fin.Hd;

namespace VeneziaErp;

/// <summary>عيوب الشؤون والعهد والأمن اللي ظهرت في مراجعة البايثون 1.0.106: --fix45 db</summary>
static class Batch45Tests
{
    public static int Run()
    {
        int bad = 0; void C(string m, bool ok) { Console.WriteLine((ok ? "✅ " : "❌ ") + m); if (!ok) bad++; } string Err(Action f) { try { f(); return ""; } catch (FinError e) { return e.Message; } }
        const string u = "test45"; string S1 = Hd.Shifts[0], S3 = Hd.Shifts[2]; var D = Fin.Today.AddDays(-9); DateTime At(DateOnly d, int h, int m = 0) => d.ToDateTime(new TimeOnly(h, m));
        long E(string c, string sh) { long i = Hd.SaveEmployee(new() { ["code"] = c, ["name"] = "م" + c, ["factory"] = "ف45", ["form_emp"] = "ق45", ["shift"] = sh }); Hd.SetCard(i, "K" + c); return i; } Row L(long e, DateOnly d) { var (a, b) = (d, d); using var s = new Fin.Sess(); return new Row { ["v"] = string.Join("|", s.All("SELECT effect,shift,log_in,out_time FROM employee_effects WHERE employee_id=@e AND date=@d", r => $"{r.Str(0)},{r.Str(1)},{r.Str(2)},{r.Str(3)}", ("e", e), ("d", d))) }; }
        long a = E("4501", S3), b = E("4502", S1), c = E("4503", S1), x = E("4504", S1);
        // الليلية
        var r1 = Hd.Swipe("K4501", "", "", At(D, 22, 5))!; var r2 = Hd.Swipe("K4501", "", "", At(D.AddDays(1), 8))!; C("خروج الليلية يوم إمبارح", r1.S("kind") == "حضور" && r2.S("kind") == "انصراف" && r2.Dt("day") == D && L(a, D).S("v") == $"حضور,{S3},22:05,08:00"); C("مفيش حضور زيادة الصبح", L(a, D.AddDays(1)).S("v") == "");
        C("ناسي الحضور: الضربة انصراف", Hd.Swipe("K4502", "", "", At(D, 15))!.S("kind") == "انصراف" && L(b, D).S("v") == ""); C("نسيان الكارت بيحسب الليلية صح", !Hd.CardMiss(D, D, "ف45").Any(r => r.S("code") == "4501"));
        // الجدول
        Hd.AssignShift("code", "4502", D.AddDays(2), D.AddDays(2), S3, u); C("يوم فات مايغيّرش الوردية الحالية", Hd.Get(b)!.S("shift") == S1); var r3 = Hd.Swipe("K4502", "", "", At(D.AddDays(2), 22, 10))!; var r4 = Hd.Swipe("K4502", "", "", At(D.AddDays(3), 8))!; C("الكارت بيمشي على جدول الورديات", r3.S("kind") == "حضور" && r4.Dt("day") == D.AddDays(2) && L(b, D.AddDays(2)).S("v").Contains(S3));
        Hd.AssignShift("code", "4503", D, D, S3, u); Hd.BulkEffect(D, "حضور", "code", "4503", true, u); C("التحريك الجماعي بوردية اليوم", L(c, D).S("v").StartsWith($"حضور,{S3}")); Hd.SetEffect(c, D, "حضور"); C("تعديل الحركة بيسيب الوردية", L(c, D).S("v").Contains(S3));
        Hd.SetEffect(b, D.AddDays(4), "غياب"); C("غياب والكارت", Hd.Swipe("K4502", "", "", At(D.AddDays(4), 7, 40))!.S("clash") == "غياب"); Hd.SetStatus(b, "suspended_temp", "تجربة"); C("الموقوف مايضربش", Err(() => Hd.Swipe("K4502", "", "", At(D.AddDays(5), 7, 40))).Contains("موقوف"));
        // الجماعي
        C("نطاق من غير قيمة", Err(() => Hd.PreviewBulk(D, "dept", "", true)) != "" && Err(() => Hd.BulkTargets("factory", " ", "status", "active", false)) != ""); Hd.SetStatus(x, "suspended_final", "ترك"); var tg = Hd.BulkTargets("factory", "ف45", "status", "active", false); C($"التفعيل الجماعي مايرجّعش المحذوف ({tg.Count})", tg.Count == 1 && tg[0].StartsWith("4502"));
        // الأرقام
        C("رقم قومي غلط", Err(() => Hd.SaveEmployee(new() { ["national_id"] = "99999999999999" }, a)).Contains("مش مظبوط") && Err(() => Hd.SaveEmployee(new() { ["national_id"] = "123" }, a)) != "" && Err(() => Fin.Rec.Update("employees", a, new() { ["national_id"] = "123" }, u)) != ""); Hd.SaveEmployee(new() { ["national_id"] = "29001010199917" }, a); C("رقم قومي مكرر", Err(() => Hd.SaveEmployee(new() { ["national_id"] = "29001010199917" }, c)).Contains("متسجّل")); C("موبايل", Err(() => Hd.SaveEmployee(new() { ["mobile"] = "0100" }, a)) != "");
        Hd.Transfer(a, "ف46", "ق45"); C("النقل", Hd.Get(a)!.S("factory") == "ف46");
        // الجزاءات
        C("جزاء من غير سبب", Err(() => Hd.AddPenalty(a, "جزاء", Fin.Today, 1, "", "", u)).Contains("سبب")); Hd.AddPenalty(a, "جزاء", Fin.Today, .5, "س", "", u); C("نفس الجزاء", Hd.SamePenalty(a, "جزاء", Fin.Today, .5) && !Hd.SamePenalty(a, "جزاء", Fin.Today, 1));
        var cy = Fin.Today.Day > 20 ? Fin.Today.AddMonths(1) : Fin.Today; var (ca, cb) = Hd.Cycle(cy.Year, cy.Month); string f = Path.Combine(Path.GetTempPath(), "p45.xlsx"); using (var wb = new ClosedXML.Excel.XLWorkbook()) { var w = wb.AddWorksheet("x"); var h = new[] { "كود", "سبب الجزاء", "تاريخ الجزاء", "الجزاء" }; for (int i = 0; i < 4; i++) w.Cell(1, i + 1).Value = h[i]; w.Cell(2, 1).Value = "4501"; w.Cell(2, 2).Value = "ت"; w.Cell(2, 3).Value = ca.ToString("dd/MM/yyyy"); w.Cell(2, 4).Value = 1; w.Cell(3, 1).Value = "4503"; w.Cell(3, 2).Value = "ت"; w.Cell(3, 3).Value = "01/01/2020"; w.Cell(3, 4).Value = 1; wb.SaveAs(f); }
        var i1 = Hd.ImportPenalties(f, true, "جزاء", cy.Year, cy.Month, u); var i2 = Hd.ImportPenalties(f, true, "جزاء", cy.Year, cy.Month, u); C($"استيراد الجزاءات مرتين ({i1.New}/{i2.New})", i1.New == 1 && i1.Errors.Count == 1 && i2.New == 0 && i2.Errors.Count == 2);
        // التأخير والمواعيد
        Hd.SetDelay(a, ca, 20, u); Hd.SetDelay(c, ca, 20, u); C("التصفير للمصنع بس", Hd.ResetLateness(cy.Year, cy.Month, "ف46") >= 1 && Hd.Delays(cy.Year, cy.Month, "ف45", "").Any(r => r.S("code") == "4503")); var g = Hd.Gate(); Hd.CheckGate(g); g[S1]["late_from"] = "20:00"; C("مواعيد غلط", Err(() => Hd.CheckGate(g)).Contains("بدء التأخير"));
        // العهد والمراسلات والشهادات
        Hd.SaveCustody(a, "لابتوب", "SN45", 1, ""); C("نفس السيريال", Err(() => Hd.SaveCustody(c, "لابتوب", "sn45", 1, "")).Contains("4501")); var cu = Hd.ItCustody("").First(r => r.S("serial") == "SN45"); Hd.ReturnCustody(cu.L("id")); C("بعد الاستلام يتسلّم", Err(() => Hd.SaveCustody(c, "لابتوب", "sn45", 1, "")) == "");
        C("المحافظة من العنوان", Hd.LetterGov("ميت القائد / مركز العياط / الجيزة") == "الجيزة" && Hd.LetterGov("") == ""); C("بيانات الشهادة الناقصة", Hd.CertMissing(c, "شهادة خبرة").Contains("الوظيفة")); Hd.SaveLetter("أ45", "الجيزة", "2", "شارع <1>", ""); string cv = HrPrint.Covers(Hd.Letters().Where(r => r.S("to") == "أ45").Take(1).ToList()); string ht = File.Exists(cv) ? File.ReadAllText(cv) : cv; C("غلاف المحدَّد بس", ht.Split("إلى السيد").Length == 2 && ht.Contains("&lt;1&gt;"));
        using (var s = new Fin.Sess()) { var lg = s.All("SELECT action FROM audit_log ORDER BY id DESC", r => r.Str(0)).Take(80).ToHashSet(); C("الرقابة", new[] { "حالة موظف", "نقل موظف", "تعيين وردية", "تصفير تأخيرات", "تسليم عهدة", "استرداد عهدة" }.All(lg.Contains)); }
        Console.WriteLine($"fails={bad}"); return bad;
    }
}
