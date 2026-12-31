using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace VeneziaErp.Data;

/// <summary>استيراد وتصدير إكسل المالية — نقل finance_import.py + table_reader (العناوين والأرقام) + import_guard.py.</summary>
public static partial class Fin
{
    public sealed class ImpResult { public int New, Updated; public List<string> Errors = new(); public List<string> Preview = new(); }
    public static string Norm(string? s) { s = s ?? ""; foreach (var (a, b) in new[] { ("أ", "ا"), ("إ", "ا"), ("آ", "ا"), ("ة", "ه"), ("ى", "ي"), ("ـ", ""), ("\u200f", ""), ("\u200e", ""), ("\ufeff", "") }) s = s.Replace(a, b); s = Regex.Replace(s, "[\u064B-\u0652]", ""); s = Regex.Replace(s, "[*:：]+", " "); return Regex.Replace(s, @"\s+", " ").Trim().ToLowerInvariant(); }
    /// <summary>to_number: 1,250.50 / ١٢٥٠٫٥ / «250 ج.م» / (100) سالب.</summary>
    /// <summary>رقم كاتبه المستخدم: حروف أو فاضي = خطأ، مش صفر.</summary>
    public static double NumOr(string? t, string what) { string x = (t ?? "").Trim(); if (x == "" || !x.Any(char.IsDigit) || x.Any(char.IsLetter)) throw new FinError($"{what}: «{x}» مش رقم"); return ToNumber(x); }
    public static double ToNumber(object? v)
    {
        if (v is double d) return d; if (v == null) return 0; var sb = new StringBuilder(); foreach (char c in v.ToString()!) sb.Append(c is >= '٠' and <= '٩' ? (char)(c - '٠' + '0') : c is >= '۰' and <= '۹' ? (char)(c - '۰' + '0') : c == '٫' ? '.' : c == '٬' ? ',' : c); string s = sb.ToString().Trim(); bool neg = s.StartsWith('(') && s.EndsWith(')'); s = Regex.Replace(s, @"[^\d.,\-]", ""); int cm = s.Count(c => c == ',');
        s = cm > 0 && s.Contains('.') ? s.Replace(",", "") : cm == 1 && s.Split(',')[1].Length != 3 ? s.Replace(",", ".") : s.Replace(",", ""); return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? neg ? -Math.Abs(n) : n : 0;
    }
    static string Tx(object? v) => v switch { null => "", DateTime t => t.ToString("yyyy-MM-dd"), double d when d == Math.Floor(d) && Math.Abs(d) < 1e15 => ((long)d).ToString(), _ => Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim() };
    static DateOnly Dy(object? v) { if (v is DateTime t) return DateOnly.FromDateTime(t); foreach (var f in new[] { "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "yyyy/MM/dd", "yyyy/M/d", "yyyy-M-d" }) if (DateOnly.TryParseExact(Tx(v), f, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d; return Today; }

    static List<(string Name, List<object?[]> Rows)> Sheets(string path)
    {
        if (Path.GetExtension(path).ToLowerInvariant() is ".csv" or ".txt" or ".tsv")
        {
            var bytes = File.ReadAllBytes(path); string text; try { text = new UTF8Encoding(false, true).GetString(bytes); } catch { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); text = Encoding.GetEncoding(1256).GetString(bytes); }
            var lines = text.TrimStart('\ufeff').Split('\n'); char sep = new[] { '\t', ';', ',' }.OrderByDescending(c => lines[0].Count(x => x == c)).First(); return new() { ("csv", lines.Select(l => Csv(l.TrimEnd('\r'), sep)).ToList()) };
        }
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); using var wb = new XLWorkbook(fs);
        return wb.Worksheets.Select(ws => (ws.Name, ws.RangeUsed() is { } u ? u.Rows().Select(r => r.Cells(1, u.ColumnCount()).Select(c => { var v = c.Value; return v.IsBlank ? null : v.IsNumber ? v.GetNumber() : v.IsDateTime ? v.GetDateTime() : (object?)v.ToString(CultureInfo.InvariantCulture).Trim(); }).ToArray()).ToList() : new List<object?[]>())).ToList();
    }
    static object?[] Csv(string l, char sep) { var o = new List<object?>(); var sb = new StringBuilder(); bool q = false; for (int i = 0; i < l.Length; i++) { char c = l[i]; if (c == '"') { if (q && i + 1 < l.Length && l[i + 1] == '"') { sb.Append('"'); i++; } else q = !q; } else if (c == sep && !q) { o.Add(sb.ToString().Trim()); sb.Clear(); } else sb.Append(c); } o.Add(sb.ToString().Trim()); return o.ToArray(); }
    static bool Blank(object? v) => v == null || v is string s && s.Trim() == "";
    static int HeaderIndex(List<object?[]> rows, HashSet<string> exp)
    {
        int best = -1, score = 0; for (int i = 0; i < Math.Min(15, rows.Count); i++) { var t = rows[i].OfType<string>().Where(x => x.Trim() != "").Select(Norm).ToList(); int hit = t.Distinct().Count(exp.Contains); if (t.Count < 2 && hit == 0) continue; int sc = t.Count + 10 * hit; if (sc > score) { best = i; score = sc; } }
        return best >= 0 ? best : rows.FindIndex(r => r.Any(v => !Blank(v)));
    }
    sealed class XRow { public int N; public Dictionary<string, object?> V = new(); public object? Pick(params string[] names) { foreach (var n in names) if (V.TryGetValue(Norm(n), out var v) && !Blank(v)) return v; return null; } public string T(params string[] n) => Tx(Pick(n)); public double F(params string[] n) => ToNumber(Pick(n)); }
    static List<XRow> ReadRows(string path, params string[] expected)
    {
        var skip = new[] { "تعليمات", "قوائم", "مثال", "instructions", "lists" }.Select(Norm).ToHashSet(); var exp = expected.Select(Norm).ToHashSet(); var c = Sheets(path).Where(s => !skip.Contains(Norm(s.Name)) && s.Rows.Any(r => r.Any(v => !Blank(v)))).ToList(); if (c.Count == 0) return new();
        int Score((string, List<object?[]> R) s) { int h = HeaderIndex(s.R, exp); return h < 0 ? 0 : s.R[h].Select(v => Norm(Tx(v))).Distinct().Count(exp.Contains); } var pick = c.FirstOrDefault(s => Norm(s.Name) == Norm("البيانات")); if (pick.Rows == null) pick = c.OrderByDescending(Score).First();
        int hi = HeaderIndex(pick.Rows, exp); if (hi < 0) return new(); var hdr = pick.Rows[hi].Select(v => Norm(Tx(v))).ToArray(); var o = new List<XRow>(); int n = 2;
        foreach (var r in pick.Rows.Skip(hi + 1)) { if (r.All(Blank)) continue; var x = new XRow { N = n++ }; for (int i = 0; i < Math.Min(hdr.Length, r.Length); i++) if (hdr[i] != "") x.V[hdr[i]] = r[i]; o.Add(x); } return o;
    }
    static string TaxOf(XRow r, params string[] n) { string t = r.T(n).Replace("-", "").Replace(" ", ""); return t.EndsWith(".0") ? t[..^2] : t; }
    static string SupCat(string t) => t.Contains("قطع") || t.Contains("غيار") ? "قطع غيار" : t.Contains("زيت") || t.Contains("زيوت") || t.Contains("محروق") ? "زيوت" : t.Contains("تعبئة") || t.Contains("تغليف") ? "تعبئة" : t.Contains("خدم") ? "خدمات" : t.Contains("خام") || t.Contains("مواد") ? "خام" : t == "" ? "خام" : t;

    public static ImpResult ImportSuppliers(string path, bool apply)
    {
        var res = new ImpResult(); using var s = new Sess(true); var ex = new Dictionary<string, long>(); foreach (var x in s.All("SELECT id,tax_id,name FROM suppliers ORDER BY id", r => (r.Lng(0), r.Str(1) != "" ? r.Str(1) : r.Str(2)))) ex[x.Item2] = x.Item1;
        foreach (var r in ReadRows(path, "اسم المورد", "الرقم الضريبي"))
        {
            string name = r.T("اسم المورد", "اسم المورد / الشركة", "الاسم", "اسم المورد الرسمي"); if (name == "") { res.Errors.Add($"سطر {r.N}: اسم المورد فاضي"); continue; } string tax = TaxOf(r, "الرقم الضريبي", "الرقم الضريبى"), key = tax != "" ? tax : name;
            var v = new (string, object?)[] { ("name", name), ("tax_id", tax), ("code", r.T("الكود", "كود المورد")), ("reg_no", r.T("السجل التجاري")), ("category", SupCat(r.T("التصنيف", "تصنيف التوريد", "النوع"))), ("activity", r.T("النشاط", "أنشطة التوريد", "نشاط التوريد")), ("governorate", r.T("المحافظة")), ("address", r.T("العنوان")), ("phone", r.T("الهاتف", "التليفون", "الموبايل")), ("contact", r.T("مسؤول الاتصال", "مسؤول الاتصال / الهاتف")), ("opening", r.F("رصيد افتتاحي", "الرصيد الافتتاحي")) };
            bool act = r.T("الحالة") is not ("معطل" or "موقوف" or "غير نشط"), old = ex.TryGetValue(key, out long id); res.Preview.Add($"{(old ? "✎ تحديث" : "＋ جديد")}: {name} — {v[4].Item2}");
            if (old) { res.Updated++; var set = v.Where(x => x.Item2 is not ("" or 0.0)).ToList(); s.Exec("UPDATE suppliers SET " + string.Join(",", set.Select(x => $"{x.Item1}=@{x.Item1}")) + ",active=@ac WHERE id=@i", set.Append(("ac", act)).Append(("i", id)).ToArray()); }
            else { res.New++; ex[key] = s.Insert("suppliers", v.Append(("extra", "")).Append(("notes", "")).Append(("active", act)).Append(("created_at", DateTime.Now)).ToArray()); }
        }
        if (apply) s.Commit(); return res;
    }
    public static ImpResult ImportPurchases(string path, bool apply, string kind)
    {
        var res = new ImpResult(); using var s = new Sess(true); var tax2 = new Dictionary<string, (long, string)>(); var nm2 = new Dictionary<string, (long, string)>(); foreach (var x in s.All("SELECT id,tax_id,name FROM suppliers ORDER BY id", r => (r.Lng(0), r.Str(1), r.Str(2)))) { if (x.Item2 != "") tax2[x.Item2] = (x.Item1, x.Item2); nm2[x.Item3.Trim()] = (x.Item1, x.Item2); }
        foreach (var r in ReadRows(path, "المبلغ قبل الضريبة"))
        {
            string name = r.T("اسم المورد", "اسم المورد / الشركة", "المورد", "اسم الممول"), tax = TaxOf(r, "الرقم الضريبي", "الرقم الضريبي للمورد", "الرقم الضريبي للممول"); double b = r.F("المبلغ قبل الضريبة", "المبلغ الأساسي", "القيمة", "القيمة الإجمالية للتعامل"); if (name == "" && tax == "") { if (b != 0) res.Errors.Add($"سطر {r.N}: مفيش مورد"); continue; } if (b <= 0) { res.Errors.Add($"سطر {r.N}: المبلغ قبل الضريبة صفر ({name})"); continue; }
            string deal = r.T("طبيعة التعامل", "نوع التعامل"); if (deal == "") deal = "توريدات"; double vr = r.F("نسبة ض.ق.م", "نسبة الضريبة"); if (vr == 0) vr = 14; var wo = r.Pick("نسبة الخصم", "نسبة أ.ت.ص", "النسبة"); double wr = wo != null ? ToNumber(wo) : WhtFor(deal); string rf = r.T("رقم فاتورة المورد", "رقم الفاتورة", "المرجع"); res.Preview.Add($"＋ جديد: {(rf == "" ? "-" : rf)} — {(name == "" ? tax : name)} — {M(b)}"); res.New++;
            if (!(tax != "" && tax2.TryGetValue(tax, out var sp)) && !nm2.TryGetValue(name, out sp)) { string nn = name == "" ? tax : name; sp = (s.Insert("suppliers", SupFields.Select(k => (k, (object?)(k == "name" ? nn : k == "tax_id" ? tax : k == "category" ? SupCat(kind) : ""))).Append(("extra", "")).Append(("opening", 0.0)).Append(("active", true)).Append(("created_at", DateTime.Now)).ToArray()), tax); if (tax != "") tax2[tax] = sp; nm2[nn] = sp; }
            b = R2(b); vr = R2(vr); wr = R2(wr); double vat = R2(b * vr / 100), wht = R2(b * wr / 100); InsPurchase(s, Next(s, "purchases", "PU", "pu_next"), Dy(r.Pick("التاريخ", "تاريخ الاستلام", "تاريخ التعامل", "تاريخ الفاتورة")), sp.Item1, null, rf, R2(b + vat - wht), kind, deal, sp.Item2 != "" ? sp.Item2 : tax, b, vr, vat, wr, wht, r.T("ملاحظات"), "");
        }
        if (apply) s.Commit(); return res;
    }
    public static ImpResult ImportPayments(string path, bool apply, string force = "")
    {
        var res = new ImpResult(); using var s = new Sess(true); var tax2 = new Dictionary<string, long>(); var nm2 = new Dictionary<string, long>(); foreach (var x in s.All("SELECT id,tax_id,name FROM customers ORDER BY id", r => (r.Lng(0), r.Str(1), r.Str(2)))) { if (x.Item2 != "") tax2[x.Item2] = x.Item1; nm2[x.Item3.Trim()] = x.Item1; }
        foreach (var r in ReadRows(path, "المبلغ"))
        {
            double a = r.F("المبلغ", "المبلغ المحصل", "قيمة الشيك", "المبلغ النقدي"); string name = r.T("اسم العميل", "العميل", "العميل الآجل", "المسدد"), tax = TaxOf(r, "الرقم الضريبي"); if (a <= 0) { if (name != "") res.Errors.Add($"سطر {r.N}: المبلغ صفر ({name})"); continue; } if (name == "" && tax == "") { res.Errors.Add($"سطر {r.N}: مفيش عميل"); continue; }
            string m = force != "" ? force : r.T("طريقة الدفع", "طريقة السداد"); if (m == "") m = "نقدي"; bool chk = m.Contains("شيك"); string rf = r.T("المرجع", "رقم الشيك", "رقم الإيصال", "رقم الشيك الورقي"); var due = r.Pick("تاريخ الاستحقاق", "استحقاق الصرف"); res.Preview.Add($"＋ جديد: {(rf == "" ? "-" : rf)} — {(name == "" ? tax : name)} — {M(a)}"); res.New++;
            if (!(tax != "" && tax2.TryGetValue(tax, out long cid)) && !nm2.TryGetValue(name, out cid)) { string nn = name == "" ? tax : name; cid = s.Insert("customers", ("name", nn), ("tax_id", tax), ("receiver_type", "P"), ("extra", ""), ("governorate", ""), ("address", ""), ("phone", ""), ("notes", ""), ("active", true), ("credit_limit", 0.0), ("nickname", ""), ("old_code", ""), ("since", ""), ("kind", "local"), ("country", ""), ("country_code", "")); if (tax != "") tax2[tax] = cid; nm2[nn] = cid; }
            InsPayment(s, Next(s, "payments", "RC", "rc_next"), Dy(r.Pick("التاريخ", "تاريخ الاستلام", "تاريخ الإيصال")), cid, R2(a), "EGP", chk ? "شيك" : m, rf, r.T("البنك", "البنك الساحب", "البنك الموجّه"), r.T("التوجيه الحسابي", "حساب التوجيه", "الحساب"), due == null ? null : Dy(due), r.T("ملاحظات", "البيان"), "", chk ? "تحت التحصيل" : "");
        }
        if (apply) s.Commit(); return res;
    }

    // ------------------------------------------------------------------ حماية الاستيراد (import_guard.py)
    public const int MaxFails = 5;
    public static void ImportLog(string page, string file, string result, string note = "", int added = 0, int updated = 0)
    { try { using var s = new Sess(true); s.Insert("import_log", ("at", DateTime.Now), ("username", Session.Name), ("page", page), ("file_name", Path.GetFileName(file)), ("added", added), ("updated", updated), ("computer", Environment.MachineName), ("win_user", Environment.UserName), ("ip", LocalIp()), ("result", result), ("note", Cut(note, 400))); s.Commit(); } catch { } }
    static int FailsToday() { using var s = new Sess(); return (int)s.Num("SELECT COUNT(*) FROM import_log WHERE username=@u AND at>=@t AND result=@r", ("u", Session.Name), ("t", DateTime.Today), ("r", "فشل الباسورد")); }
    public static void CanImport()
    { if (!Session.Has("excel_import")) throw new FinError("معندكش صلاحية استيراد ملفات Excel.\nاطلبها من مدير النظام."); if (Setting("import_pw_hash") == "") throw new FinError("باسورد الاستيراد لسه متعملش.\nالأدمن يحدده من: الإعدادات ← باسورد استيراد الإكسل."); if (FailsToday() >= MaxFails) throw new FinError($"الاستيراد اتقفل النهارده بعد {MaxFails} محاولات باسورد غلط. كلم مدير النظام."); }
    public static void VerifyImport(string userPw, string importPw, string page)
    { bool u = Session.VerifyPassword(userPw), i = Session.Check(importPw, Setting("import_pw_hash")); if (u && i) return; string w = u ? "باسورد الاستيراد" : "باسورد المستخدم"; ImportLog(page, "", "فشل الباسورد", w + " غلط"); int left = MaxFails - FailsToday(); throw new FinError($"{w} غلط." + (left > 0 ? $" باقي {left} محاولات النهارده." : " الاستيراد اتقفل النهارده.")); }

    // ------------------------------------------------------------------ التصدير والنموذج
    public static void ExportXlsx(string path, string title, string[] head, List<string[]> rows, bool[] num)
    {
        using var wb = new XLWorkbook(); var ws = wb.AddWorksheet(string.Concat(title.Where(c => !"[]:*?/\\".Contains(c))).Trim() is { Length: > 0 } t ? Cut(t, 31) : "تصدير"); ws.RightToLeft = true; for (int c = 0; c < head.Length; c++) ws.Cell(1, c + 1).SetValue(head[c]);
        for (int r = 0; r < rows.Count; r++) for (int c = 0; c < head.Length; c++) { var x = ws.Cell(r + 2, c + 1); if (c < num.Length && num[c] && double.TryParse(rows[r][c], NumberStyles.Number, CultureInfo.InvariantCulture, out var v)) { x.SetValue(v); x.Style.NumberFormat.Format = "#,##0.00"; } else x.SetValue(rows[r][c]); }
        Head(ws, head.Length, "#0F766E"); ws.Columns(1, head.Length).AdjustToContents(1, Math.Min(rows.Count + 1, 300), 10, 50); wb.SaveAs(path);
    }
    static void Head(IXLWorksheet ws, int n, string color) { var h = ws.Range(1, 1, 1, n); h.Style.Font.Bold = true; h.Style.Font.FontColor = XLColor.White; h.Style.Fill.BackgroundColor = XLColor.FromHtml(color); h.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center; ws.SheetView.FreezeRows(1); }
    public static void SaveTemplate(string path, string title, string[] head, object[] example, string[] notes, Dictionary<string, string[]>? choices = null)
    {
        using var wb = new XLWorkbook(); var a = wb.AddWorksheet("البيانات"); var b = wb.AddWorksheet("مثال"); foreach (var (ws, c) in new[] { (a, "#0F766E"), (b, "#64748B") }) { ws.RightToLeft = true; for (int i = 0; i < head.Length; i++) { ws.Cell(1, i + 1).SetValue(head[i]); ws.Column(i + 1).Width = 22; } Head(ws, head.Length, c); }
        for (int i = 0; i < example.Length; i++) { var x = b.Cell(2, i + 1); if (example[i] is string s) x.SetValue(s); else x.SetValue(Convert.ToDouble(example[i])); x.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFF7D6"); }
        if (choices != null) { var l = wb.AddWorksheet("قوائم"); int k = 1; foreach (var (n, v) in choices) { l.Cell(1, k).SetValue(n); for (int j = 0; j < v.Length; j++) l.Cell(j + 2, k).SetValue(v[j]); int col = Array.IndexOf(head, n) + 1; a.Range(2, col, 5000, col).CreateDataValidation().List(l.Range(2, k, v.Length + 1, k)); k++; } l.Hide(); }
        var t = wb.AddWorksheet("تعليمات"); t.RightToLeft = true; t.Column(1).Width = 110; int r = 1; foreach (var x in new[] { $"نموذج استيراد: {title}", "", "• اكتب البيانات في شيت «البيانات» من غير ما تغيّر أسماء الأعمدة.", "• شيت «مثال» فيه سطر يوضّح شكل البيانات (مش بيترفع).", "• الأرقام تتكتب عادي: 1,250.50 أو ١٢٥٠٫٥ أو «250 ج.م».", "• الاستيراد محتاج صلاحية + باسورد المستخدم + باسورد الاستيراد، وبيتسجل باسمك ومن جهازك.", "• قبل الحفظ البرنامج هيوريك معاينة." }.Concat(notes.Select(n => "• " + n))) t.Cell(r++, 1).SetValue(x); wb.SaveAs(path);
    }
    /// <summary>المخازن الستة المرجعية لو القاعدة جديدة (db.init في بايثون) — المشتريات بتحتاج مخزن.</summary>
    public static void EnsureWarehouses()
    { using var s = new Sess(true);
      // تصدير خرج من البوابة وفاتورته البديلة فضلت مسودة (عيب 1.0.26) — بتتقفل نهائية زي أي تصدير خرج
      const string stuck = "SELECT d.id FROM deliveries d JOIN permits p ON p.id=d.permit_id JOIN invoices i ON i.id=d.invoice_id WHERE p.channel='export' AND d.exit_at IS NOT NULL AND d.status=@o AND i.status=@m"; var sl = s.All(stuck, r => r.Lng(0), ("o", "خرجت"), ("m", "مسودة")); foreach (var id in sl) { s.Exec("UPDATE invoices SET status=@n WHERE id=(SELECT invoice_id FROM deliveries WHERE id=@i)", ("n", "نهائية"), ("i", id)); s.Exec("UPDATE deliveries SET status=@d WHERE id=@i", ("d", "تمت الفوترة"), ("i", id)); } if (sl.Count > 0) { s.Commit(); return; }
      if (s.Num("SELECT COUNT(*) FROM warehouses") > 0)
      {   // مخزن التصدير (طلب المستخدم 31-12-2026): بيتضاف لوحده على القواعد القديمة
          if (s.Num("SELECT COUNT(*) FROM warehouses WHERE kind=@k", ("k", "export")) > 0) return; string nm = "مخزن التصدير";
          if (s.One("SELECT id FROM warehouses WHERE name=@n", ("n", nm)) is { } old) s.Exec("UPDATE warehouses SET kind=@k,active=1 WHERE id=@i", ("k", "export"), ("i", old)); else s.Insert("warehouses", ("name", nm), ("active", true), ("kind", "export"), ("sort", 2)); s.Commit(); return;
      }
      int i = 1; foreach (var (n, k) in new[] { ("مخزن الإنتاج التام", "finished"), ("مخزن التصدير", "export"), ("مخزن قطع الغيار", "spare"), ("مخزن الكرتون", "carton"), ("مخزن مهمات التعبئة والتغليف", "packaging"), ("مخزن المواد الخام", "raw"), ("مخزن الزيوت والشحومات", "oils") }) s.Insert("warehouses", ("name", n), ("active", true), ("kind", k), ("sort", i++)); s.Commit(); }
}
