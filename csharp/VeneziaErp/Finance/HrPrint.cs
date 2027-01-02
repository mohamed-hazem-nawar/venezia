using System.Net;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using VeneziaErp.Data;
using VeneziaErp.Logic;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace VeneziaErp;

/// <summary>مستندات الشؤون المطبوعة — القوالب نفسها متولّدة من البايثون (assets/hr/*.html) والقيم بتتحط بالترتيب.</summary>
public static class HrPrint
{
    static string E(string? s) => WebUtility.HtmlEncode(s ?? ""); static string M(double v) => Fin.M(v); static string D(DateOnly? d) => d?.ToString("dd/MM/yyyy") ?? "";
    public static string Co() => Fin.Setting("company_name_ar") is { Length: > 0 } c ? c : "شركة سيراميكا فينيسيا (ش.م.م)";
    static string Tpl(string name, params string[] v)
    {
        using var r = new StreamReader(typeof(HrPrint).Assembly.GetManifestResourceStream($"hr.{name}.html") ?? throw new FinError("قالب المستند ناقص: " + name), Encoding.UTF8); string t = r.ReadToEnd(); var b = new StringBuilder(); int i = 0;
        while (true) { int a = t.IndexOf('«', i); if (a < 0) { b.Append(t, i, t.Length - i); return b.ToString(); } int z = t.IndexOf('»', a); b.Append(t, i, a - i).Append(v[int.Parse(t.AsSpan(a + 1, z - a - 1))]); i = z + 1; }
    }
    const string Bar = "<meta charset='utf-8'><style>@media print{.nb{display:none}}@page{size:A4;margin:10mm}body{max-width:200mm;margin:0 auto !important}*{-webkit-print-color-adjust:exact;print-color-adjust:exact}</style><div class='nb' style='margin:8px'><button onclick='print()' style='padding:9px 20px;font:bold 11pt Tahoma'>🖨 طباعة / PDF</button></div>";
    static string Save(string title, string html)
    {
        int b = html.IndexOf("<body", StringComparison.Ordinal), e = b < 0 ? -1 : html.IndexOf('>', b); html = e < 0 ? $"<!doctype html><html dir='rtl' lang='ar'><head><meta charset='utf-8'><title>{E(title)}</title></head><body>{Bar}{html}</body></html>" : "<!doctype html>" + html[..(e + 1)] + Bar + html[(e + 1)..];
        string dir = Path.Combine(Path.GetTempPath(), "venezia_print"); Directory.CreateDirectory(dir); string p = Path.Combine(dir, string.Concat(title.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is ' ' or '/' ? '_' : c)) + ".html"); File.WriteAllText(p, html, new UTF8Encoding(true)); return p;
    }
    public static byte[] Qr(string t) { using var g = new QRCoder.QRCodeGenerator(); using var d = g.CreateQrCode(t == "" ? " " : t, QRCoder.QRCodeGenerator.ECCLevel.M); return new QRCoder.PngByteQRCode(d).GetGraphic(8); }
    static string QrUri(string t) => "data:image/png;base64," + Convert.ToBase64String(Qr(t));

    public static string Payslip(long id)
    {
        var (e, v, inc) = Fin.Hd.IncomeOne(id); double V(string k) => v.GetValueOrDefault(k); string R(double x, string l) => $"<tr><td>{E(l)}</td><td class='n'>{M(x)}</td></tr>"; double ded = V("deductions"), tax = ded - V("ins_emp") - V("zamala") - V("prev_period");
        string Sh(string p) => string.Concat(new[] { "الأولى", "الثانية", "الثالثة" }.Select((n, i) => $"<tr><td>{n}</td><td class='n'>{M(V($"{p}v{i + 1}"))}</td><td class='n'>{M(V($"{p}t{i + 1}"))}</td><td class='n'>{M(V($"{p}n{i + 1}"))}</td></tr>"));
        return Save($"إيصال مفردات الدخل {e.S("code")}", Tpl("payslip", E(e.S("code")), E(e.S("name")), E(e.S("form_emp")), E(e.S("job")), D(e.Dt("hire_date")), E(e.S("national_id")), E(e.S("insurance_no")), E(Mob(e)), E(e.S("marital")), R(V("ins_emp"), "تأمينات") + R(tax, "ضرائب") + R(V("zamala"), "زمالة") + R(V("prev_period"), "مدة سابقة"), M(ded),
            string.Concat(inc.Select(x => R(V(x.Key), x.Key == "other_rcpt" ? "إيصالات خارجية" : x.Label))), M(V("gross")), M(V("ex_shamel")), Sh("ex_"), M(V("tk_shamel")), Sh("tk_"), M(V("net")), Tafqeet.Of(V("net"), "EGP")));
    }
    static string Mob(Row e) => e.S("mobile") != "" ? e.S("mobile") : e.S("phone");
    /// <summary>أرقام الشهادة الحكومية: الإجمالي / الضريبة الفعلية / الصافي.</summary>
    public static (double Gross, double Tax, double Net) GovSums(Dictionary<string, double> v) { double V(string k) => v.GetValueOrDefault(k); double g = V("shamel") + V("adaa") + V("tamayoz") + V("arbah"), t = V("gov_tax"); return (g, t, g - V("ins_emp") - t - V("zamala") - V("prev_period")); }
    public static string Gov(long id, string dest, string addr)
    {
        var (e, v0, _) = Fin.Hd.IncomeOne(id); var v = Fin.Hd.GovVals(v0); double V(string k) => v.GetValueOrDefault(k); var (g, tax, net) = GovSums(v); var (_, sex, age) = Fin.Hd.Nid(e.S("national_id"));
        string R(string l, double x, bool b = false) { string st = b ? "font-weight:bold;background:#FBF6EC" : ""; return $"<tr><td style='border:1px solid #D7C7CC;padding:5px 10px;text-align:right;{st}'>{l}</td><td style='border:1px solid #D7C7CC;padding:5px 10px;text-align:center;width:36%;{st}'>{M(x)}</td></tr>"; }
        return Save($"شهادة مرتب {e.S("code")}", Tpl("gov", E(e.S("code")), E(e.S("name")), "مدينة 6 أكتوبر - المنطقة الصناعية الرابعة - قطعة 69-70", "10066", "200315234", E(e.S("insurance_job") != "" ? e.S("insurance_job") : e.S("job")), E(e.S("form_emp")), E(e.S("insurance_no")), E(e.S("national_id")), D(e.Dt("hire_date")), E(Mob(e)), sex == "أنثى" ? "👩" : "👨", sex, age?.ToString() ?? "",
            R("الشامل", V("shamel")), R("الأداء + بدلات", V("adaa") + V("tamayoz")), R("حافز + انتظام + أرباح", V("arbah")), R("إجمالي الدخل", g, true), "<tr><td colspan='2' style='background:#C79A3A;color:#fff;font-weight:bold;text-align:center;padding:5px'>يخصم منه</td></tr>", R("حصة تأمين العامل", V("ins_emp")), R("ضرائب مستحقة", tax), R("صندوق زمالة", V("zamala")), R("مدة سابقة", V("prev_period")), R("صافي الأجر المنصرف", net, true),
            Tafqeet.Of(net, "EGP"), E(addr == "" ? e.S("address") : addr), E(dest == "" ? "—" : dest), Fin.Today.ToString("yyyy / MM / dd")));
    }
    public static readonly string[] Signers = { "رئيس مجلس الإدارة — مهندس / فاروق مصطفى محمد", "المدير العام وعضو مجلس الإدارة المنتدب — الأستاذ / ياسر فاروق مصطفى محمد" };
    public const string BankName = "بنك مصر ــ المنطقة الصناعية الرابعة", FromAcc = "1870001000003426", ToAcc = "1400290000000026", CoCode = "007";
    public static string Bank(double amount, string purpose, string bank, string from, string to, string code, string signer) { if (amount <= 0) throw new FinError("اكتب المبلغ."); var s = signer.Split(" — ", 2); return Save("جواب البنك", Tpl("bank", E(bank), M(amount), Tafqeet.Of(amount, "EGP"), E(from), E(code), E(to), E(purpose == "" ? "—" : purpose), Fin.Today.ToString("yyyy / MM / dd"), E(s[0]), E(s.Length > 1 ? s[1] : ""))); }
    public static string Receipt(long id) { var r = Fin.Hd.Receipt(id); return Save($"إيصال خزنة {id}", Tpl("receipt", id.ToString(), r.L("seq").ToString(), r["date"] is DateTime t ? t.ToString("dd/MM/yyyy") : "", M(r.D("amount")), Tafqeet.Of(r.D("amount"), "EGP"), E(r.S("reason") == "" ? "................" : r.S("reason")), E(r.S("name")), E(r.S("dept")), E(r.S("code")), E(r.S("note") == "" ? "حسب المرفق" : r.S("note")))); }
    static Row Emp(long id) => Fin.Hd.Get(id) ?? throw new FinError("الموظف مش موجود");
    public static string Warning(long eid, string kind, string reason, DateOnly d, string pen) { var e = Emp(eid); string q = kind switch { "إنذار أول" => " (الأول)", "إنذار ثانٍ" => " (الثاني)", "إنذار ثالث" => " (الثالث)", "إنذار نهائي" => " (النهائي)", _ => "" }; return Save("خطاب إنذار", Tpl("warning", E(Co()), E(kind), q, D(d), E(e.S("name")), E(e.S("code")), E(e.S("form_emp")), E(e.S("job")), E(e.S("national_id")), E(reason), pen == "" ? "" : $"<p><b>الجزاء المقرّر:</b> {E(pen)}</p>")); }
    public static string Ack(long eid) { var e = Emp(eid); return Save("إقرار استنفاد الرصيد", Tpl("ack", E(Co()), D(Fin.Today), E(e.S("name")), E(e.S("code")), E(e.S("form_emp")))); }
    static string CertBody(Row e, string kind, string to)
    {
        string O(string s) => E(s == "" ? "—" : s); string name = E(e.S("name")), job = O(e.S("insurance_job") != "" ? e.S("insurance_job") : e.S("job")), hire = O(D(e.Dt("hire_date"))), nid = O(e.S("national_id")), ins = O(e.S("insurance_no")), jh = E(to == "" ? "لمن يهمه الأمر" : to); double? sv = Fin.Hd.Service(e.Dt("hire_date")); string svc = sv is { } x and not 0 ? x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " سنة" : "—";
        if (kind == "شهادة خبرة") return $"تشهد إدارة الشؤون الإدارية والموارد البشرية بأن السيد / <b>{name}</b> يعمل لدينا منذ <b>{hire}</b> ويشغل وظيفة <b>{job}</b>، وقد أمضى في خدمة الشركة مدة قدرها <b>{svc}</b> حتى تاريخه، وكان خلالها حسن السير والسلوك. وقد أُعطيت له هذه الشهادة بناءً على طلبه لتقديمها إلى <b>{jh}</b> دون أدنى مسؤولية على الشركة.";
        if (kind == "إفادة تأمينية") return $"تفيد إدارة الشؤون الإدارية والموارد البشرية بأن السيد / <b>{name}</b> الرقم القومي <b>{nid}</b> والرقم التأميني <b>{ins}</b>، مؤمَّن عليه لدى الشركة اعتبارًا من تاريخ تعيينه <b>{hire}</b> وما زال مستمرًا في عمله حتى تاريخه. وقد أُعطيت له هذه الإفادة بناءً على طلبه لتقديمها إلى <b>{jh}</b>.";
        string st = e.S("status") switch { "suspended_temp" => "موقوف مؤقتًا", "suspended_final" => "انتهت خدمته", _ => "على رأس العمل" }; return $"بيان بحالة السيد / <b>{name}</b> الوظيفية لدى الشركة كالتالي:<ul style='line-height:2'><li>الكود الوظيفي: <b>{E(e.S("code"))}</b></li><li>الوظيفة التأمينية: <b>{job}</b></li><li>تاريخ التعيين: <b>{hire}</b></li><li>مدة الخدمة: <b>{svc}</b></li><li>الحالة الوظيفية: <b>{st}</b></li><li>الرقم القومي: <b>{nid}</b> — الرقم التأميني: <b>{ins}</b></li></ul>وقد أُعطي هذا البيان بناءً على طلبه لتقديمه إلى <b>{jh}</b>.";
    }
    /// <summary>صحيفة إجازات الموظف A4 للتوقيع: البيانات والرصيد والأيام وملخص السنوات — بتتطبع حتى لو مفيش إجازات.</summary>
    public static string LeaveSheet(long eid, int y1, int y, bool all, string note = "")
    {
        if (y1 > y) (y1, y) = (y, y1); var x = Fin.Hd.LeaveSheet(eid, y1, y, all) ?? throw new FinError("الموظف مش موجود"); var e = (Row)x["emp"]!; var rows = (List<Row>)x["rows"]!; var ys = (List<Row>)x["years"]!; string N(double v) => v.ToString("0.##"); string Td(params string[] c) => "<tr>" + string.Concat(c.Select(z => $"<td>{z}</td>")) + "</tr>"; string Th(params string[] c) => "<tr>" + string.Concat(c.Select(z => $"<th>{z}</th>")) + "</tr>"; string span = y1 == y ? $"سنة {y}" : $"من سنة {y1} إلى سنة {y}";
        string Yt(string t, string o, string k, string tot, string u, string l, string n) => $"<h4>{t}</h4><table>" + Th("السنة", "رصيد السنة", "مرحّل من اللي قبلها", "الإجمالي", "استنفذ", "الباقي", "رحّل للسنة الجديدة") + string.Concat(ys.Select(r => Td($"<b>{r.L("year")}</b>", N(r.D(o)), N(r.D(k)), N(r.D(tot)), N(r.D(u)), $"<b>{N(r.D(l))}</b>", r[n] == null ? "—" : N(r.D(n))))) + "</table>"; if (ys.Count == 0) ys = Enumerable.Range(y1, y - y1 + 1).Select(z => new Row { ["year"] = (long)z, ["na"] = null, ["nc"] = null }).ToList();
        return Save($"صحيفة إجازات {e.S("code")} {y1}-{y}", $"<style>body{{font-family:'Segoe UI',Tahoma;font-size:11.5pt;color:#111}}table{{width:100%;border-collapse:collapse;margin:8px 0}}th,td{{border:1px solid #94A3B8;padding:5px 7px;text-align:center}}th{{background:#E8EEF4}}tr{{page-break-inside:avoid}}h2{{text-align:center;color:#0E7490;margin:10px 0}}h4{{margin:14px 0 2px}}.sg td{{border:0;padding-top:30px}}</style>"
            + $"<div style='text-align:center'><b style='font-size:15pt'>{E(Co())}</b><br>إدارة الشؤون الإدارية والموارد البشرية</div><h2>{(note == "" ? "صحيفة إجازات الموظف" : "إقرار مطابقة رصيد الإجازات")} — {span}</h2>"
            + "<table>" + Th("الكود", "اسم الموظف", "القسم", "القسم الفرعي", "تاريخ التعيين") + Td(E(e.S("code")), E(e.S("name")), E(e.S("form_emp")), E(e.S("sub_form_emp")), D(e.Dt("hire_date"))) + "</table>"
            + "<h4>إجمالي الرصيد (سنوي + عارضة)</h4><table>" + Th("السنة", "رصيد السنة", "منهم سنوي", "منهم عارضة", "مرحّل من اللي قبلها", "استنفذ", "إجمالي الباقي") + string.Concat(ys.Select(r => Td($"<b>{r.L("year")}</b>", $"<b>{N(r.D("ot"))}</b>", N(r.D("oa")), N(r.D("oc")), N(r.D("ka") + r.D("kc")), N(r.D("au") + r.D("cu")), $"<b>{N(r.D("lt"))}</b>"))) + "</table>" + Yt("السنوي (من غير العارضة)", "oa", "ka", "at", "au", "al", "na") + Yt("العارضة", "oc", "kc", "ct", "cu", "cl", "nc")
            + (note != "" ? "" : "<h4>الأيام المسجّلة</h4><table>" + Th("م", "التاريخ", "اليوم", "نوع الإجازة", "الوردية", "المسجّل") + (rows.Count == 0 ? $"<tr><td colspan='6'>مفيش إجازات مسجّلة بالتاريخ {span}</td></tr>" : string.Concat(rows.Select(r => Td(r.L("i").ToString(), D(r.Dt("date")), E(r.S("day")), E(r.S("type")), E(r.S("shift")), E(r.S("by")))))) + "</table>")
            + $"<p>أقر أنا الموظف / <b>{E(e.S("name"))}</b> بأن رصيد إجازاتي {span} الموضّح أعلاه (المستحق والمستنفذ والباقي والمرحّل) صحيح ومطابق.</p>{(note == "" ? "" : $"<p>ملاحظة: {E(note)}</p>")}<table class='sg'><tr><td>توقيع الموظف<br><br>....................</td><td>مسؤول الإجازات<br><br>....................</td><td>مدير الشؤون الإدارية<br><br>....................</td></tr></table><p style='text-align:left;color:#555'>تاريخ الطباعة: " + D(Fin.Today) + "</p>");
    }
    public static string Cert(long eid, string kind, string to, DateOnly d) => Save(kind, Tpl("cert", E(Co()), E(kind), D(d), CertBody(Emp(eid), kind, to)));
    public static void CertWord(string path, long eid, string kind, string to)
    {
        using var doc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document); var body = new W.Body(); doc.AddMainDocumentPart().Document = new W.Document(body);
        void P(string t, W.JustificationValues al, int size, bool bold) { var rp = new W.RunProperties(); if (bold) { rp.Append(new W.Bold(), new W.BoldComplexScript()); } rp.Append(new W.FontSize { Val = (size * 2).ToString() }, new W.FontSizeComplexScript { Val = (size * 2).ToString() }, new W.RightToLeftText()); body.Append(new W.Paragraph(new W.ParagraphProperties(new W.BiDi(), new W.Justification { Val = al }), new W.Run(rp, new W.Text(t) { Space = SpaceProcessingModeValues.Preserve }))); }
        P(Co(), W.JustificationValues.Center, 18, true); P("إدارة الشؤون الإدارية والموارد البشرية", W.JustificationValues.Center, 11, false); P(kind, W.JustificationValues.Center, 15, true); P("التاريخ: " + D(Fin.Today), W.JustificationValues.End, 11, false);
        string b = WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(CertBody(Emp(eid), kind, to).Replace("</li>", "\n").Replace("<li>", "• ").Replace("<ul", "\n<ul"), "<[^>]+>", "")); foreach (var l in b.Split('\n').Where(x => x.Trim() != "")) P(l.Trim(), W.JustificationValues.Start, 13, false); P("", W.JustificationValues.Start, 13, false); P("مدير الشؤون الإدارية              يعتمد ،، الإدارة              خاتم الشركة", W.JustificationValues.Center, 11, false); doc.MainDocumentPart!.Document.Save();
    }
    public static string Badge(long eid) { var e = Emp(eid); return Save("كارت موظف", $"<div style='padding:30px;display:flex;justify-content:center'>{Tpl("badge", E(Co()), E(e.S("name")), E(e.S("code")), E(e.S("sub_form_emp")), E(e.S("job")), $"<img src='{QrUri(e.S("card_code") != "" ? e.S("card_code") : e.S("code"))}' width='130' height='130'>")}</div>"); }
    /// <summary>أغلفة البريد: المحدَّد بس (أو الكل)، 3 في الصفحة، وكل QR مكتوب تحته بتاع إيه.</summary>
    public static string Covers(List<Row>? pick = null)
    {
        var l = pick is { Count: > 0 } ? pick : Fin.Hd.Letters(); if (l.Count == 0) throw new FinError("مفيش خطابات."); string Q(string t, string n) => t == "" ? "" : $"<td style='text-align:center;border:none'><img src='{QrUri(t)}' width='90'/><br><span style='font-size:9pt;color:#555'>{n}</span></td>"; string L(string k, string v) => v.Trim() == "" ? "" : $"<div style='margin:5px 0;font-size:14pt'><span style='color:#555'>{k}:</span> <b>{E(v)}</b></div>";
        return Save("أغلفة البريد", string.Concat(l.Select((r, i) => $"<div style='border:2px solid #7A1026;border-radius:8px;padding:16px;margin:0 0 18px 0;page-break-inside:avoid;{(i > 0 && i % 3 == 0 ? "page-break-before:always;" : "")}'><div style='font-size:20pt'><span style='font-size:13pt;color:#555'>إلى السيد / </span><b>{E(r.S("to"))}</b></div>{L("المحافظة", r.S("gov") + (r.S("gov_no") != "" ? $" ({r.S("gov_no")})" : ""))}{L("العنوان", r.S("address"))}{L("تليفون", r.S("phone"))}<table style='width:100%;border:none;margin-top:8px'><tr>{Q(r.S("to"), "الاسم")}{Q(r.S("gov_no") != "" ? r.S("gov_no") : r.S("gov"), "المحافظة")}{Q(r.S("address"), "العنوان")}{Q(r.S("phone"), "التليفون")}</tr></table></div>")));
    }
}
