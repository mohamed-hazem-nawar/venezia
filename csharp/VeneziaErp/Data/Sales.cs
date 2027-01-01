using System.Globalization;
using System.Text.Json;
using VeneziaErp.Logic;

namespace VeneziaErp.Data;

/// <summary>دورة المبيعات (محلي/نقدي/تصدير) — نقل sales/cycle.py وفواتير sales/services.py بنفس الحالات والترقيم والمعادلات، ومعاملاتها كلها في حركة واحدة.</summary>
public static partial class Fin
{
    public static partial class Sa
    {
        public const string PDraft = "مسودة", PPend = "بانتظار الاعتماد", POk = "معتمد", PRej = "مرفوض", PPart = "مصروف جزئي", PDone = "مصروف بالكامل", PCan = "ملغى";
        public const string DIssued = "بانتظار إذن التسليم والفاتورة", DWait = "بانتظار الخروج", DOut = "خرجت", DFix = "مرتجع للمبيعات للتعديل", DOk = "معتمد للفوترة", DInv = "تمت الفوترة", DCan = "ملغى";
        public static readonly string[] SaleTypes = { "بيع عادي", "دعاية وإعلان", "عينات" }, ExportTypes = { "تجاري عادي", "دعاية وعينات مجانية" }, Sorts = { "أول", "ثاني", "تجاري", "رابع" }, PStates = { PDraft, PPend, POk, PRej, PPart, PDone, PCan };
        public const int Evening = 15; static double Q2(double x) => Services.R2(x); static string Ch(string c) => c switch { "cash" => "نقدي", "export" => "تصدير", _ => "محلي" };
        static string Pre(Sess s, string key, string def) => s.One("SELECT value FROM settings WHERE [key]=@k", ("k", key)) is string v && v != "" ? v : def;
        /// <summary>عدّاد بقفل صفّه — بيعدّي أي رقم مستخدم.</summary>
        static string No(Sess s, string table, string col, string prefix, string key)
        {
            string hint = Db.IsMssql ? " WITH (UPDLOCK, HOLDLOCK)" : ""; int n = int.TryParse(s.One($"SELECT value FROM settings{hint} WHERE [key]=@k", ("k", key)) as string, out var x) ? x : 1;
            while (s.One($"SELECT MIN(id) FROM {table} WHERE {col}=@n", ("n", $"{prefix}{n}")) != null) n++; PutSetting(s, key, (n + 1).ToString()); return $"{prefix}{n}";
        }
        /// <summary>سجل الحركات بأرقام المستندات (audit.install) — بعد ما الحركة تتحفظ.</summary>
        static void Log(string action, string table, IEnumerable<long> ids, string user, string det = "") { var l = ids.ToList(); string t = ""; try { using var s = new Sess(); t = string.Join("، ", s.All($"SELECT number FROM {table} WHERE id IN {In(l.Take(20))} ORDER BY id", r => r.Str(0))) + (l.Count > 20 ? $" (+{l.Count - 20})" : ""); } catch { } Audit(action, t, det, user); }
        static int Lg(int n, string action, string table, IEnumerable<long> ids, string user, string det = "") { if (n > 0) Log(action, table, ids, user, det != "" ? det : $"العدد: {n}"); return n; }
        static long DefWh(Sess s) => Convert.ToInt64(s.One("SELECT MIN(id) FROM warehouses WHERE active=1") ?? 1L);
        /// <summary>التصدير بيصرف من «مخزن التصدير»، والمحلي والنقدي من الإنتاج التام.</summary>
        static long ChWh(Sess s, string ch) => ch == "export" && s.One("SELECT MIN(id) FROM warehouses WHERE kind=@k", ("k", "export")) is { } x and not DBNull ? Convert.ToInt64(x) : DefWh(s);
        static string In(IEnumerable<long> ids) { var l = ids.Distinct().ToList(); return l.Count == 0 ? "(-1)" : "(" + string.Join(",", l) + ")"; }

        // ------------------------------------------------------------------ التصاريح
        const string PM = "id:i number date:d customer customer_id:i governorate status boxes:n meters:n subtotal:n discount:n vat:n total:n payment created_by created_at:t submitted_at:t approved_by approved_at:t reject_reason channel sale_type currency rate:n country agent_code wh:b released_by released_at:t notes extra";
        const string PS = "SELECT p.id,p.number,p.date,c.name,p.customer_id,c.governorate,p.status,p.boxes,p.meters,p.subtotal,p.discount,p.vat,p.total,p.payment,p.created_by,p.created_at,p.submitted_at,p.approved_by,p.approved_at,p.reject_reason,p.channel,p.sale_type,p.currency,p.rate,c.country,c.old_code,p.wh_released,p.released_by,p.released_at,p.notes,p.extra FROM permits p JOIN customers c ON c.id=p.customer_id";
        static Row PFix(Row r) { r["before_tax"] = Q2(r.D("subtotal") - r.D("discount")); r["channel_name"] = Ch(r.S("channel")); if (r.S("sale_type") == "") r["sale_type"] = "بيع عادي"; if (r.D("rate") == 0) r["rate"] = 1.0; r["total_egp"] = Q2(r.D("total") * r.D("rate")); return r; }
        public static List<Row> Permits(DateOnly? d1 = null, DateOnly? d2 = null, string status = "", string q = "", string channel = "local", bool? evening = null, string[]? statuses = null, bool? released = null)
        {
            var w = new W().From("p.date", d1).To("p.date", d2).Like(T(q), "p.number", "c.name", "c.nickname"); if (channel != "") w.And("p.channel=@ch", ("ch", channel)); if (status != "") w.And("p.status=@st", ("st", status));
            if (statuses != null) w.And("p.status IN (" + string.Join(",", statuses.Select((_, i) => "@s" + i)) + ")", statuses.Select((x, i) => ("s" + i, (object?)x)).ToArray()); if (released is bool b) w.And("p.wh_released=@rl", ("rl", b));
            using var s = new Sess(); var l = Rs(s, PM, PS + w.Sql + " ORDER BY p.id DESC", w.Ps).Select(PFix).ToList(); return evening is bool e ? l.Where(r => IsEvening(r) == e).ToList() : l;
        }
        public static DateTime? SentAt(Row r) => r["submitted_at"] as DateTime? ?? r["created_at"] as DateTime?; public static bool IsEvening(Row r) => SentAt(r) is DateTime t && t.Hour >= Evening;
        public static (int Total, int Draft, int Pending, int Approved, double Boxes, double Meters) PermitStats(string channel)
        {
            using var s = new Sess(); var by = s.All("SELECT status,COUNT(*) FROM permits WHERE channel=@c GROUP BY status", r => (S: r.Str(0), N: (int)r.Lng(1)), ("c", channel)).ToDictionary(x => x.S, x => x.N); int N(params string[] k) => k.Sum(x => by.GetValueOrDefault(x));
            var t = s.All("SELECT COALESCE(SUM(boxes),0),COALESCE(SUM(meters),0) FROM permits WHERE channel=@c AND date=@d AND status<>@x", r => (r.Dbl(0), r.Dbl(1)), ("c", channel), ("d", Today), ("x", PCan))[0]; return (by.Values.Sum(), N(PDraft), N(PPend), N(POk, PPart, PDone), Q2(t.Item1), Q2(t.Item2));
        }
        const string PLM = "id:i no:i item_id:i code description size sorting color tone mpb:n boxes:n qty:n unit_price:n discount_pct:n net:n vat_rate:n vat:n total:n delivered_boxes:n delivered_qty:n";
        static List<Row> PLines(Sess s, long id) => Rs(s, PLM, "SELECT id,line_no,item_id,code,description,size,sorting,color,tone,m_per_box,boxes,qty,unit_price,discount_pct,net,vat_rate,vat,total,delivered_boxes,delivered_qty FROM permit_lines WHERE permit_id=@i ORDER BY line_no", ("i", id));
        public static (Row P, List<Row> Lines) Permit(long id) { using var s = new Sess(); return (Rs(s, PM, PS + " WHERE p.id=@i", ("i", id)).Select(PFix).FirstOrDefault() ?? throw new FinError("التصريح مش موجود"), PLines(s, id)); }

