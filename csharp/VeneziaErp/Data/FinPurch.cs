using System.Data.Common;
using System.Globalization;

namespace VeneziaErp.Data;

/// <summary>الموردين والمشتريات ونموذج 41 — نقل suppliers.py + form41.py، والحقول الإضافية custom_fields.py.</summary>
public static partial class Fin
{
    public static readonly string[] SupCategories = { "خام", "قطع غيار", "زيوت", "تعبئة", "خدمات" };
    public static readonly string[] SupFields = { "code", "name", "phone", "contact", "tax_id", "reg_no", "category", "activity", "governorate", "address", "notes" };

    /// <summary>save_supplier: بيغيّر الحقول المبعوتة بس، والكود بيتولّد 2000 + id لو فاضي.</summary>
    public static long SaveSupplier(Dictionary<string, string> data, double opening, bool active, long id = 0)
    {
        if (T(data.GetValueOrDefault("name")) == "") throw new FinError("اكتب اسم المورد");
        string tx = T(data.GetValueOrDefault("tax_id")); if (tx.Any(c => !char.IsDigit(c) && c is not ('-' or ' '))) throw new FinError("الرقم الضريبي أرقام بس — ده بيطلع في نموذج 41");
        using var s = new Sess(true); opening = R(opening);
        if (id != 0)
        {
            var ks = SupFields.Where(data.ContainsKey).ToList(); bool was = s.Num("SELECT COALESCE(MAX(active),1) FROM suppliers WHERE id=@i", ("i", id)) != 0;
            if (was && !active) Trash.Hidden(s, Trash.Stop, Trash.FinSec, "مورد", T(data["name"]), "suppliers", id, "active", true); else if (!was && active) Trash.Close(s, "suppliers", id);
            if (s.Exec("UPDATE suppliers SET " + string.Join(",", ks.Select(k => $"{k}=@{k}")) + ",opening=@op,active=@ac WHERE id=@i", ks.Select(k => (k, (object?)T(data[k]))).Append(("op", opening)).Append(("ac", active)).Append(("i", id)).ToArray()) == 0) throw new FinError("المورد مش موجود");
        }
        else
        {
            id = s.Insert("suppliers", SupFields.Select(k => (k, (object?)(k == "category" && !data.ContainsKey(k) ? "خام" : T(data.GetValueOrDefault(k))))).Append(("extra", "")).Append(("opening", opening)).Append(("active", active)).Append(("created_at", DateTime.Now)).ToArray());
            if (T(data.GetValueOrDefault("code")) == "") s.Exec("UPDATE suppliers SET code=@c WHERE id=@i", ("c", (2000 + id).ToString()), ("i", id));
        }
        s.Commit(); return id;
    }
    public static double SupplierBalance(long id, DateOnly? until = null)
    {
        using var s = new Sess(); if (s.One("SELECT id FROM suppliers WHERE id=@i", ("i", id)) == null) return 0; string u = until == null ? "" : " AND date<=@u"; (string, object?)[] B(string st) => until == null ? new[] { ("i", (object?)id), ("s", st) } : new[] { ("i", (object?)id), ("s", st), ("u", until) };
        return R(s.Num("SELECT opening FROM suppliers WHERE id=@i", ("i", id)) + s.Num("SELECT COALESCE(SUM(total),0) FROM purchases WHERE supplier_id=@i AND status=@s" + u, B("مسجلة")) - s.Num("SELECT COALESCE(SUM(amount),0) FROM supplier_payments WHERE supplier_id=@i AND status=@s" + u, B("مسجل")));
    }
    public static List<Row> Suppliers(string q = "", bool activeOnly = false, string category = "")
    {
        var w = new W(); if (activeOnly) w.And("active=1"); if (category != "") w.And("category=@c", ("c", category)); w.Like(q, "name", "phone", "code", "tax_id"); using var s = new Sess();
        var pur = s.All("SELECT supplier_id,SUM(total) FROM purchases WHERE status=@s GROUP BY supplier_id", r => (r.Lng(0), r.Dbl(1)), ("s", "مسجلة")).ToDictionary(x => x.Item1, x => x.Item2); var pay = s.All("SELECT supplier_id,SUM(amount) FROM supplier_payments WHERE status=@s GROUP BY supplier_id", r => (r.Lng(0), r.Dbl(1)), ("s", "مسجل")).ToDictionary(x => x.Item1, x => x.Item2);
        return s.All("SELECT id,code,name,phone,contact,tax_id,reg_no,category,activity,governorate,opening,active,notes FROM suppliers" + w.Sql + " ORDER BY name", r => new Row { ["id"] = r.Lng(0), ["code"] = r.Str(1), ["name"] = r.Str(2), ["phone"] = r.Str(3), ["contact"] = r.Str(4), ["tax_id"] = r.Str(5), ["reg_no"] = r.Str(6), ["category"] = r.Str(7),
            ["activity"] = r.Str(8), ["governorate"] = r.Str(9), ["opening"] = r.Dbl(10), ["balance"] = R(r.Dbl(10) + pur.GetValueOrDefault(r.Lng(0)) - pay.GetValueOrDefault(r.Lng(0))), ["active"] = r.Lng(11) != 0, ["notes"] = r.Str(12) }, w.Ps);
    }
    public static (int Total, int Active, Dictionary<string, int> By) SupplierStats()
    { using var s = new Sess(); return ((int)s.Num("SELECT COUNT(*) FROM suppliers"), (int)s.Num("SELECT COUNT(*) FROM suppliers WHERE active=1"), SupCategories.ToDictionary(c => c, c => (int)s.Num("SELECT COUNT(*) FROM suppliers WHERE category=@c", ("c", c)))); }

