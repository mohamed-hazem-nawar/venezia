using VeneziaErp.Data;
using System.Text;

namespace VeneziaErp;

/// <summary>
/// طباعة المستندات — نقل cycle_widgets.document_html + print_permit + print_delivery من البايثون:
/// بتبني نفس مستند الـ HTML (RTL، ترويسة الشركة + الرقم الضريبي، جدول غامق، إجماليات، توقيعات)
/// وبتحفظه ملف HTML جاهز للطباعة/الـ PDF من المتصفح.
/// </summary>
public static class Print
{
    static string E(object? v) => System.Net.WebUtility.HtmlEncode(v?.ToString() ?? "");
    static string F(double x, int d = 2) => x.ToString("N" + d);

    // نفس M/Q في print_invoice.py: M = مبلغ خانتين بفواصل، Q = كمية (بدون أصفار زايدة)
    static string M(double x) => x.ToString("N2");
    static string Q(double x)
    {
        if (x % 1 != 0) { string s = x.ToString("N2").TrimEnd('0'); return s.EndsWith(".") ? s[..^1] : s; }
        return ((long)x).ToString("N0");
    }
    // تنسيق الرقم الضريبي ###-###-### مع علامات LTR (زي _fmt_tax)
    static string FmtTax(string? t)
    {
        string digits = new string((t ?? "").Where(char.IsDigit).ToArray());
        const string L = "\u200E";
        return digits.Length == 9 ? $"{L}{digits[..3]}{L}-{L}{digits[3..6]}{L}-{L}{digits[6..]}{L}" : digits;
    }

    static string Setting(string key, string def)
    {
        try
        {
            using var c = Data.Db.Open(); using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT value FROM settings WHERE key=@k";
            var p = cmd.CreateParameter(); p.ParameterName = "@k"; p.Value = key; cmd.Parameters.Add(p);
            var v = cmd.ExecuteScalar() as string;
            return string.IsNullOrEmpty(v) ? def : v;
        }
        catch { return def; }
    }

    /// <summary>
    /// نفس document_html: مستند RTL بترويسة الشركة والرقم الضريبي، العنوان والرقم،
    /// جدول الميتا، جدول البيانات (رأس غامق)، الإجماليات، ملاحظة، وخانات التوقيع.
    /// </summary>
    public static string DocumentHtml(string title, string number, (string, string)[] meta, string[] head,
        IEnumerable<string[]> rows, (string, string)[] totals, string[] signatures, string note = "")
    {
        string company = Setting("company_name_ar", "سيراميكا فينيسيا");
        string tax = Setting("tax_id", "");
        var mt = new StringBuilder();
        foreach (var (a, b) in meta) mt.Append($"<tr><td style='color:#555;width:28%'>{E(a)}</td><td><b>{E(b)}</b></td></tr>");
        var th = new StringBuilder();
        foreach (var h in head) th.Append($"<th>{E(h)}</th>");
        var tr = new StringBuilder();
        foreach (var r in rows) { tr.Append("<tr>"); foreach (var v in r) tr.Append($"<td align='center'>{E(v)}</td>"); tr.Append("</tr>"); }
        var tt = new StringBuilder();
        foreach (var (a, b) in totals) tt.Append($"<tr><td>{E(a)}</td><td align='left'><b>{E(b)}</b></td></tr>");
        var sg = new StringBuilder();
        foreach (var s in signatures) sg.Append($"<td align='center' style='padding-top:36px'>{E(s)}<br>.........................</td>");
        string printed = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        string noteHtml = string.IsNullOrEmpty(note) ? "" : $"<p style='color:#555'>{E(note)}</p>";
        return $@"<html dir=""rtl""><head><meta charset=""utf-8""></head><body style=""font-family:'Segoe UI',Tahoma;font-size:10pt"">
<table width=""100%""><tr><td><b style=""font-size:15pt"">{E(company)}</b><br><span style=""color:#555"">رقم التسجيل الضريبي: {E(tax)}</span></td>
<td align=""left""><b style=""font-size:17pt;color:#0F766E"">{E(title)}</b><br><b style=""font-size:13pt"">{E(number)}</b><br>
<span style=""color:#555"">طُبع {printed}</span></td></tr></table><hr>
<table width=""100%"" cellpadding=""3"">{mt}</table><br>
<table width=""100%"" cellspacing=""0"" cellpadding=""5"" border=""1"" style=""border-collapse:collapse;border-color:#999"">
<thead><tr style=""background:#0B1B2B;color:white"">{th}</tr></thead><tbody>{tr}</tbody></table><br>
<table width=""45%"" cellpadding=""4"" border=""0"">{tt}</table>
{noteHtml}
<br><table width=""100%""><tr>{sg}</tr></table></body></html>";
    }