        public sealed class Line { public long ItemId, Id; public string Code = "", Gs1 = "", Description = "", Size = "", Sorting = "", Color = "", Tone = ""; public double Mpb, Boxes, Qty, Price, Disc, Vat = 14; }
        static Services.LineCalc Calc(Line l) => Services.CalcLine(l.Qty, l.Price, l.Disc, l.Vat);
        public static (Services.Totals T, double Boxes, double Meters) Totals(IEnumerable<Line> lines) { var l = lines.Where(x => x.Code != "" && x.Qty > 0).ToList(); return (Services.CalcTotals(l.Select(Calc)), Q2(l.Sum(x => x.Boxes)), Q2(l.Sum(x => x.Qty))); }

        /// <summary>أرقام السطر المستحيلة بتتوقف قبل الحفظ (سعر بالسالب، خصم برّه 0–100%).</summary>
        static void CheckLines(IEnumerable<Line> l) { foreach (var x in l) { if (x.Price < 0) throw new FinError($"الصنف {x.Code}: السعر ماينفعش بالسالب"); if (x.Disc < 0 || x.Disc > 100) throw new FinError($"الصنف {x.Code}: الخصم لازم يكون من 0 لـ 100% (مكتوب {x.Disc:0.##})"); } }
        public static (long Id, string Number, string Status) SavePermit(long id, DateOnly date, long customer, string payment, string saleType, string notes, string channel, double rate, List<Line> lines, bool submit, string user, Dictionary<string, string>? extra = null, string? seen = null)
        {
            if (customer == 0) throw new FinError("اختار العميل"); var clean = lines.Where(l => T(l.Code) != "").ToList(); foreach (var l in clean) { if (l.Qty == 0) l.Qty = Cycle.M2(l.Boxes, l.Mpb); l.Qty = Services.R3(l.Qty); }
            clean = clean.Where(l => l.Qty > 0).ToList(); if (clean.Count == 0) throw new FinError("التصريح فاضي — ضيف صنف بعدد كراتين"); CheckLines(clean);
            using var s = new Sess(true); bool ex = channel == "export";
            var c = clean.Select(Calc).ToList(); var t = Services.CalcTotals(c); double bx = Q2(clean.Sum(l => l.Boxes)), mt = Q2(clean.Sum(l => l.Qty)); string number, js = extra == null ? "" : JsonSerializer.Serialize(extra.Where(x => x.Value != "").ToDictionary(x => x.Key, x => x.Value), new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            if (js == "{}") js = ""; DateTime now = DateTime.Now; string st = submit ? PPend : PDraft; object? sent = submit ? now : null;
            if (id != 0)
            {
                var o = s.All("SELECT number,status FROM permits WHERE id=@i", r => (N: r.Str(0), S: r.Str(1)), ("i", id)).FirstOrDefault(); if (o.S is not (PDraft or PRej)) throw new FinError($"التصريح حالته «{o.S}» — مينفعش يتعدّل"); number = o.N; Same(s, "permits", id, seen);
                s.Exec("UPDATE delivery_lines SET permit_line_id=NULL WHERE permit_line_id IN (SELECT id FROM permit_lines WHERE permit_id=@i)", ("i", id)); s.Exec("DELETE FROM permit_lines WHERE permit_id=@i", ("i", id));
                s.Exec("UPDATE permits SET date=@d,customer_id=@c,payment=@p,notes=@n,channel=@ch,sale_type=@sa,currency=@cu,rate=@r,status=@st,reject_reason='',subtotal=@a,discount=@b,vat=@v,total=@t,boxes=@bx,meters=@m" + (submit ? ",submitted_at=@at" : "") + (extra != null ? ",extra=@ex" : "") + " WHERE id=@i",
                    ("d", date), ("c", customer), ("p", payment), ("n", notes), ("ch", channel), ("sa", saleType), ("cu", ex ? "USD" : "EGP"), ("r", rate), ("st", st), ("a", t.Subtotal), ("b", t.Discount), ("v", t.Vat), ("t", t.Total), ("bx", bx), ("m", mt), ("at", now), ("ex", js), ("i", id));
            }
            else
            {
                number = No(s, "permits", "number", Pre(s, "pe_prefix", "Pe-"), "pe_next");
                id = s.Insert("permits", ("number", number), ("date", date), ("customer_id", customer), ("channel", channel), ("payment", payment), ("sale_type", saleType == "" ? "بيع عادي" : saleType), ("extra", js), ("currency", ex ? "USD" : "EGP"), ("rate", rate == 0 ? 1 : rate), ("status", st), ("notes", notes), ("subtotal", t.Subtotal), ("discount", t.Discount), ("vat", t.Vat), ("total", t.Total), ("boxes", bx), ("meters", mt), ("created_by", user), ("created_at", now), ("submitted_at", sent), ("approved_by", ""), ("approved_at", null), ("reject_reason", ""), ("wh_released", false), ("released_by", ""), ("released_at", null));
            }
            for (int i = 0; i < clean.Count; i++) { var l = clean[i]; s.Insert("permit_lines", ("permit_id", id), ("line_no", i + 1), ("item_id", l.ItemId == 0 ? null : l.ItemId), ("code", T(l.Code)), ("description", l.Description), ("size", l.Size), ("sorting", l.Sorting), ("color", l.Color), ("tone", T(l.Tone)), ("m_per_box", l.Mpb), ("boxes", l.Boxes), ("qty", l.Qty), ("unit_price", l.Price), ("discount_pct", l.Disc), ("net", c[i].Net), ("vat_rate", l.Vat), ("vat", c[i].Vat), ("total", c[i].Total), ("delivered_boxes", 0.0), ("delivered_qty", 0.0)); }
            s.Commit(); Log("حفظ تصريح", "permits", new[] { id }, user, (submit ? "إرسال للاعتماد — " : "") + $"{clean.Count} صنف"); return (id, number, st);
        }
        static int Set(string table, IEnumerable<long> ids, string from, string set, params (string, object?)[] ps) { using var s = new Sess(true); int n = s.Exec($"UPDATE {table} SET {set} WHERE id IN {In(ids)} AND {from}", ps); s.Commit(); return n; }
        public static int Submit(IEnumerable<long> ids) => Set("permits", ids, "status IN (@a,@b)", "status=@s,submitted_at=@t", ("a", PDraft), ("b", PRej), ("s", PPend), ("t", DateTime.Now));
        public static int Instant(IEnumerable<long> ids, string user) => Lg(Set("permits", ids, "status IN (@a,@b,@c)", "status=@s,submitted_at=COALESCE(submitted_at,@t),approved_by=@u,approved_at=@t,reject_reason=''", ("a", PDraft), ("b", PRej), ("c", PPend), ("s", POk), ("t", DateTime.Now), ("u", user)), "اعتماد فوري لتصريح", "permits", ids, user);
        public static List<Row> OverCredit(IEnumerable<long> ids)
        {
            var o = new List<Row>(); var extra = new Dictionary<long, double>(); List<Row> ps; using (var s = new Sess()) ps = Rs(s, PM, PS + $" WHERE p.id IN {In(ids)} AND p.status=@s AND p.payment=@p ORDER BY p.id", ("s", PPend), ("p", "آجل"));
            foreach (var p in ps)
            {
                long c = p.L("customer_id"); var (bal, lim) = CustomerBalance(c); if (lim == 0) continue; if (!extra.ContainsKey(c)) { using var s = new Sess(); extra[c] = s.Num("SELECT COALESCE(SUM(total),0) FROM permits WHERE customer_id=@c AND status IN (@a,@b) AND payment=@p", ("c", c), ("a", POk), ("b", PPart), ("p", "آجل")); }
                double after = bal + extra[c] + p.D("total"); extra[c] += p.D("total"); if (after > lim + .01) o.Add(new Row { ["id"] = p.L("id"), ["number"] = p.S("number"), ["customer"] = p.S("customer"), ["limit"] = lim, ["after"] = Q2(after) });
            }
            return o;
        }
        public static string OverText(List<Row> l) => string.Join("\n", l.Select(o => $"• {o.S("number")} — {o.S("customer")}: الحد {M(o.D("limit"))} والرصيد هيبقى {M(o.D("after"))}"));
        public static int Approve(IEnumerable<long> ids, string user, bool over = false)
        {
            var l = ids.ToList(); var x = OverCredit(l); if (x.Count > 0 && !over) throw new FinError("التصاريح دي بتعدّي حد ائتمان العميل ومحتاجة موافقة صاحب الصلاحية:\n" + OverText(x));
            return Lg(Set("permits", l, "status=@a", "status=@s,approved_by=@u,approved_at=@t", ("a", PPend), ("s", POk), ("u", user), ("t", DateTime.Now)), "اعتماد تصاريح", "permits", l, user, x.Count > 0 ? "فوق حد الائتمان (بصلاحية)" : "");
        }
        static bool Delivered(Sess s, long id) => s.Num("SELECT COUNT(*) FROM deliveries WHERE permit_id=@i AND status<>@c", ("i", id), ("c", DCan)) > 0;
        public static void Reject(long id, string reason, string user)
        { using var s = new Sess(true); var st = s.One("SELECT status FROM permits WHERE id=@i", ("i", id)) as string; if (st is not (PPend or POk)) throw new FinError($"التصريح حالته «{st}»"); if (Delivered(s, id)) throw new FinError("التصريح اتصرف عليه — مينفعش يترفض"); s.Exec("UPDATE permits SET status=@s,reject_reason=@r,approved_by=@u,approved_at=@t WHERE id=@i", ("s", PRej), ("r", Cut(T(reason), 300)), ("u", user), ("t", DateTime.Now), ("i", id)); s.Commit(); Log("رفض تصريح", "permits", new[] { id }, user, $"السبب: {T(reason)}"); }
        public static int Direct(IEnumerable<long> ids, string user) => Lg(Set("permits", ids, "status IN (@a,@b) AND wh_released=0", "wh_released=1,released_by=@u,released_at=@t", ("a", POk), ("b", PPart), ("u", user), ("t", DateTime.Now)), "توجيه للمخزن", "permits", ids, user);

        // ------------------------------------------------------------------ إذون المخزن والتسليم
        static readonly string[] Ship = { "container", "port_loading", "port_discharge", "net_weight", "gross_weight", "stands", "pallets" };
        public static readonly (string K, string Label)[] ShipFields = { ("container", "الحاوية / Container"), ("port_loading", "ميناء الشحن / Port of Loading"), ("port_discharge", "ميناء الوصول / Port of Discharge"), ("net_weight", "الوزن الصافي / N.W"), ("gross_weight", "الوزن القائم / G.W"), ("stands", "الستاندات / Stands"), ("pallets", "البالتات / Pallets") };
        const string DM = "id:i number cp_number permit channel permit_id:i date:d customer governorate tax_id status boxes:n meters:n subtotal:n discount:n vat:n total:n car driver created_by created_at:t exit_by exit_at:t reviewed_by reviewed_at:t review_notes invoice invoice_id:i trailer rep country driver_phone currency rate:n notes container port_loading port_discharge net_weight gross_weight stands pallets p_by p_at:t a_by a_at:t r_by r_at:t inv_date:d inv_total:n inv_boxes:n inv_qty:n qw:i mw:i";
        static string QL => (Db.IsMssql ? "N" : "") + $"'{QWait}'"; static string QL2 => (Db.IsMssql ? "N" : "") + $"'{QDone}'";
        static string DS => "SELECT d.id,d.number,d.cp_number,p.number,p.channel,d.permit_id,d.date,c.name,c.governorate,c.tax_id,d.status,d.boxes,d.meters,d.subtotal,d.discount,d.vat,d.total,d.car,d.driver,d.created_by,d.created_at,d.exit_by,d.exit_at,d.reviewed_by,d.reviewed_at,d.review_notes,COALESCE(i.number,''),d.invoice_id,d.trailer,d.rep,d.country,d.driver_phone,p.currency,p.rate,d.notes,d.container,d.port_loading,d.port_discharge,d.net_weight,d.gross_weight,d.stands,d.pallets,p.created_by,p.created_at,p.approved_by,p.approved_at,p.released_by,p.released_at,i.date,COALESCE(i.total,0),(SELECT COALESCE(SUM(x.boxes),0) FROM invoice_lines x WHERE x.invoice_id=d.invoice_id),(SELECT COALESCE(SUM(x.qty),0) FROM invoice_lines x WHERE x.invoice_id=d.invoice_id),(SELECT COUNT(*) FROM qty_requests z WHERE z.delivery_id=d.id AND z.decided_at IS NULL AND z.status="+QL+"),(SELECT COUNT(*) FROM qty_requests z WHERE z.delivery_id=d.id AND z.status IN ("+QL+","+QL2+") AND z.mgr IN ('','no')) FROM deliveries d JOIN permits p ON p.id=d.permit_id JOIN customers c ON c.id=d.customer_id LEFT JOIN invoices i ON i.id=d.invoice_id";
        static Row DFixRow(Row r) { r["before_tax"] = Q2(r.D("subtotal") - r.D("discount")); r["channel_name"] = Ch(r.S("channel")); if (r.D("rate") == 0) r["rate"] = 1.0; r["inv_diff"] = r["invoice_id"] != null && (Math.Abs(r.D("inv_total") - r.D("total")) >= .01 || Math.Abs(r.D("inv_boxes") - r.D("boxes")) >= .001); return r; }
        public static List<Row> Deliveries(DateOnly? d1 = null, DateOnly? d2 = null, string status = "", string q = "", string[]? statuses = null, string channel = "local")
        {
            var w = new W().From("d.date", d1).To("d.date", d2).Like(T(q), "d.number", "d.cp_number", "p.number", "c.name", "d.car", "d.driver", "COALESCE(i.number,'')"); if (channel != "") w.And("p.channel=@ch", ("ch", channel)); if (status != "") w.And("d.status=@st", ("st", status));
            if (statuses != null) w.And("d.status IN (" + string.Join(",", statuses.Select((_, i) => "@s" + i)) + ")", statuses.Select((x, i) => ("s" + i, (object?)x)).ToArray()); using var s = new Sess(); return Rs(s, DM, DS + w.Sql + " ORDER BY d.id DESC", w.Ps).Select(DFixRow).ToList();
        }
        public static (Row D, List<Row> Lines) Delivery(long id)
        { using var s = new Sess(); return (Rs(s, DM, DS + " WHERE d.id=@i", ("i", id)).Select(DFixRow).FirstOrDefault() ?? throw new FinError("الإذن مش موجود"), Rs(s, "id:i no:i item_id:i code description size sorting color tone mpb:n boxes:n qty:n unit_price:n total:n discount_pct:n", "SELECT id,line_no,item_id,code,description,size,sorting,color,tone,m_per_box,boxes,qty,unit_price,total,discount_pct FROM delivery_lines WHERE delivery_id=@i ORDER BY line_no", ("i", id))); }
        public static Dictionary<string, int> DStats(DateOnly? d1 = null, DateOnly? d2 = null, string channel = "local")
        { var w = new W().And("d.status<>@x", ("x", DCan)).From("d.date", d1).To("d.date", d2); if (channel != "") w.And("p.channel=@ch", ("ch", channel)); using var s = new Sess(); return s.All("SELECT d.status,COUNT(*) FROM deliveries d JOIN permits p ON p.id=d.permit_id" + w.Sql + " GROUP BY d.status", r => (r.Str(0), (int)r.Lng(1)), w.Ps).ToDictionary(x => x.Item1, x => x.Item2); }
        /// <summary>رصيد الصنف م² في مخزن الإنتاج التام اللي بيتصرف منه (كان بيجمع كل المخازن).</summary>
        /// <summary>التصدير: الأصناف اللي رصيدها في مخزن التصدير أقل من المطلوب صرفه.</summary>
        public static List<string> CpsShort(IEnumerable<long> permits)
        {
            Fin.EnsureWarehouses(); using var s = new Sess(); long w = ChWh(s, "export"); var need = new Dictionary<long, (string C, double B)>(); foreach (long p in permits) foreach (var l in PLines(s, p)) { long it = l.L("item_id"); if (it == 0) continue; var o = need.GetValueOrDefault(it); need[it] = (l.S("code"), o.B + Math.Max(0, l.D("boxes") - l.D("delivered_boxes"))); }
            var r = new List<string>(); foreach (var (it, n) in need) { double b = s.Num("SELECT COALESCE(SUM(boxes),0) FROM stock_moves WHERE item_id=@i AND warehouse_id=@w", ("i", it), ("w", w)); if (n.B > b + .001) r.Add($"{n.C}: المطلوب {n.B:0.##} والرصيد {b:0.##} كرتونة"); } return r;
        }
        public static double ItemBalance(long item) { using var s = new Sess(); return Q2(s.Num("SELECT COALESCE(SUM(m.qty),0) FROM stock_moves m JOIN warehouses w ON w.id=m.warehouse_id WHERE w.kind=@k AND m.item_id=@i", ("k", "finished"), ("i", item))); }

        public sealed record Car(string No = "", string Driver = "", string Phone = "", string Notes = "", string Trailer = "", string Rep = "", string Country = "");
        static long Issue(Sess s, long permit, Dictionary<long, double> boxes, Dictionary<long, string> tones, Car k, string cp, string user)
        {
            var p = s.All("SELECT number,status,customer_id,channel FROM permits WHERE id=@i", r => (N: r.Str(0), S: r.Str(1), C: r.Lng(2), Ch: r.Str(3)), ("i", permit)).FirstOrDefault(); if (p.S is not (POk or PPart)) throw new FinError($"التصريح حالته «{p.S}» — لازم يكون معتمد من الحسابات");
            var inp = PLines(s, permit).Select(l => new Cycle.DeliveryLineInput { LineId = l.L("id"), ItemId = l.L("item_id"), Code = l.S("code"), Description = l.S("description"), Size = l.S("size"), Sorting = l.S("sorting"), Color = l.S("color"), Tone = tones.TryGetValue(l.L("id"), out var tn) && T(tn) != "" ? T(tn) : l.S("tone"), MPerBox = l.D("mpb"), Boxes = l.D("boxes"), Qty = l.D("qty"), DeliveredBoxes = l.D("delivered_boxes"), DeliveredQty = l.D("delivered_qty"), UnitPrice = l.D("unit_price"), DiscountPct = l.D("discount_pct"), VatRate = l.D("vat_rate"), DispenseBoxes = boxes.GetValueOrDefault(l.L("id")) }).ToList();
            Cycle.DeliveryBuild b; try { b = Cycle.BuildDelivery(inp); } catch (Cycle.CycleError e) { throw new FinError(e.Message); }
            string num = No(s, "deliveries", "number", Pre(s, "de_prefix", "De-"), "de_next"); if (cp == "") cp = No(s, "deliveries", "cp_number", Pre(s, "cp_prefix", "CP-"), "cp_next"); long wh = ChWh(s, p.Ch); var now = DateTime.Now;
            long id = s.Insert("deliveries", ("number", num), ("cp_number", cp), ("permit_id", permit), ("customer_id", p.C), ("warehouse_id", wh), ("date", Today), ("car", k.No), ("driver", k.Driver), ("driver_phone", k.Phone), ("trailer", k.Trailer), ("rep", k.Rep), ("country", k.Country), ("container", ""), ("port_loading", ""), ("port_discharge", ""), ("net_weight", ""), ("gross_weight", ""), ("stands", ""), ("pallets", ""), ("notes", k.Notes), ("status", DIssued), ("subtotal", b.Subtotal), ("discount", b.Discount), ("vat", b.Vat), ("total", b.Total), ("boxes", b.Boxes), ("meters", b.Meters), ("created_by", user), ("created_at", now), ("exit_by", ""), ("exit_at", null), ("reviewed_by", ""), ("reviewed_at", null), ("review_notes", ""), ("invoice_id", null));
            int i = 0; foreach (var l in b.Lines)
            {
                s.Insert("delivery_lines", ("delivery_id", id), ("permit_line_id", l.PermitLineId), ("line_no", ++i), ("item_id", l.ItemId == 0 ? null : l.ItemId), ("code", l.Code), ("description", l.Description), ("size", l.Size), ("sorting", l.Sorting), ("color", l.Color), ("tone", l.Tone), ("m_per_box", l.MPerBox), ("boxes", l.Boxes), ("qty", l.Qty), ("unit_price", l.UnitPrice), ("discount_pct", l.DiscountPct), ("net", l.Net), ("vat_rate", l.VatRate), ("vat", l.Vat), ("total", l.Total));
                s.Exec("UPDATE permit_lines SET delivered_boxes=@b,delivered_qty=@q WHERE id=@i", ("b", l.NewDeliveredBoxes), ("q", l.NewDeliveredQty), ("i", l.PermitLineId)); if (l.ItemId != 0) Move(s, Today, l.ItemId, wh, -l.Qty, -l.Boxes, "صرف تسليم", $"{cp} / {num} / {p.N}", user);
            }
            s.Exec("UPDATE permits SET status=@s WHERE id=@i", ("s", b.PermitStatus), ("i", permit)); return id;
        }
        static void Move(Sess s, DateOnly d, long item, long wh, double qty, double boxes, string kind, string notes, string user, long inv = 0) => s.Insert("stock_moves", ("date", d), ("item_id", item), ("warehouse_id", wh), ("qty", qty), ("boxes", boxes), ("kind", kind), ("invoice_id", inv == 0 ? null : inv), ("notes", Cut(notes, 300)), ("supplier", ""), ("ref_no", ""), ("unit_cost", 0.0), ("created_by", user), ("created_at", DateTime.Now));
        public static long CreateDelivery(long permit, Dictionary<long, double> boxes, Dictionary<long, string> tones, Car k, string user) { using var s = new Sess(true); long id = Issue(s, permit, boxes, tones, k, "", user); s.Commit(); Log("إذن صرف مخزن", "deliveries", new[] { id }, user, $"عربية {k.No} سواق {k.Driver}"); return id; }

        // ------------------------------------------------------------------ CPS (التصدير)
        /// <summary>إذن مخزن تصدير موحد: كل التصاريح في حركة واحدة — يا كلهم يا ولا واحد.</summary>
        public static (string Cps, List<long> Ids) CreateCps(List<long> permits, Car k, string user)
        {
            if (permits.Count == 0) throw new FinError("اختار تصريح تصدير واحد على الأقل"); using var s = new Sess(true);
            var bad = s.All($"SELECT number FROM permits WHERE id IN {In(permits)} AND (channel<>@c OR status NOT IN (@a,@b))", r => r.Str(0), ("c", "export"), ("a", POk), ("b", PPart)); if (bad.Count > 0) throw new FinError("التصاريح دي مش تصدير معتمد جاهز للصرف: " + string.Join("، ", bad));
            string cps = No(s, "deliveries", "cp_number", "CPS-", "cps_next"); var ids = permits.Select(p => Issue(s, p, PLines(s, p).ToDictionary(l => l.L("id"), l => Math.Max(0, Q2(l.D("boxes") - l.D("delivered_boxes")))), new(), k, cps, user)).ToList(); s.Commit(); Log("إذن مخزن تصدير CPS", "permits", permits, user, cps); return (cps, ids);
        }
        public static List<Row> CpsList(string q = "", string status = "")
        {
            var o = new List<Row>(); foreach (var g in Deliveries(null, null, "", q, null, "export").Where(r => r.S("status") != DCan).GroupBy(r => r.S("cp_number")))
            {
                var f = g.First(); var st = g.Select(r => r.S("status")).ToHashSet(); string S(string k) => string.Join(" / ", g.Select(r => r.S(k))); string s = st.Contains(DIssued) ? DIssued : st.Contains(DWait) ? DWait : st.Count == 1 && st.Contains(DInv) ? DInv : DOut; if (status != "" && s != status) continue;
                o.Add(new Row { ["cps"] = g.Key, ["date"] = f["date"], ["permits_txt"] = S("permit"), ["deliveries_txt"] = S("number"), ["customers_txt"] = string.Join(" / ", g.Select(r => r.S("customer")).Distinct()), ["country"] = f.S("country"), ["car"] = f.S("car"), ["trailer"] = f.S("trailer"), ["driver"] = f.S("driver"), ["rep"] = f.S("rep"), ["boxes"] = Q2(g.Sum(r => r.D("boxes"))), ["meters"] = Q2(g.Sum(r => r.D("meters"))), ["total"] = Q2(g.Sum(r => r.D("total"))), ["status"] = s, ["exit_at"] = f["exit_at"], ["invoices"] = string.Join(" / ", g.Select(r => r.S("invoice")).Where(x => x != "")), ["ids"] = g.Select(r => r.L("id")).ToList() });
            }
            return o;
        }
        public static void SaveShipping(long id, Dictionary<string, string> v, string user)
        { using var s = new Sess(true); var st = s.One("SELECT status FROM deliveries WHERE id=@i", ("i", id)) as string ?? throw new FinError("الإذن مش موجود"); if (st is DInv or DCan) throw new FinError("الشحنة خلصت (تم التصريح) — مينفعش تتعدل بياناتها"); foreach (var k in Ship) if (v.TryGetValue(k, out var x)) { if (k is "net_weight" or "gross_weight" && T(x) != "") x = NumOr(T(x), k == "net_weight" ? "الوزن الصافي" : "الوزن القائم").ToString("0.###", System.Globalization.CultureInfo.InvariantCulture); s.Exec($"UPDATE deliveries SET {k}=@v WHERE id=@i", ("v", T(x)), ("i", id)); } s.Commit(); Log("بيانات الشحن والجمارك", "deliveries", new[] { id }, user); }

        // ------------------------------------------------------------------ المراجعة والفواتير
        public static int ReviewOk(IEnumerable<long> ids, string user) { BeforeReview(ids, user); return ReviewOk_(ids, user); }
        static int ReviewOk_(IEnumerable<long> ids, string user) => Lg(Set("deliveries", ids, "status=@a", "status=@s,reviewed_by=@u,reviewed_at=@t", ("a", DOut), ("s", DOk), ("u", user), ("t", DateTime.Now)), "مراجعة — اعتماد", "deliveries", ids, user);
        public static int ReviewBack(IEnumerable<long> ids, string reason, string user) => T(reason) == "" ? throw new FinError("اكتب سبب الرجوع (إيه اللي مش مطابق)") : Lg(Set("deliveries", ids, "status=@a", "status=@s,review_notes=@n,reviewed_by=@u,reviewed_at=@t", ("a", DOut), ("s", DFix), ("n", Cut(T(reason), 300)), ("u", user), ("t", DateTime.Now)), "مراجعة — رجوع للمبيعات", "deliveries", ids, user, $"السبب: {T(reason)}");
        const string ExDone = "status=@a AND permit_id IN (SELECT id FROM permits WHERE channel=@c)";
        public static int ExportOk(IEnumerable<long> ids, string user) { BeforeReview(ids, user); return ExportOk_(ids, user); }
        static int ExportOk_(IEnumerable<long> ids, string user) => Lg(Set("deliveries", ids, ExDone, "reviewed_by=@u,reviewed_at=@t", ("a", DInv), ("c", "export"), ("u", user), ("t", DateTime.Now)), "مراجعة التصدير — مطابقة", "deliveries", ids, user);
        public static int ExportFlag(IEnumerable<long> ids, string note, string user) => T(note) == "" ? throw new FinError("اكتب الملاحظة — إيه اللي مش مطابق") : Lg(Set("deliveries", ids, ExDone, "review_notes=@n,reviewed_by='',reviewed_at=NULL", ("a", DInv), ("c", "export"), ("n", Cut($"⚠ {T(note)} — {user} {DateTime.Now:yyyy-MM-dd HH:mm}", 300))), "مراجعة التصدير — ملاحظة", "deliveries", ids, user, T(note));

        const string DLines = "SELECT line_no,item_id,code,description,size,sorting,color,tone,boxes,qty,unit_price,discount_pct,net,vat_rate,vat,total FROM delivery_lines WHERE delivery_id=@i AND boxes>0 ORDER BY line_no", DLMap = "no:i item_id:i code description size sorting color tone boxes:n qty:n unit_price:n discount_pct:n net:n vat_rate:n vat:n total:n";
        static (string, object?)[] InvHead(string number, DateOnly date, long cust, long? wh, string pay, string st, string notes, Services.Totals t, string user, string kind, long? rf, long? del, string ch, string cur, double rate) => new (string, object?)[] { ("number", number), ("date", date), ("customer_id", cust), ("warehouse_id", wh), ("payment", pay), ("status", st), ("notes", Cut(notes, 400)), ("subtotal", t.Subtotal), ("discount", t.Discount), ("vat", t.Vat), ("total", t.Total), ("created_by", user), ("created_at", DateTime.Now), ("kind", kind), ("ref_invoice_id", rf), ("eta_status", ""), ("eta_uuid", ""), ("eta_submission", ""), ("eta_error", ""), ("eta_env", ""), ("eta_sent_at", null), ("delivery_id", del), ("channel", ch), ("currency", cur), ("rate", rate) };
        static void InvLine(Sess s, long inv, int no, Line l, Services.LineCalc c) => s.Insert("invoice_lines", ("invoice_id", inv), ("line_no", no), ("item_id", l.ItemId == 0 ? null : l.ItemId), ("code", l.Code), ("gs1", l.Gs1), ("description", l.Description), ("size", l.Size), ("sorting", l.Sorting), ("color", l.Color), ("tone", l.Tone), ("boxes", l.Boxes), ("qty", l.Qty), ("unit_price", l.Price), ("discount_pct", l.Disc), ("net", c.Net), ("vat_rate", l.Vat), ("vat", c.Vat), ("total", c.Total));
        static string MakeInvoice(Sess s, long did, string user, string status)
        {
            var d = Rs(s, "number cp customer_id:i wh:i subtotal:n discount:n vat:n total:n permit payment channel currency rate:n", "SELECT d.number,d.cp_number,d.customer_id,d.warehouse_id,d.subtotal,d.discount,d.vat,d.total,p.number,p.payment,p.channel,p.currency,p.rate FROM deliveries d JOIN permits p ON p.id=d.permit_id WHERE d.id=@i", ("i", did))[0]; string ch = d.S("channel");
            string num = ch == "export" ? No(s, "invoices", "number", Pre(s, "exinv_prefix", "E-"), "exinv_next") : ch == "cash" ? No(s, "invoices", "number", Pre(s, "cashinv_prefix", "N-"), "cashinv_next") : No(s, "invoices", "number", Pre(s, "inv_prefix", "A-"), "inv_next");
            long id = s.Insert("invoices", InvHead(num, Today, d.L("customer_id"), d["wh"] as long?, d.S("payment"), status, $"إذن تسليم {d.S("number")} / إذن مخزن {d.S("cp")} / تصريح {d.S("permit")}", new(d.D("subtotal"), d.D("discount"), 0, d.D("vat"), d.D("total")), user, "sale", null, did, ch, d.S("currency") == "" ? "EGP" : d.S("currency"), d.D("rate") == 0 ? 1 : d.D("rate")));
            foreach (var l in Rs(s, DLMap, DLines, ("i", did))) { string g = l.L("item_id") != 0 ? s.One("SELECT gs1 FROM items WHERE id=@i", ("i", l.L("item_id"))) as string ?? "" : ""; InvLine(s, id, (int)l.L("no"), new Line { ItemId = l.L("item_id"), Code = l.S("code"), Gs1 = g, Description = l.S("description"), Size = l.S("size"), Sorting = l.S("sorting"), Color = l.S("color"), Tone = l.S("tone"), Boxes = l.D("boxes"), Qty = l.D("qty"), Price = l.D("unit_price"), Disc = l.D("discount_pct"), Vat = l.D("vat_rate") }, new(0, l.D("net"), l.D("vat"), l.D("total"))); }
            s.Exec("UPDATE deliveries SET invoice_id=@v WHERE id=@i", ("v", id), ("i", did)); QtyDrop(s, did); return num;
        }
        /// <summary>المبيعات: إذن التسليم + الفاتورة (مسودة لحد المراجعة). والراجع من المراجعة بيرجع لها تاني.</summary>
        public static List<string> SalesIssue(IEnumerable<long> ids, string user)
        {
            var o = new List<string>(); using var s = new Sess(true); foreach (var d in s.All($"SELECT d.id,d.status,d.exit_at,d.invoice_id,p.channel FROM deliveries d LEFT JOIN permits p ON p.id=d.permit_id WHERE d.id IN {In(ids)} ORDER BY d.id", r => (I: r.Lng(0), S: r.Str(1), Out: !r.IsDBNull(2) && r.Str(2) != "", V: r.IsDBNull(3) ? 0 : r.Lng(3), Ex: r.Str(4) == "export")))
                if (d.S == DIssued && d.Out && d.Ex) { if (d.V == 0) o.Add(MakeInvoice(s, d.I, user, "نهائية")); s.Exec("UPDATE deliveries SET status=@s WHERE id=@i", ("s", DInv), ("i", d.I)); }      // تصدير خرج من البوابة: الفاتورة البديلة نهائية على طول (مفيش مراجعة ولا بوابة تاني)
                else if (d.S == DIssued) { if (d.V == 0) o.Add(MakeInvoice(s, d.I, user, PDraft)); s.Exec("UPDATE deliveries SET status=@s WHERE id=@i", ("s", d.Out ? DOut : DWait), ("i", d.I)); }
                else if (d.S == DFix) { s.Exec("UPDATE qty_requests SET mgr=@e WHERE delivery_id=@i AND mgr=@n", ("e", ""), ("i", d.I), ("n", "no")); s.Exec("UPDATE deliveries SET status=@s WHERE id=@i", ("s", DOut), ("i", d.I)); o.Add(d.V == 0 ? "" : s.One("SELECT number FROM invoices WHERE id=@i", ("i", d.V)) as string ?? ""); }
            s.Commit(); Log("إصدار إذن التسليم والفاتورة", "deliveries", ids, user, "فواتير: " + string.Join("، ", o)); return o;
        }
        /// <summary>الفاتورة النهائية للإذون المعتمدة من المراجعة.</summary>
        public static List<string> IssueInvoices(string channel, string user)
        {
            var o = new List<string>(); using var s = new Sess(true); foreach (var d in s.All("SELECT d.id,d.invoice_id FROM deliveries d JOIN permits p ON p.id=d.permit_id WHERE d.status=@s AND p.channel=@c ORDER BY d.id", r => (I: r.Lng(0), V: r.IsDBNull(1) ? 0 : r.Lng(1)), ("s", DOk), ("c", channel)))
            { if (MgrBlocks(s, d.I)) continue; if (d.V == 0) o.Add(MakeInvoice(s, d.I, user, "نهائية")); else { s.Exec("UPDATE invoices SET status=@s,date=@d WHERE id=@i AND status=@m", ("s", "نهائية"), ("d", Today), ("i", d.V), ("m", PDraft)); o.Add(s.One("SELECT number FROM invoices WHERE id=@i", ("i", d.V)) as string ?? ""); } s.Exec("UPDATE deliveries SET status=@s WHERE id=@i", ("s", DInv), ("i", d.I)); }
            s.Commit(); if (o.Count > 0) Audit("إصدار فواتير", string.Join("، ", o.Take(20)), $"العدد: {o.Count}", user); return o;
        }

        const string IM = "id:i number date:d customer customer_id:i payment status subtotal:n discount:n vat:n total:n eta eta_error kind channel currency rate:n notes delivery_id:i warehouse_id:i ref:i ref_no created_by tax_id wh uuid";
        const string IS = "SELECT i.id,i.number,i.date,c.name,i.customer_id,i.payment,i.status,i.subtotal,i.discount,i.vat,i.total,i.eta_status,i.eta_error,i.kind,i.channel,i.currency,i.rate,i.notes,i.delivery_id,i.warehouse_id,i.ref_invoice_id,COALESCE(o.number,''),i.created_by,c.tax_id,COALESCE(w.name,''),i.eta_uuid FROM invoices i JOIN customers c ON c.id=i.customer_id LEFT JOIN invoices o ON o.id=i.ref_invoice_id LEFT JOIN warehouses w ON w.id=i.warehouse_id";
        /// <summary>موظف المبيعات يشوف فواتير قسمه بس؛ المدير والحسابات والمراجعة والضرايب يشوفوا الكل (null).</summary>
        public static string[]? MyChannels()
        {
            var u = Session.Current; if (u == null || u.IsAdmin || Session.Has("reports", "permit_approve", "collections", "delivery_review", "invoice_issue", "warehouse_issue")) return null;
            var l = new List<string>(); if (Session.Has("permits") && !Session.Has("export_sales") || !Session.Has("cash_sales", "export_sales")) l.Add("local"); if (Session.Has("cash_sales")) l.Add("cash"); if (Session.Has("export_sales")) l.Add("export"); return l.ToArray();
        }
        public static List<Row> Invoices(string kind, DateOnly? d1, DateOnly? d2, string status, string q, string ch = "")
        { var w = new W().And("i.kind=@k", ("k", kind)); if (ch != "") w.And("i.channel=@ch", ("ch", ch)); if (MyChannels() is { } my) w.And($"i.channel IN ({string.Join(",", my.Select(c => $"'{c}'"))})"); w.From("i.date", d1).To("i.date", d2).Like(T(q), "i.number", "c.name"); if (status != "") w.And("i.status=@st", ("st", status)); using var s = new Sess(); return Rs(s, IM, IS + w.Sql + " ORDER BY i.date DESC,i.id DESC" + Top(3000), w.Ps).Select(r => { r["before"] = Q2(r.D("subtotal") - r.D("discount")); return r; }).ToList(); }
        const string ILM = "id:i no:i item_id:i code gs1 description size sorting color tone boxes:n qty:n unit_price:n discount_pct:n net:n vat_rate:n vat:n total:n";
        static List<Row> ILines(Sess s, long id) => Rs(s, ILM, "SELECT id,line_no,item_id,code,gs1,description,size,sorting,color,tone,boxes,qty,unit_price,discount_pct,net,vat_rate,vat,total FROM invoice_lines WHERE invoice_id=@i ORDER BY line_no", ("i", id));
        public static (Row I, List<Row> Lines) Invoice(long id) { using var s = new Sess(); return (Rs(s, IM, IS + " WHERE i.id=@i", ("i", id)).FirstOrDefault() ?? throw new FinError("الفاتورة مش موجودة"), ILines(s, id)); }
        static void Post(Sess s, long inv, string user)
        {
            var i = s.All("SELECT delivery_id,kind,warehouse_id,date,number,channel FROM invoices WHERE id=@i", r => (D: !r.IsDBNull(0), K: r.Str(1), W: r.IsDBNull(2) ? 0 : r.Lng(2), T: Date(r, 3) ?? Today, N: r.Str(4), Ch: r.Str(5)), ("i", inv))[0]; if (i.D) return; int g = i.K == "sale" ? -1 : 1; long wh = i.W != 0 ? i.W : ChWh(s, i.Ch);
            foreach (var l in ILines(s, inv)) if (l.L("item_id") != 0) Move(s, i.T, l.L("item_id"), wh, g * l.D("qty"), g * l.D("boxes"), g < 0 ? "مبيعات" : "مرتجع مبيعات", i.N, user, inv);
        }
        public static (long Id, string Number, string Status) SaveInvoice(long id, DateOnly date, long customer, long? wh, string payment, string notes, string status, List<Line> lines, string user, string reason = "", string? seen = null)
        {
            if (customer == 0) throw new FinError("اختار العميل"); var clean = lines.Where(l => T(l.Code) != "" && l.Qty > 0).ToList(); if (clean.Count == 0) throw new FinError("الفاتورة فاضية — ضيف صنف بكمية"); CheckLines(clean); var c = clean.Select(Calc).ToList(); var t = Services.CalcTotals(c); using var s = new Sess(true); string number;
            if (id != 0)
            {
                var o = s.All("SELECT number,status,delivery_id FROM invoices WHERE id=@i", r => (N: r.Str(0), S: r.Str(1), D: r.IsDBNull(2) ? 0 : r.Lng(2)), ("i", id)).FirstOrDefault(); if (o.S != PDraft) throw new FinError("الفاتورة دي مش مسودة — مينفعش تتعدّل"); number = o.N; Same(s, "invoices", id, seen); if (status == "نهائية" && o.D != 0 && s.One("SELECT status FROM deliveries WHERE id=@i", ("i", o.D)) as string != DInv) status = PDraft; if (o.D != 0) SyncQty(s, o.D, clean, reason, user);
                s.Exec("DELETE FROM invoice_lines WHERE invoice_id=@i", ("i", id)); s.Exec("UPDATE invoices SET date=@d,customer_id=@c,warehouse_id=@w,payment=@p,notes=@n,status=@s,subtotal=@a,discount=@b,vat=@v,total=@t WHERE id=@i", ("d", date), ("c", customer), ("w", wh), ("p", payment), ("n", notes), ("s", status), ("a", t.Subtotal), ("b", t.Discount), ("v", t.Vat), ("t", t.Total), ("i", id));
            }
            else { number = payment == "نقدي" ? No(s, "invoices", "number", Pre(s, "cashinv_prefix", "N-"), "cashinv_next") : No(s, "invoices", "number", Pre(s, "inv_prefix", "A-"), "inv_next"); id = s.Insert("invoices", InvHead(number, date, customer, wh, payment, status, notes, t, user, "sale", null, null, payment == "نقدي" ? "cash" : "local", "EGP", 1)); }
            for (int i = 0; i < clean.Count; i++) InvLine(s, id, i + 1, clean[i], c[i]); if (status == "نهائية") Post(s, id, user); s.Commit(); Log("حفظ فاتورة", "invoices", new[] { id }, user, $"{status} — {clean.Count} صنف"); return (id, number, status);
        }
        /// <summary>اعتماد مسودة (فاتورة أو مرتجع): بتبقى نهائية وبتحرّك المخزون.</summary>
        public static void Finalize(long id, string user) { using var s = new Sess(true); var st = s.One("SELECT status FROM invoices WHERE id=@i", ("i", id)) as string; if (st != PDraft) throw new FinError($"المستند حالته «{st}»"); s.Exec("UPDATE invoices SET status=@s WHERE id=@i", ("s", "نهائية"), ("i", id)); Post(s, id, user); s.Commit(); Log("اعتماد فاتورة", "invoices", new[] { id }, user, "نهائية"); }

        // ------------------------------------------------------------------ المرتجعات
        public static (Row I, List<Row> Lines) Returnable(string number) { using var s = new Sess(); var id = s.One("SELECT id FROM invoices WHERE number=@n AND kind='sale'", ("n", T(number))) ?? throw new FinError($"مفيش فاتورة مبيعات رقم «{T(number)}»"); return Returnable(s, Convert.ToInt64(id)); }
        static (Row I, List<Row> Lines) Returnable(Sess s, long id)
        {
            var i = Rs(s, IM, IS + " WHERE i.id=@i", ("i", id))[0]; if (i.S("kind") != "sale") throw new FinError("اختار فاتورة مبيعات"); if (i.S("status") != "نهائية") throw new FinError("المرتجع بيتعمل على فاتورة نهائية بس");
            var done = s.All("SELECT l.code,SUM(l.qty) FROM invoice_lines l JOIN invoices i ON i.id=l.invoice_id WHERE i.ref_invoice_id=@i AND i.status<>@x GROUP BY l.code", r => (r.Str(0), r.Dbl(1)), ("i", id), ("x", "ملغاة")).ToDictionary(x => x.Item1, x => x.Item2);
            var L = ILines(s, id); foreach (var l in L) { double q = l.D("qty"), used = Math.Min(q, done.GetValueOrDefault(l.S("code"))); done[l.S("code")] = done.GetValueOrDefault(l.S("code")) - used; l["left"] = Math.Max(0, Services.R3(q - used)); l["bpm"] = q != 0 ? l.D("boxes") / q : 0; } return (i, L);
        }
        public static (long Id, string Number) CreateReturn(long invoice, Dictionary<long, double> qtys, DateOnly date, string notes, string status, string user)
        {
            using var s = new Sess(true); if (Db.IsMssql) s.One("SELECT id FROM invoices WITH (UPDLOCK, HOLDLOCK) WHERE id=@i", ("i", invoice)); var (src, all) = Returnable(s, invoice); if (src.Dt("date") is DateOnly sd && date < sd) throw new FinError($"تاريخ المرتجع ({date:yyyy-MM-dd}) قبل تاريخ الفاتورة ({sd:yyyy-MM-dd})"); var lines = new List<Line>();
            foreach (var l in all) { double q = qtys.GetValueOrDefault(l.L("id")); if (q <= 0) continue; if (q > l.D("left") + .0001) throw new FinError($"الصنف {l.S("code")}: المتاح للمرتجع {l.D("left"):0.##} بس"); lines.Add(new Line { ItemId = l.L("item_id"), Code = l.S("code"), Gs1 = l.S("gs1"), Description = l.S("description"), Size = l.S("size"), Sorting = l.S("sorting"), Color = l.S("color"), Boxes = Q2(q * l.D("bpm")), Qty = q, Price = l.D("unit_price"), Disc = l.D("discount_pct"), Vat = l.D("vat_rate") }); }
            if (lines.Count == 0) throw new FinError("اكتب كمية مرتجعة لصنف واحد على الأقل"); if (T(notes) == "") throw new FinError("اكتب سبب المرتجع"); var c = lines.Select(Calc).ToList(); string num = No(s, "invoices", "number", Pre(s, "ret_prefix", "R-"), "ret_next");
            long id = s.Insert("invoices", InvHead(num, date, src.L("customer_id"), src["warehouse_id"] as long?, src.S("payment"), status, T(notes) != "" ? T(notes) : $"مرتجع من الفاتورة {src.S("number")}", Services.CalcTotals(c), user, "return", invoice, null, src.S("channel"), src.S("currency") == "" ? "EGP" : src.S("currency"), src.D("rate") == 0 ? 1 : src.D("rate")));
            for (int i = 0; i < lines.Count; i++) InvLine(s, id, i + 1, lines[i], c[i]); if (status == "نهائية") Post(s, id, user); s.Commit(); Log("مرتجع", "invoices", new[] { id }, user, status); return (id, num);
        }

        // ------------------------------------------------------------------ استعلام المنصرف / بيان المبيعات / كشف الفروق / الأرشيف
        public static List<Row> Inquiry(string item, DateOnly? d1, DateOnly? d2, string q, string sorting, string status, string channel = "local")
        {
            var w = new W().And("d.status<>@x", ("x", DCan)).And("(@ch='' OR p.channel=@ch)", ("ch", channel)).From("d.date", d1).To("d.date", d2).Like(T(q), "c.name", "d.number", "d.car", "d.cp_number", "p.number"); w.Like(T(item), "l.code", "l.description"); if (sorting != "") w.And("l.sorting=@so", ("so", sorting)); if (status != "") w.And("d.status=@st", ("st", status));
            using var s = new Sess(); return Rs(s, "did:i de cp pe customer name code size sorting color tone mpb:n boxes:n qty:n status date:d car driver exit_at:t created_at:t exit_by created_by", "SELECT d.id,d.number,d.cp_number,p.number,c.name,l.description,l.code,l.size,l.sorting,l.color,l.tone,l.m_per_box,l.boxes,l.qty,d.status,d.date,d.car,d.driver,d.exit_at,d.created_at,d.exit_by,d.created_by FROM delivery_lines l JOIN deliveries d ON d.id=l.delivery_id JOIN customers c ON c.id=d.customer_id JOIN permits p ON p.id=d.permit_id" + w.Sql + " ORDER BY d.id DESC,l.line_no", w.Ps);
        }
        public static (List<Row> Rows, Row Tot) Statement(DateOnly day, DateOnly from, string q, string channel = "local")
        {
            using var s = new Sess(); var w = new W().And("(@ch='' OR p.channel=@ch)", ("ch", channel)).And("d.status IN (@a,@b,@c)", ("a", DOut), ("b", DOk), ("c", DInv)).From("d.date", from).To("d.date", day); w.Like(T(q), "c.name");
            var gr = Grades(); Row New(string n) { var r = new Row { ["customer"] = n, ["t"] = 0.0, ["c"] = 0.0 }; foreach (var k in gr) r["t_" + k] = r["c_" + k] = 0.0; return r; } var by = new Dictionary<long, Row>(); var tot = New("الإجمالي");
            foreach (var x in s.All("SELECT d.customer_id,c.name,d.date,l.sorting,l.qty FROM deliveries d JOIN delivery_lines l ON l.delivery_id=d.id JOIN customers c ON c.id=d.customer_id JOIN permits p ON p.id=d.permit_id" + w.Sql, r => (C: r.Lng(0), N: r.Str(1), D: Date(r, 2), S: r.Str(3), Q: r.Dbl(4)), w.Ps))
            { string k = Services.CanonSorting(x.S); if (!gr.Contains(k)) k = "رابع"; if (!by.TryGetValue(x.C, out var r)) by[x.C] = r = New(x.N); foreach (var y in new[] { r, tot }) { y["c_" + k] = y.D("c_" + k) + x.Q; y["c"] = y.D("c") + x.Q; if (x.D == day) { y["t_" + k] = y.D("t_" + k) + x.Q; y["t"] = y.D("t") + x.Q; } } }
            foreach (var r in by.Values.Append(tot)) { r["prior"] = Q2(r.D("c") - r.D("t")); foreach (var k in r.Keys.ToList()) if (r[k] is double v) r[k] = Q2(v); } return (by.Values.OrderByDescending(r => r.D("c")).ToList(), tot);
        }
        public static (Row D, List<Row> Rows, Row Sum) Diff(long id)
        {
            var (d, L) = Delivery(id); List<Row> pl; Dictionary<long, Row> by; using (var s = new Sess()) { pl = PLines(s, d.L("permit_id")); by = Rs(s, "pl:i boxes:n qty:n total:n", "SELECT permit_line_id,boxes,qty,total FROM delivery_lines WHERE delivery_id=@i", ("i", id)).Where(r => r["pl"] != null).ToDictionary(r => r.L("pl")); } var o = new List<Row>(); var t = new Row();
            foreach (var p in pl)
            {
                var x = by.GetValueOrDefault(p.L("id")) ?? L.FirstOrDefault(l => l.S("code") == p.S("code") && l.L("item_id") == p.L("item_id") && by.Count == 0) ?? new Row(); double fb = Q2(x.D("boxes") - p.D("boxes")), fq = Math.Round(x.D("qty") - p.D("qty"), 3), fv = Q2(x.D("total") - p.D("total"));
                o.Add(new Row { ["code"] = p.S("code"), ["spec"] = string.Join(" / ", new[] { p.S("size"), p.S("color"), p.S("sorting") }.Where(x => x != "")), ["pb"] = p.D("boxes"), ["pq"] = p.D("qty"), ["db"] = x.D("boxes"), ["dq"] = x.D("qty"), ["fb"] = fb, ["fq"] = fq, ["fv"] = fv, ["status"] = Math.Abs(fb) < 1e-6 && Math.Abs(fq) < 1e-6 ? "مطابق" : fb < 0 ? "عجز/نقص بالمخزن" : "زيادة" }); foreach (var k in new[] { "pb", "pq", "db", "dq", "fb", "fq", "fv" }) t[k] = Math.Round(t.D(k) + o[^1].D(k), k == "fv" ? 2 : 3);
            }
            // الفاتورة ممكن تكون اتعدّلت بعد الصرف: كميتها جنب المنصرف عشان المراجع يشوف الفرق
            if (d["invoice_id"] is long iv) { var q = Invoice(iv).Lines.GroupBy(l => l.S("code")).ToDictionary(g => g.Key, g => (B: g.Sum(l => l.D("boxes")), Q: g.Sum(l => l.D("qty")))); foreach (var g in o.GroupBy(r => r.S("code"))) { var v = q.GetValueOrDefault(g.Key); var r0 = g.First(); r0["ib"] = v.B; r0["iq"] = v.Q; if (Math.Abs(v.B - g.Sum(r => r.D("db"))) >= .001) foreach (var r in g) r["status"] = "الفاتورة ≠ المنصرف"; q.Remove(g.Key); } foreach (var (c, v) in q) o.Add(new Row { ["code"] = c, ["spec"] = "صنف في الفاتورة ومش في الإذن", ["ib"] = v.B, ["iq"] = v.Q, ["status"] = "الفاتورة ≠ المنصرف" }); }
            return (d, o, t);
        }
        public static (List<Row> Rows, Row St) Archive(string q, DateOnly? d1, DateOnly? d2, string cust, string gov)
        {
            var w = new W().Like(T(q), "number", "ref", "customer").From("date", d1).To("date", d2); if (cust != "") w.And("customer=@cu", ("cu", cust)); if (gov != "") w.And("governorate=@go", ("go", gov)); using var s = new Sess(); var st = Rs(s, "count:i boxes:n meters:n total:n", "SELECT COUNT(*),COALESCE(SUM(boxes),0),COALESCE(SUM(meters),0),COALESCE(SUM(total),0) FROM archive_deliveries" + w.Sql, w.Ps)[0]; w.And("exit_status LIKE @ex", ("ex", "%خرج%")); st["out"] = s.Num("SELECT COUNT(*) FROM archive_deliveries" + w.Sql, w.Ps);
            var v = new W().Like(T(q), "number", "ref", "customer").From("date", d1).To("date", d2); if (cust != "") v.And("customer=@cu", ("cu", cust)); if (gov != "") v.And("governorate=@go", ("go", gov)); return (Rs(s, "id:i number ref customer governorate date:d boxes:n meters:n before_tax:n total:n exit_status responsible", "SELECT id,number,ref,customer,governorate,date,boxes,meters,before_tax,total,exit_status,responsible FROM archive_deliveries" + v.Sql + " ORDER BY date DESC,id DESC" + Top(2000), v.Ps), st);
        }
        /// <summary>الفروز: الأربعة الأساسية + أي فرز جديد متسجل على صنف (خامس مثلاً) — بيظهر لوحده في القايمة والفلاتر وبيان المبيعات.</summary>
        public static List<string> Grades() => Sorts.Concat(Distinct("items", "sorting").Select(x => Services.CanonSorting(x)).Where(x => x != "" && !Sorts.Contains(x))).Distinct().ToList();
        public static List<string> Kinds() => Distinct("items", "kind").Select(T).Where(x => x != "").Distinct().ToList();
        /// <summary>قيمة جديدة في القايمة: لو هي نفس واحدة موجودة بكتابة مختلفة بيرجّع الموجودة بدل ما تتكرر.</summary>
        public static string NewPick(bool grade, string v, IEnumerable<string> have) { v = System.Text.RegularExpressions.Regex.Replace(T(v), @"\s+", " "); if (v == "") throw new FinError("اكتب الاسم الأول"); if (v.Length > 20) throw new FinError("الاسم طويل — 20 حرف بالكتير"); if (grade) v = Services.CanonSorting(v); return have.FirstOrDefault(x => FilterTable.Fold(x) == FilterTable.Fold(v)) ?? v; }
        public static List<string> Distinct(string table, string col, bool active = false) { if (!System.Text.RegularExpressions.Regex.IsMatch(table + col, "^[a-z_]+$")) throw new FinError("عمود مش معروف"); using var s = new Sess(); return s.All($"SELECT DISTINCT {col} FROM {table}{(active ? " WHERE active=1" : "")}", r => r.Str(0)).Where(x => x != "").OrderBy(x => x, StringComparer.Ordinal).ToList(); }
    }
}
