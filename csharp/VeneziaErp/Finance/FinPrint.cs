using System.Net;
using System.Text;
using VeneziaErp.Data;
using VeneziaErp.Logic;

namespace VeneziaErp;

/// <summary>مطبوعات المالية — نفس HTML البايثون: إذن صرف نقدية، إيصال (أصل/صورة)، إيصال احترافي، نموذج 41، طباعة جدول.</summary>
public static class FinPrint
{
    static string E(string? s) => WebUtility.HtmlEncode(s ?? ""); static string M(double v) => Fin.M(v); static string M0(double v) => v.ToString("#,##0", System.Globalization.CultureInfo.InvariantCulture);
    /// <summary>علامة V خفيفة في نص كل صفحة ورا الكلام — لون فاتح جداً مايأثرش على القراية ولا الحبر.</summary>
    public const string Mark = "<style>.wm{position:fixed;top:50%;left:50%;width:130mm;height:130mm;transform:translate(-50%,-50%);z-index:-1;pointer-events:none}</style><svg class='wm' viewBox='0 0 200 200' aria-hidden='true'><path d='M8 20 H60 L100 128 V188 H78 Z' fill='#EFF4F5'/><path d='M192 20 H140 L100 128 V188 H122 Z' fill='#F6F3EA'/></svg>";
    /// <summary>شعار فينيسيا على المطبوعات (اختيار المستخدم رقم 1: نفس أيقونة البرنامج) — مرسوم جوه الملف من غير صور خارجية.</summary>
    public static string Logo(int mm = 15) => $"<svg class='logo' viewBox='8 8 240 240' style='height:{mm}mm;vertical-align:middle' role='img' aria-label='Ceramica Venezia'><defs><linearGradient id='vzg' x1='0' y1='0' x2='1' y2='1'><stop offset='0' stop-color='#1F2A37'/><stop offset='1' stop-color='#0E9488'/></linearGradient></defs><rect x='8' y='8' width='240' height='240' rx='54' fill='url(#vzg)'/><path d='M48 62H92L128 158V206H108Z' fill='#fff'/><path d='M208 62H164L128 158V206H148Z' fill='#F2B84B'/></svg>";
    static string Company() { var c = Fin.Setting("company_name_ar"); return c == "" ? "شركة سيراميكا فينيسيا (ش.م.م)" : c; }
    const string Css = @"@page{size:A4 portrait;margin:10mm}body{font-family:Tahoma,'Segoe UI',sans-serif;font-size:11pt;color:#111;max-width:200mm;margin:0 auto;padding:12px}*{-webkit-print-color-adjust:exact;print-color-adjust:exact}.tb button{padding:9px 20px;font:bold 11pt Tahoma;background:#0F766E;color:#fff;border:0;border-radius:8px;cursor:pointer;margin-bottom:14px}
.bar{text-align:center;color:#fff;background:#065F46;padding:5px;margin:7px 0;font-weight:bold}.cut{text-align:center;color:#64748B;font-size:9pt;border-top:2px dashed #475569;margin:10px 0 8px;padding-top:3px}.g{border-collapse:collapse;width:100%}.g td,.g th{border:1px solid #94A3B8;padding:6px}.f th{background:#E5E7EB}.f td,.f th{border-color:#333;text-align:center;font-size:9.5pt}.d th{background:#0B1B2B;color:#fff}.d td{text-align:center}thead{display:table-header-group}tr{page-break-inside:avoid}
.rc{border:2px solid #0F766E;border-radius:12px;padding:16px 22px;margin:0 0 16px}.hd{display:flex;justify-content:space-between;align-items:center;border-bottom:2px solid #0F766E;padding-bottom:8px}.co{font-size:17pt;font-weight:bold;color:#0F766E}.lbl{background:#0F766E;color:#fff;padding:4px 14px;border-radius:7px;font-weight:bold}.rw{margin:10px 0}.rw span{color:#555;margin-left:8px}.sg{display:flex;justify-content:space-between;margin-top:30px;font-weight:bold}@media print{.tb{display:none}}";
    static string Doc(string title, string body, bool land = false)
    {
        string dir = Path.Combine(Path.GetTempPath(), "venezia_print"); Directory.CreateDirectory(dir); string p = Path.Combine(dir, string.Concat(title.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is ' ' or '/' ? '_' : c)) + ".html");
        File.WriteAllText(p, $"<!doctype html><html dir='rtl' lang='ar'><head><meta charset='utf-8'><title>{E(title)}</title><meta name='google' content='notranslate'><style>{(land ? Css.Replace("A4 portrait", "A4 landscape").Replace("max-width:200mm", "max-width:285mm") : Css)}</style></head><body translate='no'><div class='tb'><button onclick='window.print()'>🖨 طباعة / PDF</button></div>{Mark}{body}</body></html>", new UTF8Encoding(true)); return p;
    }
    public static string Voucher(Row x)
    {
        if (!x.B("approved")) throw new FinError("السند لسه مش معتمد — لازم يتعمد الأول قبل الطباعة والصرف من الخزنة.");
        var L = Fin.RoutingFor("expense", x.L("id")); double tot = Fin.R(L.Sum(l => l.Amount)), est = Fin.R(L.Sum(l => l.Discount)), net = Fin.R(tot - est); string by = E(x.S("by") == "" ? "............" : x.S("by")), n = E(x.S("number")); const string td = "padding:5px;border:1px solid #333";
        var b = string.Concat(L.Select(l => $"<tr><td style='{td}'>{E(l.Notes)}</td><td style='{td};text-align:center'>{M0(l.Amount)}</td><td style='{td}'>{E(l.Est)}</td><td style='{td};text-align:center'>{M0(l.Discount)}</td><td style='{td}'>{(l.Main == "" ? "" : E(l.Main + (l.Sub == "" ? "" : " ← " + l.Sub)))}</td><td style='{td};width:90px'>............</td></tr>")); string th = string.Concat(new[] { "البيان", "المبلغ", "بيان الاستقطاعات", "قيمة الاستقطاع", "التوجيه المحاسبي", "التوقيع" }.Select(h => $"<th style='{td};background:#EEE'>{h}</th>"));
        return Doc($"إذن صرف {x.S("number")}", $@"<table width='100%' style='border:2px solid #111;border-collapse:collapse'><tr><td style='padding:10px;width:30%'>بتاريخ: {x.S("date")}<br><br><b>اسم المستفيد:</b> {E(x.S("notes") != "" ? x.S("notes") : x.S("category"))}</td><td style='padding:10px;text-align:center'><h2 style='margin:0'>إذن صرف نقدية</h2><div style='font-size:15pt;letter-spacing:2px'>{n}</div></td>
<td style='padding:10px;width:30%;text-align:center'>{Logo(13)}<br><b>Ceramica VENEZIA</b><br><span style='font-size:9pt'>{E(Company())}</span></td></tr></table><table width='100%' style='border-collapse:collapse;margin-top:10px'><tr>{th}</tr>{b}</table>
<table style='margin-top:10px;width:45%'><tr><td><b>اجمالي المبلغ المستحق</b></td><td align='left'>{M0(tot)}</td></tr><tr><td><b>اجمالي الاستقطاعات</b></td><td align='left'>{M0(est)}</td></tr><tr><td><b>صافي المبلغ المستحق</b></td><td align='left'><b>{M0(net)}</b></td></tr></table>
<p style='text-align:center;border-top:1px dashed #333;border-bottom:1px dashed #333;padding:6px'># {Tafqeet.Of(net, "EGP")} #</p><table width='100%' style='margin-top:22px;text-align:center'><tr><td>طباعة الاذن بواسطة<br><br>{by}<br>{x.S("date")}</td><td>توقيع المستلم<br><br>............</td><td>الإدارة<br><br>{by}</td></tr></table>");
    }
    public static string Receipt(string number)
    {
        var r = Fin.PaymentByNumber(number) ?? throw new FinError("الإيصال مش موجود."); bool usd = r.S("currency") == "USD"; string cur = usd ? "دولار أمريكي" : "جنيه مصري"; double bal = Fin.CustomerBalance(r.L("customer_id")).Balance; string L(string a, string b) => $"<tr><td><b>{a} :</b> &nbsp;{b}</td></tr>";
        string meth = r.S("method") + (r.S("ref") != "" ? $" — رقم {r.S("ref")}" : "") + (r.S("bank") != "" ? $" — {r.S("bank")}" : "") + (r.S("due") != "" ? $" — استحقاق {r.S("due")}" : "");
        string Card(string l) => $@"<div style='border:1.5px solid #0B1B2B;padding:10px'><table width='100%'><tr><td width='16%' align='center'>{Logo(12)}</td><td align='center'><div style='font-size:15pt;font-weight:bold'>{E(Company())}</div><div style='font-size:9pt;color:#64748B'>Ceramica Venezia Group</div></td><td width='30%' align='left' style='font-size:9pt'>التاريخ: {r.S("date")}<br><b style='font-size:11pt'>نسخة: {l}</b></td></tr></table>
<div class='bar'>إيصال استلام نقدية — رقم {E(number)}</div><table class='g'>{L("استلمنا من السيد/السادة", E(r.S("customer")))}{L("رقم التليفون", E(r.S("phone")))}{L("مبلغ وقدره", $"<b style='font-size:13pt'>{M(r.D("amount"))}</b> {cur}<br>{Tafqeet.Of(r.D("amount"), r.S("currency"))}")}{L("وذلك عن", E(r.S("notes") == "" ? "................................" : r.S("notes")))}{L("طريقة الدفع", E(meth))}{L("الرصيد بعد التحصيل", $"{M(bal)} {cur}")}</table>
{(r.S("status") == "ملغي" ? $"<div style='color:#B91C1C;font-weight:bold;text-align:center'>— إيصال ملغي — {E(r.S("cancel"))}</div>" : "")}<table width='100%' style='margin-top:12px;font-size:10pt;text-align:center'><tr><td>المستلم: {E(r.S("by"))}<br><br>..............</td><td>المراجعة<br><br>..............</td><td>الاعتماد<br><br>..............</td></tr></table></div>";
        return Doc($"إيصال {number}", Card("أصل") + Cut + Card("صورة"));
    }
    const string Cut = "<div class='cut'>✂ ──────────── يُقطع من هنا ──────────── ✂</div>";
    /// <summary>وارد الصندوق من غير العملاء (عهدة، إيراد، شركة…): نفس ورقة إيصال العميل — أصل وصورة في صفحة واحدة وبينهم خط القص.</summary>
    public static string CashInReceipt(string number, string date, string party, double amount, string desc, string phone, string nat, string account, string by)
    {
        string L(string a, string b) => $"<tr><td><b>{a} :</b> &nbsp;{b}</td></tr>";
        string Card(string l) => $@"<div style='border:1.5px solid #0B1B2B;padding:10px'><table width='100%'><tr><td width='16%' align='center'>{Logo(12)}</td><td align='center'><div style='font-size:15pt;font-weight:bold'>{E(Company())}</div><div style='font-size:9pt;color:#64748B'>Ceramica Venezia Group</div></td><td width='30%' align='left' style='font-size:9pt'>التاريخ: {E(date)}<br><b style='font-size:11pt'>نسخة: {l}</b></td></tr></table>
<div class='bar'>إيصال استلام نقدية — رقم {E(number)}</div><table class='g'>{L("استلمنا من السيد/السادة", E(party))}{(phone == "" ? "" : L("رقم التليفون", E(phone)))}{(nat == "" ? "" : L("رقم العميل / الرقم القومي", E(nat)))}{L("مبلغ وقدره", $"<b style='font-size:13pt'>{M(amount)}</b> جنيه مصري<br>{Tafqeet.Of(amount, "EGP")}")}{L("وذلك عن", E(desc == "" ? "................................" : desc))}{L("طريقة الدفع", "نقدي")}{(account == "" ? "" : L("التوجيه المحاسبي", E(account)))}</table>
<table width='100%' style='margin-top:12px;font-size:10pt;text-align:center'><tr><td>المستلم: {E(by)}<br><br>..............</td><td>المراجعة<br><br>..............</td><td>الاعتماد<br><br>..............</td></tr></table></div>";
        return Doc($"إيصال {number}", Card("أصل") + Cut + Card("صورة"));
    }
    public static string CashReceipt(string number, string date, string party, double amount, string desc)
    {
        string w = Tafqeet.Of(amount, "EGP"), comp = Company(); string R(string a, string b) => $"<div class='rw'><span>{a}</span><b>{b}</b></div>";
        string H(string l) => $"<div class='rc'><div class='hd'><div class='co'>{Logo(11)} &nbsp;{E(comp)}</div><b>إيصال استلام نقدية</b><div class='lbl'>{l}</div></div>{R("رقم الإيصال:", E(number))}{R("التاريخ:", date)}{R("استلمنا من السيد /", E(party))}{R("مبلغًا وقدره:", M(amount) + " ج.م")}{R("فقط لا غير:", w)}{R("وذلك عن:", E(desc == "" ? "………………" : desc))}<div class='sg'><div>المستلم</div><div>المحاسب</div><div>أمين الخزينة</div></div></div>";
        return Doc($"إيصال احترافي {number}", H("أصل") + Cut + H("صورة"));
    }
    public static string Form41(int year, int q)
    {
        var (rows, t) = Fin.Form41(year, q); if (rows.Count == 0) throw new FinError("مفيش عمليات في الربع ده."); string tax = Fin.Setting("company_tax_id"); if (tax == "") tax = Fin.Setting("tax_id", "………………");
        string b = string.Concat(rows.Select(r => $"<tr><td>{r.L("n")}</td><td>{E(r.S("tax_no"))}</td><td>{E(r.S("supplier"))}</td><td>{E(r.S("invoice"))}</td><td>{r.S("date")}</td><td>{E(r.S("deal_type"))}</td><td>{M(r.D("base"))}</td><td>{r.D("rate"):0.####}%</td><td>{M(r.D("tax"))}</td></tr>")), th = string.Concat(new[] { "م", "الرقم الضريبي للممول", "اسم الممول (المورد)", "رقم الفاتورة", "تاريخ التعامل", "طبيعة التعامل", "القيمة الإجمالية", "النسبة", "الضريبة المحصلة" }.Select(h => $"<th>{h}</th>"));
        return Doc("نموذج 41", $@"<div style='text-align:center'><b style='font-size:13pt'>مصلحة الضرائب المصرية</b><br><b style='font-size:12pt'>كشف الخصم والتحصيل تحت حساب الضريبة (نموذج 41)</b></div><table width='100%' style='margin:8px 0;font-size:10pt'><tr><td><b>اسم الممول (الجهة المقدّمة):</b> {E(Company())}</td><td align='left'><b>الرقم الضريبي:</b> {E(tax)}</td></tr><tr><td><b>عن الفترة:</b> {Fin.Quarters[q - 1]} {year}</td><td align='left'><b>تاريخ الإعداد:</b> {Fin.Today:yyyy-MM-dd}</td></tr></table>
<table class='g f'><tr>{th}</tr>{b}<tr style='background:#F3F4F6;font-weight:bold'><td colspan='6'>الإجمالي</td><td>{M(t.D("base"))}</td><td></td><td>{M(t.D("tax"))}</td></tr></table><p style='text-align:center;border:1px dashed #333;padding:5px'>إجمالي الضريبة المحصلة والواجب توريدها: # {Tafqeet.Of(t.D("tax"), "EGP")} #</p>
<table width='100%' style='margin-top:30px;text-align:center;font-size:10pt'><tr><td>المحاسب المسؤول<br><br>………………</td><td>رئيس قسم الضرائب والمراجعة<br><br>………………</td><td>مدير المالية العام<br><br>………………</td></tr></table>");
    }
    public static string Table(string title, string sub, string[] head, List<string[]> rows, List<(string, string)>? pairs = null) => Doc(title, $"<table width='100%'><tr><td width='16%' align='right'>{Logo(17)}</td><td align='center'><h2 style='margin:4px'>{E(Company())}</h2><h3 style='margin:4px'>{E(title)}</h3><div>{E(sub)}</div><div style='font-size:8.5pt;color:#64748B'>{rows.Count:N0} سطر — طُبع {DateTime.Now:yyyy-MM-dd HH:mm} — {E(Session.Name)}</div></td><td width='16%'></td></tr></table>{(pairs == null ? "" : "<table class='g' style='margin-top:8px'>" + string.Concat(pairs.Select(x => $"<tr><th style='text-align:right;width:32%'>{E(x.Item1)}</th><td>{E(x.Item2)}</td></tr>")) + "</table>")}<style>@page{{@bottom-center{{content:'صفحة ' counter(page) ' من ' counter(pages);font:8pt Tahoma;color:#64748B}}}}.d td{{overflow-wrap:anywhere}}.nw{{white-space:nowrap}}</style><table class='g d' style='font-size:{(head.Length > 12 ? 7.5 : head.Length > 9 ? 8.5 : 9.5)}pt;margin-top:10px'><thead><tr>{string.Concat(head.Select(h => $"<th>{E(h)}</th>"))}</tr></thead>{string.Concat(rows.Select(r => "<tr>" + string.Concat(r.Select(c => $"<td{(c.Length <= 16 && c.Any(char.IsDigit) ? " class='nw'" : "")}>{E(c)}</td>")) + "</tr>"))}</table>", head.Length > 7);
}