    /// <summary>طباعة دليل أصناف المبيعات (print_view): نفس أعمدة الجدول الظاهر، RTL.</summary>
    public static string ItemsList(List<string[]> rows)
    {
        string[] head = { "الكود", "الاسم", "المقاس", "النوع", "الفرز", "اللون", "م²/كرتونة", "سعر المتر", "مواصفات التسعير", "GS1", "الحالة", "الرصيد (كرتونة)" };
        string html = DocumentHtml("دليل أصناف المبيعات", $"عدد الأصناف: {rows.Count}",
            Array.Empty<(string, string)>(), head, rows, Array.Empty<(string, string)>(), Array.Empty<string>());
        return Save("دليل أصناف المبيعات", html);
    }

    static string Save(string title, string html)
    {
        string dir = Path.Combine(Path.GetTempPath(), "venezia_print");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, title.Replace(" ", "_").Replace("/", "-") + ".html");
        File.WriteAllText(path, html, new UTF8Encoding(true));
        return path;
    }

    /// <summary>طباعة تصريح بيع (print_permit) — نفس الأعمدة والميتا والإجماليات.</summary>
    public static string Permit(long permitId)
    {
        using var c = Data.Db.Open();
        string number = "", custName = "", gov = "", tax = "", date = "", payment = "", status = "", createdBy = "", approved = "", notes = "";
        double boxes = 0, meters = 0, subtotal = 0, discount = 0, vat = 0, total = 0;
        using (var g = c.CreateCommand())
        {
            g.CommandText = @"SELECT p.number,COALESCE(cu.name,''),COALESCE(cu.governorate,''),COALESCE(cu.tax_id,''),p.date,
                COALESCE(p.payment,''),p.status,COALESCE(p.created_by,''),COALESCE(p.approved_by,''),COALESCE(p.approved_at,''),
                COALESCE(p.notes,''),p.boxes,p.meters,p.subtotal,p.discount,p.vat,p.total
                FROM permits p LEFT JOIN customers cu ON cu.id=p.customer_id WHERE p.id=@id";
            var pr = g.CreateParameter(); pr.ParameterName = "@id"; pr.Value = permitId; g.Parameters.Add(pr);
            using var r = g.ExecuteReader(); if (!r.Read()) throw new Exception("التصريح مش موجود");
            number = r.Str(0); custName = r.Str(1); gov = r.Str(2); tax = r.Str(3); date = r.Str(4);
            payment = r.Str(5); status = r.Str(6); createdBy = r.Str(7);
            string apBy = r.Str(8), apAt = r.Str(9); approved = string.IsNullOrEmpty(apAt) ? "—" : $"{apBy}  {apAt}";
            notes = r.Str(10); boxes = r.Dbl(11); meters = r.Dbl(12);
            subtotal = r.Dbl(13); discount = r.Dbl(14); vat = r.Dbl(15); total = r.Dbl(16);
        }
        var rows = new List<string[]>();
        using (var g = c.CreateCommand())
        {
            g.CommandText = @"SELECT line_no,code,description,size,sorting,tone,m_per_box,boxes,qty,unit_price,discount_pct,total
                FROM permit_lines WHERE permit_id=@id ORDER BY line_no";
            var pr = g.CreateParameter(); pr.ParameterName = "@id"; pr.Value = permitId; g.Parameters.Add(pr);
            using var r = g.ExecuteReader();
            while (r.Read())
                rows.Add(new[] { r.Int(0).ToString(), r.Str(1), r.IsDBNull(2) ? "" : r.Str(2),
                    r.IsDBNull(3)?"":r.Str(3), r.IsDBNull(4)?"":r.Str(4), r.IsDBNull(5)?"":r.Str(5),
                    F(r.Dbl(6),3), F(r.Dbl(7),3), F(r.Dbl(8)), F(r.Dbl(9)), F(r.Dbl(10),3), F(r.Dbl(11)) });
        }
        var meta = new[] { ("العميل / الوكيل", custName), ("المحافظة", gov), ("الرقم الضريبي", tax), ("التاريخ", date),
            ("الدفع", payment), ("الحالة", status), ("أنشأه", createdBy), ("الاعتماد", approved), ("ملاحظات", notes) };
        var tots = new[] { ("إجمالي الكراتين", F(boxes, 3)), ("إجمالي الأمتار", F(meters)),
            ("قبل الضريبة", F(subtotal - discount)), ("الضريبة", F(vat)), ("الإجمالي", F(total) + " ج.م") };
        string html = DocumentHtml("تصريح بيع", number, meta,
            new[] { "م", "الكود", "الصنف", "المقاس", "الفرز", "التون", "م/كرتونة", "كراتين", "م2", "السعر", "خصم%", "الإجمالي" },
            rows, tots, new[] { "المبيعات", "الحسابات", "مدير المبيعات" });
        return Save($"تصريح {number}", html);
    }

    /// <summary>طباعة إذن تسليم (print_delivery) — نفس الأعمدة والميتا.</summary>
    public static string Delivery(long deliveryId)
    {
        using var c = Data.Db.Open();
        string number = "", cp = "", date = "", car = "", driver = "", phone = "", status = "", notes = "";
        double boxes = 0, meters = 0, subtotal = 0, discount = 0, vat = 0, total = 0;
        using (var g = c.CreateCommand())
        {
            g.CommandText = @"SELECT number,COALESCE(cp_number,''),date,COALESCE(car,''),COALESCE(driver,''),COALESCE(driver_phone,''),
                status,COALESCE(notes,''),boxes,meters,subtotal,discount,vat,total FROM deliveries WHERE id=@id";
            var pr = g.CreateParameter(); pr.ParameterName = "@id"; pr.Value = deliveryId; g.Parameters.Add(pr);
            using var r = g.ExecuteReader(); if (!r.Read()) throw new Exception("الإذن مش موجود");
            number = r.Str(0); cp = r.Str(1); date = r.Str(2); car = r.Str(3); driver = r.Str(4);
            phone = r.Str(5); status = r.Str(6); notes = r.Str(7);
            boxes = r.Dbl(8); meters = r.Dbl(9); subtotal = r.Dbl(10); discount = r.Dbl(11); vat = r.Dbl(12); total = r.Dbl(13);
        }
        var rows = new List<string[]>();
        using (var g = c.CreateCommand())
        {
            g.CommandText = @"SELECT line_no,code,description,size,sorting,color,tone,m_per_box,boxes,qty,unit_price,total
                FROM delivery_lines WHERE delivery_id=@id ORDER BY line_no";
            var pr = g.CreateParameter(); pr.ParameterName = "@id"; pr.Value = deliveryId; g.Parameters.Add(pr);
            using var r = g.ExecuteReader();
            while (r.Read())
                rows.Add(new[] { r.Int(0).ToString(), r.Str(1), r.IsDBNull(2)?"":r.Str(2),
                    r.IsDBNull(3)?"":r.Str(3), r.IsDBNull(4)?"":r.Str(4),
                    (r.IsDBNull(5)?"":r.Str(5)) + " / " + (r.IsDBNull(6)?"":r.Str(6)),
                    F(r.Dbl(7),3), F(r.Dbl(8),3), F(r.Dbl(9)), F(r.Dbl(10)), F(r.Dbl(11)) });
        }
        var meta = new[] { ("إذن المخزن", cp), ("التاريخ", date), ("العربية", car),
            ("السائق", $"{driver}  {phone}".Trim()), ("الحالة", status), ("ملاحظات", notes) };
        var tots = new[] { ("إجمالي الكراتين", F(boxes, 3)), ("إجمالي الأمتار", F(meters)) };
        string html = DocumentHtml("إذن تسليم مبيعات", number, meta,
            new[] { "م", "الكود", "الصنف", "المقاس", "الفرز", "اللون / التون", "م/كرتونة", "الكراتين", "الأمتار م2", "السعر", "الإجمالي" },
            rows, tots, new[] { "أمين المخزن", "السائق", "المستلم", "الأمن" });
        return Save($"إذن تسليم {number}", html);
    }

    sealed class InvLine { public int No; public string Code = "", Gs1 = "", Desc = "", Size = "", Sorting = "", Color = "", Tone = ""; public double Boxes, Qty, Price, Disc, Net, Total; }

    /// <summary>
    /// طباعة فاتورة — نقل print_invoice.invoice_html (المحلي): شكل فاتورة الشركة الرسمي:
    /// اسم الشركة في النص باللوجو، بيانات الضريبة يمين، التاريخ شمال، جدول الأصناف (GS1 ككود رئيسي)،
    /// الإجماليات (قيمة مضافة 14%)، التفقيط، والتوقيعات (المبيعات/المراجعة/المستلم).
    /// </summary>
    public static string Invoice(long invoiceId)
    {
        using var c = Data.Db.Open();
        string number = "", custName = "", custAddr = "", gov = "", tax = "", date = "", payment = "", status = "", notes = "", channel = "", currency = "EGP", kind = "sale";
        string deNumber = "", cpNumber = "", refInvNumber = "";
        double subtotal = 0, discount = 0, vat = 0, total = 0, rate = 1;
        long deliveryId = 0;
        using (var g = c.CreateCommand())
        {
            g.CommandText = @"SELECT i.number,COALESCE(cu.name,''),COALESCE(cu.address,''),COALESCE(cu.governorate,''),COALESCE(cu.tax_id,''),
                i.date,COALESCE(i.payment,'آجل'),i.status,COALESCE(i.notes,''),COALESCE(i.channel,'local'),COALESCE(i.currency,'EGP'),
                COALESCE(i.rate,1),COALESCE(i.kind,'sale'),COALESCE(i.delivery_id,0),i.subtotal,i.discount,i.vat,i.total,
                COALESCE((SELECT number FROM invoices ri WHERE ri.id=i.ref_invoice_id),'')
                FROM invoices i LEFT JOIN customers cu ON cu.id=i.customer_id WHERE i.id=@id";
            var pr = g.CreateParameter(); pr.ParameterName = "@id"; pr.Value = invoiceId; g.Parameters.Add(pr);
            using var r = g.ExecuteReader(); if (!r.Read()) throw new Exception("الفاتورة مش موجودة");
            number = r.Str(0); custName = r.Str(1); custAddr = r.Str(2); gov = r.Str(3); tax = r.Str(4);
            date = r.Str(5); payment = r.Str(6); status = r.Str(7); notes = r.Str(8); channel = r.Str(9);
            currency = r.Str(10); rate = r.Dbl(11); kind = r.Str(12); deliveryId = r.Lng(13);
            subtotal = r.Dbl(14); discount = r.Dbl(15); vat = r.Dbl(16); total = r.Dbl(17); refInvNumber = r.Str(18);
        }
        if (deliveryId != 0)
            using (var g = c.CreateCommand())
            {
                g.CommandText = "SELECT number,COALESCE(cp_number,'') FROM deliveries WHERE id=@id";
                var pr = g.CreateParameter(); pr.ParameterName = "@id"; pr.Value = deliveryId; g.Parameters.Add(pr);
                using var r = g.ExecuteReader(); if (r.Read()) { deNumber = r.Str(0); cpNumber = r.Str(1); }
            }
        var lines = new List<InvLine>();
        using (var g = c.CreateCommand())
        {
            g.CommandText = @"SELECT line_no,code,gs1,description,size,sorting,color,tone,boxes,qty,unit_price,discount_pct,net,total
                FROM invoice_lines WHERE invoice_id=@id ORDER BY line_no";
            var pr = g.CreateParameter(); pr.ParameterName = "@id"; pr.Value = invoiceId; g.Parameters.Add(pr);
            using var r = g.ExecuteReader();
            string S(int i) => r.IsDBNull(i) ? "" : r.Str(i);
            while (r.Read())
                lines.Add(new InvLine { No = r.Int(0), Code = S(1), Gs1 = S(2), Desc = S(3), Size = S(4), Sorting = S(5),
                    Color = S(6), Tone = S(7), Boxes = r.Dbl(8), Qty = r.Dbl(9), Price = r.Dbl(10),
                    Disc = r.Dbl(11), Net = r.Dbl(12), Total = r.Dbl(13) });
        }

        bool export = currency == "USD";
        string cur = export ? "$" : "ج.م";
        string RED = "#B91C1C", NAVY = "#0B1B2B", GREY = "#475569", TEAL = "#0F766E";
        string nameAr = Setting("company_name_ar", "شركة سيراميكا فينيسيا (ش.م.م)");
        if (!nameAr.Contains("شركة")) nameAr = "شركة " + nameAr;
        if (!nameAr.Contains("ش.م.م")) nameAr += " (ش.م.م)";
        string nameArShort = Setting("company_name_ar", "سيراميكا فينيسيا").Replace("شركة ", "").Replace(" (ش.م.م)", "");
        string nameEn = Setting("company_name_en", "Ceramica Venezia");

        string title = kind == "return" ? "إشعار خصم (مرتجع مبيعات)" : export ? "فاتورة تصدير" : $"فاتورة مبيعات {E(payment)}";
        string titleEn = export ? "Export Invoice" : kind == "return" ? "Credit Note" : "Tax Invoice";
        bool hasDisc = lines.Any(l => l.Disc != 0) && !export;

        // صفوف الجدول
        var rowsSb = new StringBuilder();
        double boxes = 0, meters = 0;
        for (int k = 0; k < lines.Count; k++)
        {
            var l = lines[k];
            string bg = k % 2 != 0 ? "#F8FAFC" : "#FFFFFF";
            boxes += l.Boxes; meters += l.Qty;
            string code = E(l.Gs1.Length > 0 ? l.Gs1 : l.Code);
            string sub = (l.Gs1.Length > 0 && l.Code.Length > 0 && l.Gs1 != l.Code) ? $"<br><span style='color:#94A3B8;font-size:6.5pt'>{E(l.Code)}</span>" : "";
            string toneSub = l.Tone.Length > 0 ? $"<br><span style='color:#64748B;font-size:6.5pt'>تون {E(l.Tone)}</span>" : "";
            var cells = new List<string>
            {
                $"<td align='center' style='white-space:nowrap'>{code}{sub}</td>",
                $"<td>{E(l.Desc)}{toneSub}</td>",
                $"<td align='center' style='white-space:nowrap'>{E(l.Size)}</td>",
                $"<td align='center'>{E(l.Sorting)}</td>",
                $"<td align='center'>{Q(l.Boxes)}</td>",
                $"<td align='center'>{M(l.Qty)}</td>",
                $"<td align='center' style='white-space:nowrap'>{M(l.Price)}</td>",
            };
            if (hasDisc) cells.Add($"<td align='center'>{Q(l.Disc)}%</td>");
            cells.Add($"<td align='center' style='white-space:nowrap'><b>{M(l.Net)}</b></td>");
            rowsSb.Append($"<tr bgcolor='{bg}'>{string.Concat(cells)}</tr>");
        }
        var heads = new List<(string W, string H)>
        {
            ("16%", "كود الصنف"), ("26%", "اسم الصنف"), ("9%", "المقاس"), ("7%", "الفرز"), ("8%", "كمية ك"), ("10%", "كمية م²"), ("10%", $"سعر المتر {cur}")
        };
        if (hasDisc) heads.Add(("6%", "خصم"));
        heads.Add(("14%", "الإجمالي"));
        string headHtml = string.Concat(heads.Select(h => $"<th width='{h.W}'>{h.H}</th>"));

        string statusNote = status == "ملغاة"
            ? $"<p align='center' style='color:{RED};font-size:12pt'><b>— فاتورة ملغاة —</b></p>"
            : status == "مسودة"
                ? $"<p align='center' style='color:#B45309'>مسودة — بتبقى نهائية بعد المراجعة في المالية</p>"
                : "";

        string cust = $"<b>المطلوب من:</b> {E(custName)}<br><b>العنوان:</b> {E(custAddr)} {(gov.Length > 0 ? "- " + E(gov) : "")}<br><b>رقم التسجيل الضريبي:</b> {FmtTax(tax)}";
        var refs = new List<string>();
        if (cpNumber.Length > 0) refs.Add($"إذن مخزن {E(cpNumber)}");
        if (notes.Contains("تصريح")) refs.Add(E(notes.Split('/').Last().Trim()));
        if (kind == "return" && refInvNumber.Length > 0) refs.Add($"عن الفاتورة {E(refInvNumber)}");

        // الإجماليات
        double net = subtotal - discount;
        var tot = new List<(string L, string V)> { ("إجمالي السعر", $"{M(subtotal)} {cur}") };
        if (discount != 0) { tot.Add(("الخصم", $"{M(discount)} {cur}")); tot.Add(("الصافي", $"{M(net)} {cur}")); }
        tot.Add(("القيمة المضافة 14%", $"{M(vat)} ج.م"));
        tot.Add(("إجمالي قيمة الفاتورة", $"{M(total)} ج.م"));
        var totRows = new StringBuilder();
        foreach (var (lbl, val) in tot)
        {
            bool hl = lbl == "إجمالي قيمة الفاتورة";
            totRows.Append($"<tr{(hl ? " bgcolor='#CCFBF1'" : "")}><td style='padding:5px'><b>{lbl}</b></td>" +
                $"<td align='center' style='padding:5px'>{(hl ? "<b>" : "")}{val}{(hl ? "</b>" : "")}</td></tr>");
        }

        string words = "";
        try { words = Logic.Tafqeet.Of(total, "EGP"); } catch { }
        string tafqeetHtml = words.Length > 0
            ? $"<table dir='rtl' width='100%' cellpadding='6' cellspacing='0' style='border-collapse:collapse;border:1px solid #94A3B8;margin-top:4px'><tr bgcolor='#F1F5F9'><td style='font-size:8.5pt'><b>فقط وقدره:</b> {E(words)}</td></tr></table>"
            : "";

        string localTotals = $@"<table dir=""rtl"" width=""100%"" cellpadding=""0"" cellspacing=""0""><tr>
<td width=""48%"" valign=""top"">
  <table dir=""rtl"" border=""1"" cellpadding=""5"" cellspacing=""0"" style=""border-collapse:collapse; border-color:#94A3B8"" width=""100%"">
  <tr><td><b>إجمالي الكمية بالمتر</b></td><td align=""center""><b>{M(meters)}</b> م²</td></tr>
  <tr><td><b>إجمالي الكراتين</b></td><td align=""center""><b>{Q(boxes)}</b></td></tr></table></td>
<td width=""4%""></td>
<td width=""48%"" valign=""top"">
  <table dir=""rtl"" border=""1"" cellpadding=""5"" cellspacing=""0"" style=""border-collapse:collapse; border-color:#94A3B8"" width=""100%"">{totRows}</table></td>
</tr></table>
{tafqeetHtml}";

        // لوجو V مرسوم inline (مفيش ملف صورة)
        string vLogo = $@"<svg width='52' height='52' viewBox='0 0 120 120' xmlns='http://www.w3.org/2000/svg'><polygon points='60,10 104,35 104,85 60,110 16,85 16,35' fill='none' stroke='{NAVY}' stroke-width='8'/><path d='M42,44 L60,80 L78,44' fill='none' stroke='{TEAL}' stroke-width='8'/></svg>";

        string taxId = FmtTax(Setting("tax_id", "200315234"));
        string taxOffice = Setting("tax_office", "مأمورية ضرائب كبار الممولين");
        string dateYmd = date;
        if (DateTime.TryParse(date, out var dd)) dateYmd = dd.ToString("yyyy/MM/dd");

        string html = $@"<html dir=""rtl""><head><meta charset=""utf-8""></head><body style=""font-family:Tahoma; font-size:9pt; color:#0F172A"">
<table dir=""rtl"" width=""100%"" cellpadding=""0"" cellspacing=""0""><tr>
<td width=""100%"" align=""center""><table dir=""rtl"" cellpadding=""0"" cellspacing=""0""><tr>
<td valign=""middle"" align=""right""><span style=""font-size:19pt;font-weight:bold;color:{NAVY}"">{E(nameArShort)}</span><br>
<span style=""font-size:11pt;font-weight:bold;color:{TEAL}"">{E(nameEn)}</span></td>
<td width=""10""></td><td valign=""middle"">{vLogo}</td></tr></table></td></tr></table>
<hr style=""color:{TEAL}"">
<table dir=""rtl"" width=""100%"" cellpadding=""0"" cellspacing=""0""><tr>
<td width=""34%"" valign=""top"">
  <table dir=""rtl"" width=""100%"" border=""1"" cellpadding=""6"" cellspacing=""0"" style=""border-collapse:collapse; border-color:{NAVY}""><tr><td align=""center"">
  <b style=""font-size:10.5pt"">{E(nameAr)}</b><br>
  <span style=""color:{GREY}"">رقم تسجيل ضريبة المبيعات</span><br>
  <b style=""font-size:12pt;color:{NAVY}"">{taxId}</b><br>
  <span style=""color:{GREY}"">{E(taxOffice)}</span></td></tr></table></td>
<td width=""36%"" align=""center"" valign=""top"">
  <span style=""font-size:17pt;font-weight:bold;color:{NAVY}"">{title}</span><br>
  <span style=""font-size:7.5pt;color:{GREY}"">{titleEn}</span><br><br>
  <span style=""color:{GREY}"">{(kind == "return" ? "رقم الإشعار" : "رقم الفاتورة")}</span> &nbsp;<b style=""font-size:13pt;color:{TEAL}"">{E(number)}</b><br>
  {(deNumber.Length > 0 ? $"<span style='color:{GREY}'>تسليم مبيعات رقم</span> &nbsp;<b style='font-size:11pt'>{E(deNumber)}</b>" : "")}</td>
<td width=""30%"" align=""left"" valign=""top"">
  <table dir=""rtl"" cellpadding=""0"" cellspacing=""0""><tr><td align=""center"">{vLogo}<br>
  <b style=""font-size:10pt"">Ceramica</b><br><b style=""font-size:11pt;letter-spacing:2px"">VENEZIA</b><br>
  <span style=""font-size:7pt;color:{GREY}"">{E(nameAr)}</span><br>
  <b style=""font-size:10pt"">{dateYmd}</b><br>
  <span style=""font-size:8pt;color:{GREY}"">الدفع: {E(payment)}</span></td></tr></table></td>
</tr></table>
<hr style=""color:{TEAL}"">{statusNote}
<table dir=""rtl"" width=""100%"" cellpadding=""2"" cellspacing=""0""><tr>
<td width=""72%"" valign=""top"" align=""right"" style=""font-size:9.5pt"">{cust}</td>
<td width=""28%"" valign=""top"" align=""left"" style=""color:{GREY}; font-size:8pt"">{string.Join("<br>", refs)}</td>
</tr></table><br>
<table dir=""rtl"" width=""100%"" border=""1"" cellpadding=""4"" cellspacing=""0"" style=""border-collapse:collapse; border-color:#94A3B8; font-size:8pt"">
<tr bgcolor=""{NAVY}"" style=""color:white"">{headHtml}</tr>{rowsSb}</table><br>
{localTotals}<br><br>
<table dir=""rtl"" width=""100%"" cellpadding=""4""><tr>
<td align=""center"" style=""color:{GREY}"">المبيعات<br><br>.....................</td>
<td align=""center"" style=""color:{GREY}"">المراجعة<br><br>.....................</td>
<td align=""center"" style=""color:{GREY}"">المستلم<br><br>.....................</td></tr></table>
</body></html>";
        return Save($"فاتورة {number}", html);
    }
}