    // ------------------------------------------------------------------ المشتريات
    static readonly Dictionary<string, string> KindMap = new() { ["خام"] = "raw", ["قطع غيار"] = "spare", ["زيوت"] = "oils", ["تعبئة"] = "packaging", ["كرتون"] = "carton", ["خدمات"] = "" };
    public static string ItemKind(string purchaseKind) => KindMap.GetValueOrDefault(purchaseKind, "");
    public static readonly (string Name, double Rate)[] DealRates = { ("توريدات", 1), ("مقاولات", 1), ("خدمات", 3), ("زيوت ومحروقات", 3), ("عمولة / سمسرة", 5), ("مهن حرة", 5), ("نقل وشحن", 1), ("مطبوعات ودعاية", 3), ("أخرى", 1) };
    public static double WhtFor(string? deal) { foreach (var (n, r) in DealRates) if (n == T(deal)) return r; return 1.0; }
    /// <summary>أنواع التعامل بنسبها + اللي المستخدم أضافها (purchase_deal_rates).</summary>
    public static List<KeyValuePair<string, double>> AllDealRates()
    {
        var o = DealRates.Select(x => new KeyValuePair<string, double>(x.Name, x.Rate)).ToList();
        foreach (var pair in Setting("purchase_deal_rates").Split('|')) { int k = pair.IndexOf('='); if (k > 0 && double.TryParse(pair[(k + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) { string n = pair[..k].Trim(); o.RemoveAll(x => x.Key == n); o.Add(new(n, v)); } }
        return o;
    }
    public static void RememberDeal(string? deal, double rate)
    {
        deal = T(deal); if (deal == "") return; var all = AllDealRates(); if (all.Any(x => x.Key == deal && x.Value == rate)) return; all.RemoveAll(x => x.Key == deal); all.Add(new(deal, rate));
        SetSetting("purchase_deal_rates", string.Join("|", all.Where(x => DealRates.All(d => d.Name != x.Key)).Select(x => $"{x.Key}={x.Value.ToString("G6", CultureInfo.InvariantCulture)}")));
    }
    public static List<(string Code, string Name)> ItemsOfKind(string purchaseKind)
    { string k = ItemKind(purchaseKind); using var s = new Sess(); return s.All("SELECT code,name FROM items WHERE active=1" + (k == "" ? "" : " AND kind=@k") + " ORDER BY code", r => (r.Str(0), r.Str(1)), k == "" ? Array.Empty<(string, object?)>() : new[] { ("k", (object?)k) }); }

    static long InsItem(Sess s, string code, string name, string kind) => s.Insert("items", ("extra", ""), ("code", code), ("gs1", ""), ("name", name), ("size", ""), ("category", ""), ("kind", kind), ("sorting", ""), ("pricing_spec", ""), ("color", ""), ("tiles_per_box", 0.0), ("meters_per_box", 0.0), ("price", 0.0), ("active", true), ("added_at", ""), ("price_usd", 0.0), ("min_stock", 0.0), ("cost", 0.0), ("barcode", ""));
    static void InsMove(Sess s, DateOnly date, long item, long wh, double qty, double boxes, string kind, string notes, string user) => s.Insert("stock_moves", ("date", date), ("item_id", item), ("warehouse_id", wh), ("qty", qty), ("boxes", boxes), ("kind", kind), ("invoice_id", null), ("notes", notes), ("supplier", ""), ("ref_no", ""), ("unit_cost", 0.0), ("created_by", user), ("created_at", DateTime.Now));
    static long InsPurchase(Sess s, string num, DateOnly date, long sup, long? wh, string reff, double total, string kind, string deal, string tax, double before, double vr, double vat, double wr, double wht, string notes, string user) => s.Insert("purchases", ("extra", ""), ("number", num), ("date", date), ("supplier_id", sup), ("warehouse_id", wh), ("ref", reff), ("total", total), ("kind", kind), ("deal_type", deal),
        ("supplier_tax", tax), ("before_tax", before), ("vat_rate", vr), ("vat", vat), ("wht_rate", wr), ("wht", wht), ("notes", notes), ("status", "مسجلة"), ("cancel_reason", ""), ("created_by", user), ("created_at", DateTime.Now));

    public sealed record PLine(string Code, string Name, double Qty, double UnitCost, double Boxes = 0);
    public static string AddPurchase(long supplierId, IReadOnlyList<PLine> lines, string user = "", DateOnly? date = null, string? reff = "", string? notes = "", string kind = "خام", string deal = "توريدات", double vatRate = 14, double? whtRate = null)
    {
        if (lines.Count == 0) throw new FinError("ضيف سطر واحد على الأقل"); double wr = whtRate ?? WhtFor(deal); var day = date ?? Today;
        using var s = new Sess(true); var sup = s.All("SELECT tax_id FROM suppliers WHERE id=@i", r => r.Str(0), ("i", supplierId)); if (sup.Count == 0) throw new FinError("اختار المورد");
        string wk = kind switch { "خام" => "raw", "قطع غيار" => "spare", "زيوت" => "oils", "تعبئة" => "packaging", _ => "" };      // كان أي شراء بيتكتب عليه «مخزن الإنتاج التام»
        long? wh = (wk == "" ? null : s.One("SELECT MIN(id) FROM warehouses WHERE kind=@k", ("k", wk)) is { } y0 and not DBNull ? y0 : null) is { } w0 ? Convert.ToInt64(w0) : s.One("SELECT MIN(id) FROM warehouses") is { } x0 ? Convert.ToInt64(x0) : null; string num = Next(s, "purchases", "PU", "pu_next"); double before = 0; var ready = new List<(long item, string code, string desc, double boxes, double qty, double cost, double total, bool generic)>();
        foreach (var ln in lines)
        {
            string raw = T(ln.Code); bool generic = raw is "" or "0"; (long id, string code, string name, double mpb) it;
            (long, string, string, double)? Find(string c) { var l = s.All("SELECT id,code,name,meters_per_box FROM items WHERE code=@c OR gs1=@c ORDER BY id", r => (r.Lng(0), r.Str(1), r.Str(2), r.Dbl(3)), ("c", c)); return l.Count > 0 ? l[0] : null; }
            if (!generic) { if (Find(raw) is { } f) it = f; else { string nm = T(ln.Name) == "" ? raw : T(ln.Name); it = (InsItem(s, raw, nm, ItemKind(kind)), raw, nm, 0); } }
            else { string gc = "عام-" + (kind == "" ? "خدمات" : kind), gn = $"بند بدون صنف ({(kind == "" ? "خدمات" : kind)})"; it = Find(gc) ?? (InsItem(s, gc, gn, ItemKind(kind)), gc, gn, 0.0); }
            double qty = ln.Qty != 0 ? ln.Qty : R3(ln.Boxes * it.mpb); if (generic && qty <= 0) qty = 1; if (qty <= 0) throw new FinError($"الكمية صفر للصنف {it.code}");
            double lt = R(qty * ln.UnitCost); before += lt; ready.Add((it.id, generic ? "" : it.code, generic ? (T(ln.Name) == "" ? it.name : T(ln.Name)) : it.name, ln.Boxes, qty, ln.UnitCost, lt, generic));
        }
        double b = R2(before), vr = R2(vatRate), w2 = R2(wr), vat = R2(before * vr / 100), wht = R2(before * w2 / 100); long pid = InsPurchase(s, num, day, supplierId, wh, T(reff), R2(b + vat - wht), kind, deal, sup[0], b, vr, vat, w2, wht, T(notes), user);
        foreach (var r in ready)
        {
            s.Insert("purchase_lines", ("purchase_id", pid), ("item_id", r.item), ("code", r.code), ("description", r.desc), ("boxes", r.boxes), ("qty", r.qty), ("unit_cost", r.cost), ("total", r.total)); if (r.generic) continue;
            if (r.cost != 0) s.Exec("UPDATE items SET cost=@c WHERE id=@i", ("c", r.cost), ("i", r.item));
        }
        s.Commit(); return num;
    }
    /// <summary>الأذون القديمة كانت بتزوّد المخزن: الكمية الأصلية والصافي الحالي لكل صنف. الأذون الجديدة فاضية — أمين المخزن هو اللي بيستلم البضاعة.</summary>
    static List<(long Item, long Wh, double Q, double B, double Net, double NetB)> PurchaseStock(Sess s, string num) =>
        s.All("SELECT item_id,warehouse_id,SUM(CASE WHEN kind=@k1 THEN qty ELSE 0 END),SUM(CASE WHEN kind=@k1 THEN boxes ELSE 0 END),SUM(qty),SUM(boxes) FROM stock_moves WHERE notes IN (@a,@b,@c) AND kind IN (@k1,@k2,@k3) GROUP BY item_id,warehouse_id ORDER BY MIN(id)", r => (r.Lng(0), r.Lng(1), r.Dbl(2), r.Dbl(3), r.Dbl(4), r.Dbl(5)),
            ("a", $"شراء {num}"), ("b", $"إلغاء {num}"), ("c", $"استرجاع {num}"), ("k1", "مشتريات"), ("k2", "إلغاء مشتريات"), ("k3", "استرجاع مشتريات")).Where(x => x.Item3 != 0).ToList();
    public static string CancelPurchase(long id, string? reason, string user = "")
    {
        if (T(reason) == "") throw new FinError("اكتب السبب"); using var s = new Sess(true); var p = s.All("SELECT number,status,warehouse_id FROM purchases WHERE id=@i", r => (n: r.Str(0), st: r.Str(1), wh: r.IsDBNull(2) ? (long?)null : r.Lng(2)), ("i", id)).FirstOrDefault(); if (p.n == null || p.st == "ملغاة") throw new FinError("ملغاة بالفعل");
        Trash.Hidden(s, Trash.Cancel, Trash.FinSec, "فاتورة مشتريات", s.All("SELECT p.number,u.name,p.total FROM purchases p JOIN suppliers u ON u.id=p.supplier_id WHERE p.id=@i", r => $"{r.Str(0)} — {r.Str(1)} — {M(r.Dbl(2))}", ("i", id))[0], "purchases", id, "status", p.st, reason!, user);
        s.Exec("UPDATE purchases SET status=@s, cancel_reason=@r WHERE id=@i", ("s", "ملغاة"), ("r", Why(reason!, user)), ("i", id));
        foreach (var l in PurchaseStock(s, p.n)) if (l.Net != 0) InsMove(s, Today, l.Item, l.Wh, -l.Net, -l.NetB, "إلغاء مشتريات", $"إلغاء {p.n}", user);
        s.Commit(); return p.n;
    }
    public static List<Row> Purchases(DateOnly? d1 = null, DateOnly? d2 = null, string kind = "", long supplierId = 0)
    {
        var w = new W().From("p.date", d1).To("p.date", d2); if (supplierId != 0) w.And("p.supplier_id=@sup", ("sup", supplierId)); if (kind != "") w.And("p.kind=@k", ("k", kind)); using var s = new Sess();
        return s.All("SELECT p.id,p.number,p.date,x.name,p.ref,p.kind,p.supplier_tax,p.before_tax,p.vat,p.wht,p.total,p.status,(SELECT COUNT(*) FROM purchase_lines l WHERE l.purchase_id=p.id) FROM purchases p JOIN suppliers x ON x.id=p.supplier_id" + w.Sql + " ORDER BY p.date DESC,p.id DESC" + Top(5000), r => new Row { ["id"] = r.Lng(0), ["number"] = r.Str(1), ["date"] = Date(r, 2), ["supplier"] = r.Str(3),
            ["ref"] = r.Str(4), ["kind"] = r.Str(5), ["supplier_tax"] = r.Str(6), ["before_tax"] = r.Dbl(7), ["vat"] = r.Dbl(8), ["wht"] = r.Dbl(9), ["total"] = r.Dbl(10), ["status"] = r.Str(11), ["items"] = r.Lng(12) }, w.Ps);
    }
    public static (int Count, double Base, double Vat, double Wht, double Today) PurchaseStats(DateOnly? d1, DateOnly? d2, string kind)
    {
        var w = new W().And("status=@s", ("s", "مسجلة")).From("date", d1).To("date", d2); if (kind != "") w.And("kind=@k", ("k", kind)); using var s = new Sess(); var x = s.All("SELECT COUNT(*),COALESCE(SUM(before_tax),0),COALESCE(SUM(vat),0),COALESCE(SUM(wht),0) FROM purchases" + w.Sql, r => (r.Int(0), R(r.Dbl(1)), R(r.Dbl(2)), R(r.Dbl(3))), w.Ps)[0];
        var t = new W().And("status=@s", ("s", "مسجلة")).And("date=@t", ("t", Today)); if (kind != "") t.And("kind=@k", ("k", kind)); return (x.Item1, x.Item2, x.Item3, x.Item4, R(s.Num("SELECT COALESCE(SUM(before_tax),0) FROM purchases" + t.Sql, t.Ps)));
    }
    public static string PaySupplier(long id, double amount, string user = "", DateOnly? date = null, string method = "نقدي", string? reff = "", string? notes = "")
    {
        amount = R(amount); if (amount <= 0) throw new FinError("اكتب المبلغ"); using var s = new Sess(true); if (s.One("SELECT id FROM suppliers WHERE id=@i", ("i", id)) == null) throw new FinError("اختار المورد"); string num = Next(s, "supplier_payments", "SP", "sp_next");
        s.Insert("supplier_payments", ("number", num), ("date", date ?? Today), ("supplier_id", id), ("amount", amount), ("method", method), ("ref", T(reff)), ("notes", T(notes)), ("status", "مسجل"), ("cancel_reason", ""), ("created_by", user), ("created_at", DateTime.Now)); string sn = s.One("SELECT name FROM suppliers WHERE id=@i", ("i", id)) as string ?? ""; s.Commit(); Audit("دفعة لمورد", num, $"{sn} — {M(amount)} — {method}", user); return num;
    }
    /// <summary>كشف المورد محاسبيًا: الفاتورة دائن (علينا) والدفعة مدين (دفعنا) — زي الأستاذ العام (قرار المستخدم 1-1-2027). الرصيد الموجب = علينا للمورد.</summary>
    public static List<Row> SupplierStatement(long sid, DateOnly? d1 = null, DateOnly? d2 = null)
    {
        var rows = Purchases(d1, d2, "", sid).Where(p => p.S("status") == "مسجلة").Select(p => new Row { ["date"] = p.Dt("date"), ["ref"] = p.S("number"), ["desc"] = $"فاتورة شراء ({p.L("items")} صنف)" + (p.S("ref") != "" ? $" — {p.S("ref")}" : ""), ["debit"] = 0.0, ["credit"] = p.D("total") }).ToList();
        var w = new W().And("status=@s", ("s", "مسجل")).And("supplier_id=@i", ("i", sid)).From("date", d1).To("date", d2); using (var s = new Sess()) rows.AddRange(s.All("SELECT date,number,method,amount FROM supplier_payments" + w.Sql, r => new Row { ["date"] = Date(r, 0), ["ref"] = r.Str(1), ["desc"] = $"دفعة للمورد ({r.Str(2)})", ["debit"] = r.Dbl(3), ["credit"] = 0.0 }, w.Ps));
        rows = rows.OrderBy(r => r.Dt("date")).ThenBy(r => r.S("ref"), StringComparer.Ordinal).ToList(); double bal; if (d1 is DateOnly a) bal = SupplierBalance(sid, a.AddDays(-1)); else using (var so = new Sess()) bal = R(so.Num("SELECT opening FROM suppliers WHERE id=@i", ("i", sid)));   // «كل التواريخ» بتبدأ من الرصيد الافتتاحي (كانت بتبدأ من صفر والكشف يطلع غير الدليل وغير الميزان)
        var o = new List<Row> { new() { ["date"] = d1 ?? (rows.Count > 0 ? rows[0].Dt("date") : Today), ["ref"] = "", ["desc"] = "رصيد أول المدة", ["debit"] = 0.0, ["credit"] = 0.0, ["bal"] = bal } };
        foreach (var r in rows) { bal = R(bal + r.D("credit") - r.D("debit")); r["bal"] = bal; o.Add(r); } return o;
    }

    // ------------------------------------------------------------------ نموذج 41 واليومية الشهرية
    public static readonly string[] Quarters = { "الربع الأول (يناير - فبراير - مارس)", "الربع الثاني (أبريل - مايو - يونيو)", "الربع الثالث (يوليو - أغسطس - سبتمبر)", "الربع الرابع (أكتوبر - نوفمبر - ديسمبر)" };
    static List<Row> PurPeriod(DateOnly a, DateOnly b, bool whtOnly)
    {
        int n = 0; using var s = new Sess(); return s.All("SELECT p.kind,p.number,p.ref,p.date,x.name,x.tax_id,p.supplier_tax,p.deal_type,p.before_tax,p.vat,p.wht_rate,p.wht,p.total FROM purchases p JOIN suppliers x ON x.id=p.supplier_id WHERE p.status=@s AND p.date>=@a AND p.date<=@b" + (whtOnly ? " AND p.wht>0" : "") + " ORDER BY p.date,p.id", r => new Row {
            ["n"] = ++n, ["kind"] = r.Str(0), ["number"] = r.Str(1), ["invoice"] = r.Str(2) != "" ? r.Str(2) : r.Str(1), ["date"] = Date(r, 3), ["supplier"] = r.Str(4), ["tax_no"] = whtOnly && r.Str(6) == "" ? r.Str(5) : r.Str(6), ["deal_type"] = r.Str(7), ["base"] = R(r.Dbl(8)), ["vat"] = R(r.Dbl(9)), ["rate"] = r.Dbl(10), ["wht"] = R(r.Dbl(11)), ["tax"] = R(r.Dbl(11)), ["net"] = R(r.Dbl(12)) }, ("s", "مسجلة"), ("a", a), ("b", b));
    }
    static Row Tot(List<Row> rows) { var t = new Row { ["count"] = rows.Count }; foreach (var k in new[] { "base", "vat", "wht", "net", "tax" }) t[k] = R(rows.Sum(r => r.D(k))); return t; }
    public static (List<Row> Rows, Row Totals) Form41(int year, int q) { var a = new DateOnly(year, q * 3 - 2, 1); var r = PurPeriod(a, a.AddMonths(3).AddDays(-1), true); return (r, Tot(r)); }
    public static (List<Row> Rows, Row Totals) MonthlyPurchases(int year, int month) { var a = new DateOnly(year, month, 1); var r = PurPeriod(a, a.AddMonths(1).AddDays(-1), false); return (r, Tot(r)); }

    // ------------------------------------------------------------------ الحقول الإضافية (custom_fields.py)
    public sealed record CfDef(string Label, bool IsList, string[] Choices);
    public static List<CfDef> CfDefs(string entity)
    {
        var o = new List<CfDef>();
        try
        {
            var raw = Setting("cf_" + entity); if (raw == "") return o; using var doc = System.Text.Json.JsonDocument.Parse(raw);
            foreach (var x in doc.RootElement.EnumerateArray())
                if (x.ValueKind == System.Text.Json.JsonValueKind.String) o.Add(new(T(x.GetString()), false, Array.Empty<string>()));
                else o.Add(new(T(x.GetProperty("label").GetString()), x.TryGetProperty("type", out var t) && t.GetString() == "list", x.TryGetProperty("choices", out var c) && c.ValueKind == System.Text.Json.JsonValueKind.Array ? c.EnumerateArray().Select(v => v.ToString()).ToArray() : Array.Empty<string>()));
        }
        catch { }
        return o.Where(d => d.Label != "").ToList();
    }
    static Dictionary<string, string> CfParse(string raw) { try { using var d = System.Text.Json.JsonDocument.Parse(raw == "" ? "{}" : raw); return d.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ToString()); } catch { return new(); } }
    /// <summary>قيم الحقول لكل سجل: id → (الاسم → القيمة).</summary>
    public static Dictionary<long, Dictionary<string, string>> CfValues(string entity, string table)
    {
        var defs = CfDefs(entity); if (defs.Count == 0) return new(); using var s = new Sess();
        return s.All($"SELECT id,extra FROM {table}", r => (r.Lng(0), CfParse(r.Str(1)))).ToDictionary(x => x.Item1, x => defs.ToDictionary(d => d.Label, d => x.Item2.GetValueOrDefault($"{entity}:{d.Label}") ?? x.Item2.GetValueOrDefault(d.Label, "")));
    }
    public static void CfSave(string entity, string table, long id, Dictionary<string, string> vals)
    {
        if (vals.Count == 0) return; using var s = new Sess(true); var ex = CfParse(s.One($"SELECT extra FROM {table} WHERE id=@i", ("i", id)) as string ?? "");
        foreach (var (k, v) in vals) if (T(v) != "") ex[$"{entity}:{k}"] = T(v); else ex.Remove($"{entity}:{k}");
        s.Exec($"UPDATE {table} SET extra=@x WHERE id=@i", ("x", System.Text.Json.JsonSerializer.Serialize(ex, new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })), ("i", id)); s.Commit();
    }
}
