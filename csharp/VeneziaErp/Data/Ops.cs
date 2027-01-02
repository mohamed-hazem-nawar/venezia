using System.Data.Common;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace VeneziaErp.Data;

/// <summary>منطق المخازن والتكاليف — نقل sales/warehouses.py و sales/costing.py بنفس المعادلات.</summary>
public static partial class Fin
{
    static readonly JsonSerializerOptions Ju = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    /// <summary>صفوف بأسماء: "id:i name date:d qty:n active:b at:t" بنفس ترتيب أعمدة الاستعلام.</summary>
    static List<Row> Rs(Sess s, string map, string sql, params (string, object?)[] ps)
    {
        var c = map.Split(' ').Select(x => x.Split(':')).Select(x => (N: x[0], K: x.Length > 1 ? x[1] : "")).ToArray();
        return s.All(sql, r => { var o = new Row(); for (int i = 0; i < c.Length; i++) o[c[i].N] = c[i].K switch { "i" => r.IsDBNull(i) ? null : r.Lng(i), "n" => r.IsDBNull(i) ? 0.0 : r.Dbl(i), "d" => Date(r, i), "t" => Stamp(r, i), "b" => !r.IsDBNull(i) && r.Lng(i) != 0, _ => r.Str(i) }; return o; }, ps);
    }
    static double R4(double x) => Math.Round(x, 4, MidpointRounding.ToEven);
    static double Pos(double v, string what = "الرقم") => v < 0 || double.IsNaN(v) ? throw new FinError($"{what} ماينفعش بالسالب") : v;

    // =================================================================== المخازن
    public static partial class Wh
    {
        public static readonly (string Kind, string Name, string Unit)[] Kinds = { ("finished", "مخزن الإنتاج التام", "كرتونة"), ("export", "مخزن التصدير", "كرتونة"), ("spare", "مخزن قطع الغيار", "عدد"), ("carton", "مخزن الكرتون", "كرتونة"), ("packaging", "مخزن مهمات التعبئة والتغليف", "وحدة"), ("raw", "مخزن المواد الخام", "طن/كجم"), ("oils", "مخزن الزيوت والشحومات", "لتر/عدد") };
        public static string Unit(string kind) => Kinds.FirstOrDefault(k => k.Kind == kind).Unit ?? "وحدة";
        public static long Id(string kind) { EnsureWarehouses(); using var s = new Sess(); return Convert.ToInt64(s.One("SELECT MIN(id) FROM warehouses WHERE kind=@k", ("k", kind)) ?? 0L); }

        /// <summary>كل المخازن (الـ6 الأساسية + أي مخازن مخصّصة اتضافت). للإدارة واختيار التحويل.</summary>
        public static List<Row> All(bool activeOnly = false) { EnsureWarehouses(); var w = new W(); if (activeOnly) w.And("active=1"); using var s = new Sess(); return Rs(s, "id:i name kind active:i sort:i", "SELECT id,name,kind,active,sort FROM warehouses" + w.Sql + " ORDER BY sort,id", w.Ps); }
        /// <summary>رصيد المخزن الكلي (كراتين/عدد لو موجود، وإلا بالأمتار). نقل منطق العرض من البايثون.</summary>
        public static double Balance(long wid) { using var s = new Sess(); var r = s.All("SELECT COALESCE(SUM(qty),0),COALESCE(SUM(boxes),0) FROM stock_moves WHERE warehouse_id=@w GROUP BY item_id", x => (Q: x.Dbl(0), B: x.Dbl(1)), ("w", wid)); return R(r.Sum(x => x.B != 0 ? x.B : x.Q)); }
        /// <summary>إضافة مخزن جديد بالاسم (مخزن مخصّص بدون نوع ثابت = بالعدد). نقل WarehousesPage.new من البايثون.</summary>
        public static long Add(string name)
        {
            name = (name ?? "").Trim(); if (name == "") throw new FinError("اكتب اسم المخزن");
            using var s = new Sess(true);
            if (s.One("SELECT id FROM warehouses WHERE name=@n", ("n", name)) != null) throw new FinError("الاسم ده موجود");
            long sort = Convert.ToInt64(s.One("SELECT COALESCE(MAX(sort),0)+1 FROM warehouses") ?? 1L);
            long id = s.Insert("warehouses", ("name", name), ("active", true), ("kind", ""), ("sort", sort)); s.Commit(); return id;
        }
        public static void Rename(long id, string name)
        {
            name = (name ?? "").Trim(); if (name == "") throw new FinError("اكتب الاسم");
            using var s = new Sess(true);
            if (s.One("SELECT id FROM warehouses WHERE name=@n AND id<>@i", ("n", name), ("i", id)) != null) throw new FinError("الاسم ده موجود");
            string old = s.One("SELECT name FROM warehouses WHERE id=@i", ("i", id)) as string ?? ""; s.Exec("UPDATE warehouses SET name=@n WHERE id=@i", ("n", name), ("i", id)); s.Commit(); Audit("تغيير اسم مخزن", old, name);
        }
        /// <summary>المخزن اللي فيه رصيد مايتعطلش (كان بيختفي من الفواتير والتحويل والرصيد لسه جواه).</summary>
        public static void SetActive(long id, bool active) { using var s = new Sess(true); string nm = s.One("SELECT name FROM warehouses WHERE id=@i", ("i", id)) as string ?? ""; if (!active && s.All("SELECT SUM(qty),SUM(boxes) FROM stock_moves WHERE warehouse_id=@i GROUP BY item_id", r => Math.Abs(r.Dbl(0)) > .001 || Math.Abs(r.Dbl(1)) > .001, ("i", id)).Count(x => x) is > 0 and var n) throw new FinError($"«{nm}» فيه رصيد لـ {n:N0} صنف — حوّل الرصيد أو سوّيه بجرد الأول، وبعدين عطّله"); Audit(active ? "تفعيل مخزن" : "تعطيل مخزن", nm, ""); s.Exec("UPDATE warehouses SET active=@a WHERE id=@i", ("a", active), ("i", id)); s.Commit(); }
        public static List<string> ItemLabels() { using var s = new Sess(); return s.All("SELECT code,name,size,sorting FROM items ORDER BY code", r => $"{r.Str(0)} — {string.Join(" ", new[] { r.Str(1), r.Str(2), r.Str(3) }.Where(x => x != ""))}"); }
        public static (long Id, string Code, string Name) Item(string text)
        { string c = text.Split(" — ")[0].Trim(); if (c == "") throw new FinError("اختار الصنف الأول"); using var s = new Sess(); var l = s.All("SELECT id,code,name FROM items WHERE code=@c", r => (r.Lng(0), r.Str(1), r.Str(2)), ("c", c)); return l.Count > 0 ? l[0] : throw new FinError($"الصنف «{text}» مش موجود في دليل الأصناف"); }

        public static Row Summary(long wid)
        {
            using var s = new Sess(); var r = s.All("SELECT COALESCE(SUM(qty),0),COALESCE(SUM(boxes),0) FROM stock_moves WHERE warehouse_id=@w GROUP BY item_id", x => (Q: x.Dbl(0), B: x.Dbl(1)), ("w", wid)); double V((double Q, double B) x) => x.B != 0 ? x.B : x.Q;
            double T(string sg) => R(Math.Abs(s.Num($"SELECT COALESCE(SUM(boxes),0) FROM stock_moves WHERE warehouse_id=@w AND date=@d AND (qty{sg}0 OR boxes{sg}0)", ("w", wid), ("d", Today))));
            return new Row { ["n"] = (long)r.Count, ["boxes"] = R(r.Sum(x => x.B)), ["low"] = (long)r.Count(x => V(x) > 0 && V(x) <= 10), ["out"] = (long)r.Count(x => Math.Abs(x.Q) < .001 && Math.Abs(x.B) < .001), ["tin"] = T(">"), ["tout"] = T("<") };
        }
        /// <summary>منصرف اليوم من المبيعات (محلي/تصدير/دعاية) من غير الإذون اللي اتلغت النهارده؛ والإجمالي = كل اللي خرج من المخزن (finished_today_sales).</summary>
        public static double[] TodaySales(long wid)
        {
            using var s = new Sess(); double loc = 0, exp = 0, pro = 0, tot = 0; var docs = new Dictionary<(string T, string K), double>();
            foreach (var m in s.All("SELECT kind,notes,boxes,invoice_id FROM stock_moves WHERE warehouse_id=@w AND date=@d", r => (K: r.Str(0), N: r.Str(1), B: r.IsDBNull(2) ? 0 : r.Dbl(2), I: r.IsDBNull(3) ? 0L : r.Lng(3)), ("w", wid), ("d", Today)))
            {
                if (m.B < 0) tot -= m.B; if (m.K.Contains("دعاية")) { pro -= m.B; continue; }
                (string, string)? k = m.K is "صرف تسليم" or "إلغاء صرف" or "استرجاع صرف" ? ("d", string.Join(" / ", m.N.Split(" / ").Take(2))) : m.I != 0 && !m.K.Contains("مرتجع") ? ("i", m.I.ToString()) : null; if (k is { } x) docs[x] = docs.GetValueOrDefault(x) - m.B;
            }
            foreach (var (k, b) in docs) { if (b <= 0) continue; var ch = k.T == "d" ? s.One("SELECT p.channel FROM permits p JOIN deliveries d ON d.permit_id=p.id WHERE d.number=@n", ("n", k.K.Split(" / ")[^1])) : s.One("SELECT channel FROM invoices WHERE id=@n", ("n", long.Parse(k.K))); if (ch as string == "export") exp += b; else loc += b; }
            return new[] { R(loc), R(exp), R(pro), R(tot) };
        }
        public static List<Row> Moves(long wid, string dir, DateOnly? d1, DateOnly? d2, string q)
        {
            var w = new W().And("m.warehouse_id=@w", ("w", wid)).From("m.date", d1).To("m.date", d2).Like(q, "i.code", "i.name", "m.notes", "m.kind", "m.supplier", "m.ref_no"); if (dir != "") w.And(dir == "in" ? "(m.qty>0 OR m.boxes>0)" : "(m.qty<0 OR m.boxes<0)"); using var s = new Sess();
            var l = Rs(s, "id:i date:d kind qty:n boxes:n notes user code name supplier ref_no unit_cost:n", "SELECT m.id,m.date,m.kind,m.qty,m.boxes,m.notes,m.created_by,i.code,i.name,m.supplier,m.ref_no,m.unit_cost FROM stock_moves m JOIN items i ON i.id=m.item_id" + w.Sql + " ORDER BY m.date DESC,m.id DESC" + Top(1000), w.Ps);
            foreach (var r in l) { r["value"] = R(Math.Abs(r.D("boxes") != 0 ? r.D("boxes") : r.D("qty")) * r.D("unit_cost")); r["number"] = r.S("ref_no") != "" ? r.S("ref_no") : $"{(r.D("qty") < 0 || r.D("boxes") < 0 ? "OUT" : "IN")}-{r.L("id")}"; } return l;
        }
        /// <summary>إجماليات حركة المخزن (عدد/وارد/منصرف) على كل المجموعة المفلترة — مش من الليستة المقصوصة بـTop.</summary>
        public static (long Count, double In, double Out, double Value) MovesTotals(long wid, string dir, DateOnly? d1, DateOnly? d2, string q)
        {
            var w = new W().And("m.warehouse_id=@w", ("w", wid)).From("m.date", d1).To("m.date", d2).Like(q, "i.code", "i.name", "m.notes", "m.kind", "m.supplier", "m.ref_no"); if (dir != "") w.And(dir == "in" ? "(m.qty>0 OR m.boxes>0)" : "(m.qty<0 OR m.boxes<0)"); using var s = new Sess();
            return s.All("SELECT COUNT(*),COALESCE(SUM(CASE WHEN m.boxes>0 THEN m.boxes ELSE 0 END),0),COALESCE(SUM(CASE WHEN m.boxes<0 THEN -m.boxes ELSE 0 END),0),COALESCE(SUM(ABS(CASE WHEN m.boxes<>0 THEN m.boxes ELSE m.qty END)*m.unit_cost),0) FROM stock_moves m JOIN items i ON i.id=m.item_id" + w.Sql, x => (x.Lng(0), R(x.Dbl(1)), R(x.Dbl(2)), R(x.Dbl(3))), w.Ps)[0];
        }
        public static List<Row> Balances(long wid, string q, string st)
        {
            var w = new W().And("m.warehouse_id=@w", ("w", wid)).Like(q, "i.code", "i.name"); using var s = new Sess();
            var l = Rs(s, "id:i code name size group qty:n boxes:n", "SELECT i.id,i.code,i.name,i.size,i.kind,SUM(m.qty),SUM(m.boxes) FROM stock_moves m JOIN items i ON i.id=m.item_id" + w.Sql + " GROUP BY i.id,i.code,i.name,i.size,i.kind ORDER BY i.code", w.Ps);
            foreach (var r in l) { double b = R4(r.D("boxes")), y = R4(r.D("qty")); if (Math.Abs(b) < .001 && Math.Abs(y) < .0101) b = y = 0; r["boxes"] = b; r["qty"] = y; /* كسر التقريب القديم مش رصيد سالب */ r["state"] = b < -.001 || y < -.001 ? "سالب" : Math.Abs(b) < .001 && Math.Abs(y) < .001 ? "نافد" : (b != 0 ? b : y) <= 10 ? "منخفض" : "متوفر"; } return st == "" ? l : l.Where(r => r.S("state") == st).ToList();
        }
        public static (double Open, double In, double Out, double Bal, List<Row> Rows) BinCard(long item, long wid, DateOnly? d1, DateOnly? d2)
        {
            using var s = new Sess(); double ob = 0, oq = 0; if (d1 != null) { var o = s.All("SELECT COALESCE(SUM(boxes),0),COALESCE(SUM(qty),0) FROM stock_moves WHERE warehouse_id=@w AND item_id=@i AND date<@d", r => (r.Dbl(0), r.Dbl(1)), ("w", wid), ("i", item), ("d", d1))[0]; ob = o.Item1; oq = o.Item2; }
            var w = new W().And("warehouse_id=@w", ("w", wid)).And("item_id=@i", ("i", item)).From("date", d1).To("date", d2); var l = Rs(s, "id:i date:d kind source b:n q:n user", "SELECT id,date,kind,notes,boxes,qty,created_by FROM stock_moves" + w.Sql + " ORDER BY date,id", w.Ps); double rb = R4(ob), rq = R4(oq), tin = 0, tout = 0;
            foreach (var r in l) { double b = r.D("b"), q = r.D("q"); rb = R4(rb + b); rq = R4(rq + q); if (b >= 0) tin += b; else tout -= b; r["number"] = r.S("id"); r["vin"] = b >= 0 ? R4(b) : 0.0; r["vout"] = b < 0 ? R4(-b) : 0.0; r["qvin"] = q > 0 ? R4(q) : 0.0; r["qvout"] = q < 0 ? R4(-q) : 0.0; r["running"] = rb; r["running_qty"] = rq; }
            return (R4(ob), R4(tin), R4(tout), R4(ob + tin - tout), l);
        }
        public static List<Row> Groups(long wid, string q)
        {
            using var s = new Sess(); var cost = s.All("SELECT item_id,MAX(unit_cost) FROM stock_moves WHERE warehouse_id=@w AND unit_cost>0 GROUP BY item_id", r => (r.Lng(0), r.Dbl(1)), ("w", wid)).ToDictionary(x => x.Item1, x => x.Item2);
            return Rs(s, "id:i group qty:n boxes:n", "SELECT i.id,i.kind,SUM(m.qty),SUM(m.boxes) FROM stock_moves m JOIN items i ON i.id=m.item_id WHERE m.warehouse_id=@w GROUP BY i.id,i.kind", ("w", wid)).GroupBy(r => r.S("group") == "" ? "— بدون مجموعة —" : r.S("group")).Where(g => q == "" || g.Key.Hit(q))
                .Select(g => new Row { ["group"] = g.Key, ["items"] = (long)g.Count(), ["qty"] = R(g.Sum(x => x.D("qty"))), ["boxes"] = R(g.Sum(x => x.D("boxes"))), ["value"] = R(g.Sum(x => Math.Abs(x.D("boxes") != 0 ? x.D("boxes") : x.D("qty")) * cost.GetValueOrDefault(x.L("id")))) }).OrderByDescending(r => r.D("value")).ToList();
        }
        static bool CountsOnly(Sess s, long wid) => s.One("SELECT kind FROM warehouses WHERE id=@i", ("i", wid)) is string k && k != "" && k is not ("finished" or "export");
        public static readonly string[] OpeningKinds = { "رصيد أول المدة", "رصيد افتتاحي" };
        static (double Q, double B) StockOf(Sess s, long item, long wid) { var r = s.All("SELECT COALESCE(SUM(qty),0),COALESCE(SUM(boxes),0) FROM stock_moves WHERE item_id=@i AND warehouse_id=@w", x => (x.Dbl(0), x.Dbl(1)), ("i", item), ("w", wid))[0]; return (R4(r.Item1), R4(r.Item2)); }
        /// <summary>اللي هيخرج من المخزن (أرقام موجبة) — ممنوع يعدّي الرصيد (services.take_out). بيكمّل المتر من الكراتين والعكس بنسبة رصيد الصنف.</summary>
        static (double Q, double B) TakeOut(Sess s, long item, long wid, double qty, double boxes, bool only)
        {
            qty = Math.Abs(qty); boxes = Math.Abs(boxes); var (bq, bb) = StockOf(s, item, wid); string code = s.One("SELECT code FROM items WHERE id=@i", ("i", item)) as string ?? item.ToString();
            if (only) { double n = boxes != 0 ? boxes : qty, bal = bq != 0 && bb != 0 ? Math.Min(bq, bb) : bq != 0 ? bq : bb; if (n > bal + 1e-4) throw new FinError($"رصيد الصنف {code} في المخزن {bal:N2} بس — مينفعش يخرج {n:N2}"); return (qty != 0 ? qty : boxes, boxes != 0 ? boxes : qty); }
            if (boxes > bb + 1e-4) throw new FinError($"رصيد الصنف {code} في المخزن {bb:N2} كرتونة بس — مينفعش يخرج {boxes:N2}");
            if (qty > bq + 1e-4 && (boxes == 0 || bq > 0)) throw new FinError($"رصيد الصنف {code} في المخزن {bq:N2} م² بس — مينفعش يخرج {qty:N2} م²");
            if (boxes != 0 && qty == 0) { if (bq > 0 && bb > 0) qty = Logic.Services.R3(bq * boxes / bb); else { double mpb = s.Num("SELECT COALESCE(meters_per_box,0) FROM items WHERE id=@i", ("i", item)); if (mpb > 0) qty = Logic.Cycle.M2(boxes, mpb); } } else if (qty != 0 && boxes == 0 && bb > 0) boxes = R(bb * qty / bq); return (qty, boxes);
        }
        static void Ins(Sess s, DateOnly date, long item, long wid, double qty, double boxes, string kind, string notes, string user, string supplier = "", string refNo = "", double cost = 0) =>
            s.Insert("stock_moves", ("date", date), ("item_id", item), ("warehouse_id", wid), ("qty", qty), ("boxes", boxes), ("kind", kind), ("invoice_id", null), ("notes", notes), ("created_by", user), ("created_at", DateTime.Now), ("supplier", supplier.Trim()), ("ref_no", refNo.Trim()), ("unit_cost", cost));
        /// <summary>رصيد أول المدة رقم واحد لكل صنف في المخزن: الجديد بيحل محل القديم (services.put_opening). بيرجّع القديم.</summary>
        /// <summary>وارد الإنتاج التام: اللي كتب الكراتين بس أمتاره بتتحسب من م²/كرتونة (والعكس) — كانت بتتسجل صفر.</summary>
        static void Pair2(Sess s, long item, ref double qty, ref double boxes) { if ((qty == 0) == (boxes == 0)) return; double mpb = s.Num("SELECT COALESCE(meters_per_box,0) FROM items WHERE id=@i", ("i", item)); if (mpb <= 0) return; if (qty == 0) qty = Logic.Cycle.M2(boxes, mpb); else boxes = Logic.Services.R3(qty / mpb); }
        static (double Q, double B)? PutOpening(Sess s, long item, long wid, double qty, double boxes, DateOnly date, string notes, string user, bool only, string kind = "رصيد أول المدة")
        {
            if (qty < 0 || boxes < 0) throw new FinError("رصيد أول المدة ماينفعش بالسالب"); if (qty == 0 && boxes == 0) throw new FinError("اكتب الكمية"); if (only) { if (qty == 0) qty = boxes; if (boxes == 0) boxes = qty; } else Pair2(s, item, ref qty, ref boxes);
            var old = s.All("SELECT id,qty,boxes,date FROM stock_moves WHERE item_id=@i AND warehouse_id=@w AND kind IN (@a,@b) ORDER BY id", r => (Id: r.Lng(0), Q: r.IsDBNull(1) ? 0 : r.Dbl(1), B: r.IsDBNull(2) ? 0 : r.Dbl(2), D: Date(r, 3)), ("i", item), ("w", wid), ("a", OpeningKinds[0]), ("b", OpeningKinds[1]));
            foreach (var o in old) if (o.D is { } od && od.Year != date.Year) throw new FinError($"الصنف له رصيد أول المدة سنة {od.Year} ورصيده مكمّل منه — لو عايز تغيّره امسح القديم الأول");
            if (old.Count == 0) { Ins(s, date, item, wid, qty, boxes, kind, notes, user); return null; }
            double oq = old.Sum(x => x.Q), ob = old.Sum(x => x.B); var (bq, bb) = StockOf(s, item, wid); if (bq - oq + qty < -1e-3 || bb - ob + boxes < -1e-3) throw new FinError("الصنف اتصرف منه أكتر من الرصيد الجديد — هيبقى بالسالب");
            s.Exec("UPDATE stock_moves SET date=@d,qty=@q,boxes=@b,notes=@n,created_by=@u WHERE id=@id", ("d", date), ("q", qty), ("b", boxes), ("n", notes), ("u", user), ("id", old[0].Id)); foreach (var o in old.Skip(1)) s.Exec("DELETE FROM stock_moves WHERE id=@id", ("id", o.Id)); return (oq, ob);
        }
        public static void AddMove(long item, long wid, double qty, double boxes, string kind, DateOnly date, string notes, string user, string supplier = "", string refNo = "", double cost = 0)
        {
            if (item == 0 || wid == 0) throw new FinError("اختار الصنف والمخزن"); if (qty == 0 && boxes == 0) throw new FinError("اكتب الكمية"); if (qty * boxes < 0) throw new FinError("الكمية والكراتين لازم يبقوا الاتنين وارد أو الاتنين منصرف"); (double Q, double B)? was = null; bool open = OpeningKinds.Contains(kind);
            using (var s = new Sess(true))
            {
                bool only = CountsOnly(s, wid); if (only) { if (qty == 0) qty = boxes; if (boxes == 0) boxes = qty; }      // مخازن الخامات والقطع: الكمية = العدد (التكاليف بتقرا من الكمية)
                else if (!open && qty >= 0 && boxes >= 0) Pair2(s, item, ref qty, ref boxes);
                if (open) was = PutOpening(s, item, wid, qty, boxes, date, notes, user, only, kind);
                else { if (qty < 0 || boxes < 0) { var (q, b) = TakeOut(s, item, wid, qty, boxes, only); qty = -q; boxes = -b; } Ins(s, date, item, wid, qty, boxes, kind, notes, user, supplier, refNo, cost); } s.Commit();
            }
            if (was is { } o) { using var s = new Sess(); Audit("استبدال رصيد أول المدة", s.One("SELECT code FROM items WHERE id=@i", ("i", item)) as string ?? "", $"كان {(o.B != 0 ? o.B : o.Q):N2} وبقى {(boxes != 0 ? boxes : qty):N2}", user); }
        }
        /// <summary>تحويل بين مخزنين (حركتين مربوطتين) — transfer_stock: مايعدّيش الرصيد، والتكلفة بتتنقل مع الصنف.</summary>
        public static void Transfer(long item, long fromWid, long toWid, double qty, double boxes, string user, DateOnly date, string notes)
        {
            if (item == 0) throw new FinError("اختار الصنف"); if (fromWid == 0 || toWid == 0) throw new FinError("اختار المخزن المصدر والهدف"); if (fromWid == toWid) throw new FinError("المخزن المصدر والهدف لازم يكونوا مختلفين"); if (qty < 0 || boxes < 0 || qty == 0 && boxes == 0) throw new FinError("اكتب الكمية");
            if (Tr.Needs(fromWid, toWid)) throw new FinError("التحويل من أو إلى مخزن التصدير لازم طلب وموافقة المبيعات المحلية والتصدير");
            using var s = new Sess(true); Pair(s, item, fromWid, toWid, qty, boxes, user, date, notes); s.Commit();
        }
        static double Pair(Sess s, long item, long fromWid, long toWid, double qty, double boxes, string user, DateOnly date, string notes)
        {
            bool src = CountsOnly(s, fromWid), dst = CountsOnly(s, toWid); var (oq, ob) = TakeOut(s, item, fromWid, qty, boxes, src); double n = ob != 0 ? ob : oq; var (iq, ib) = dst ? (n, n) : src ? (0.0, n) : (oq, ob);       // مخزن العدد: الكمية = العدد
            double cost = src && dst ? Cost.AvgOf(s, item, fromWid) : 0; string nt = string.IsNullOrWhiteSpace(notes) ? "تحويل بين المخازن" : notes.Trim();
            Ins(s, date, item, fromWid, -oq, -ob, "تحويل صادر", nt, user); Ins(s, date, item, toWid, iq, ib, "تحويل وارد", nt, user, cost: cost); return oq;
        }
        internal static void CheckOut(Sess s, long item, long wid, double boxes) => TakeOut(s, item, wid, 0, boxes, CountsOnly(s, wid));
        internal static (double Qty, double From, double To) MoveOver(Sess s, long item, long from, long to, double boxes, string user, string notes) { double f = StockOf(s, item, from).B, t = StockOf(s, item, to).B; return (Pair(s, item, from, to, 0, boxes, user, Today, notes), f, t); }
        /// <summary>كذا صنف مرة واحدة: كلهم أو ولا واحد.</summary>
        public static void TransferAll(List<Tr.Ln> lines, long from, long to, string user, string notes) { if (from == to) throw new FinError("المخزن المصدر والهدف لازم يكونوا مختلفين"); if (Tr.Needs(from, to)) throw new FinError("التحويل ده لازم موافقات"); using var s = new Sess(true); foreach (var l in lines) Pair(s, l.Item, from, to, 0, l.Boxes, user, Today, notes); s.Commit(); }

        /// <summary>آخر 300 حركة تحويل بين المخازن (للعرض) — صادر/وارد، بالقيم المطلقة.</summary>
        /// <summary>إذن تحويل: آخر تحويل لنفس الصنف (للطباعة).</summary>
        public static double Bal(long item, long wid) { using var s = new Sess(); return R(s.Num("SELECT COALESCE(SUM(boxes),0) FROM stock_moves WHERE item_id=@i AND warehouse_id=@w", ("i", item), ("w", wid))); }
        public static List<Row> Transfers(string q)
        {
            var w = new W().And("m.kind IN ('تحويل صادر','تحويل وارد')"); w.Like(q, "i.code", "i.name");
            using var s = new Sess();
            return Rs(s, "date:d code name wh kind qty:n boxes:n user",
                "SELECT m.date,i.code,i.name,wh.name AS wh,m.kind,ABS(m.qty) AS qty,ABS(m.boxes) AS boxes,m.created_by FROM stock_moves m JOIN items i ON i.id=m.item_id LEFT JOIN warehouses wh ON wh.id=m.warehouse_id" + w.Sql + " ORDER BY m.id DESC" + Top(300), w.Ps);
        }

        /// <summary>جرد فعلي لصنف واحد: تسوية بالفرق (post_stocktake). في المخازن غير الإنتاج التام الكمية = العدد.</summary>
        public static string Stocktake(long item, long wid, double actual, bool boxes, string user)
        {
            Pos(actual, "الرصيد الفعلي"); var c = BinCard(item, wid, null, null); double rq = R4(c.Rows.Count > 0 ? c.Rows[^1].D("running_qty") : 0); bool only; using (var s = new Sess()) only = CountsOnly(s, wid);
            if (only)        // العدد والكمية يتظبطوا سوا على الفعلي
            {
                double bk = c.Bal != 0 ? c.Bal : rq; if (Math.Abs(actual - bk) < .0001) return "الرصيد مطابق — مفيش تسوية";
                using var s = new Sess(true); s.Insert("stock_moves", ("date", Today), ("item_id", item), ("warehouse_id", wid), ("qty", R4(actual - rq)), ("boxes", R4(actual - c.Bal)), ("kind", "تسوية جرد"), ("invoice_id", null), ("notes", $"جرد فعلي: كان {bk:0.##} وبقى {actual:0.##}"), ("created_by", user), ("created_at", DateTime.Now), ("supplier", ""), ("ref_no", ""), ("unit_cost", 0.0)); s.Commit(); return $"اتعملت تسوية بالفرق {actual - bk:+0.##;-0.##} ✓";
            }
            double now = boxes ? c.Bal : R4(c.Rows.Count > 0 ? c.Rows[^1].D("running_qty") : 0), d = R4(actual - now); if (Math.Abs(d) < .001) return "الرصيد مطابق — مفيش تسوية";
            if (boxes)       // الكراتين اتظبطت → المتر معاها
            {
                using var s = new Sess(true); double mpb = s.Num("SELECT COALESCE(meters_per_box,0) FROM items WHERE id=@i", ("i", item)), qd = mpb > 0 ? R4(R4(actual * mpb) - StockOf(s, item, wid).Q) : 0;
                Ins(s, Today, item, wid, qd, d, "تسوية جرد", $"جرد فعلي: كان {now:0.##} وبقى {actual:0.##} كرتونة", user); s.Commit(); return $"اتعملت تسوية بالفرق {d:+0.##;-0.##} كرتونة{(qd != 0 ? $" و{qd:+0.##;-0.##} م²" : "")} ✓";
            }
            if (!boxes)      // المتر اتظبط → الكراتين معاه
            {
                using var s = new Sess(true); double mpb = s.Num("SELECT COALESCE(meters_per_box,0) FROM items WHERE id=@i", ("i", item)), bd = mpb > 0 ? R4(R4(actual / mpb) - StockOf(s, item, wid).B) : 0;
                Ins(s, Today, item, wid, d, bd, "تسوية جرد", $"جرد فعلي: كان {now:0.##} وبقى {actual:0.##}", user); s.Commit(); return $"اتعملت تسوية بالفرق {d:+0.##;-0.##} م²{(bd != 0 ? $" و{bd:+0.##;-0.##} كرتونة" : "")} ✓";
            }
            AddMove(item, wid, boxes ? 0 : d, boxes ? d : 0, "تسوية جرد", Today, $"جرد فعلي: كان {now:0.##} وبقى {actual:0.##}", user); return $"اتعملت تسوية بالفرق {d:+0.##;-0.##} ✓";
        }
        public static List<Row> Custody(string q, string st) { var w = new W().Like(q, "number", "recipient", "item_desc", "serial"); if (st != "") w.And("status=@s", ("s", st)); using var s = new Sess(); return Rs(s, "id:i number date:d recipient recipient_type role item_desc count:i serial status", "SELECT id,number,date,recipient,recipient_type,role,item_desc,count,serial,status FROM custodies" + w.Sql + " ORDER BY date DESC,id DESC", w.Ps); }
        public static string AddCustody(string who, string type, string role, string item, long count, string serial, string notes, string user)
        { if (who == "") throw new FinError("اكتب اسم المستلم"); if (item == "") throw new FinError("اكتب الصنف/المعدة"); using var s = new Sess(true); string n = Next(s, "custodies", "CUST-EX", "custody_no"); s.Insert("custodies", ("number", n), ("date", Today), ("recipient", who), ("recipient_type", type), ("role", role), ("item_desc", item), ("count", Math.Max(1, count)), ("status", "سارية"), ("serial", serial), ("notes", notes), ("created_by", user), ("created_at", DateTime.Now)); s.Commit(); return n; }
        public static void SetCustody(long id, string st) { using var s = new Sess(true); s.Exec("UPDATE custodies SET status=@s WHERE id=@i", ("s", st), ("i", id)); s.Commit(); }
        public static readonly Dictionary<string, (string Title, string Add, string Map, string Cols, (string, string)[] Fields)> Reg = new()
        {
            ["equipment"] = ("المعدات والكبّات", "➕ إضافة معدة جديدة", "id:i code name etype factory active:b", "id,code,name,etype,factory,active", new[] { ("name", "اسم المعدة"), ("code", "كود المعدة"), ("etype", "النوع"), ("factory", "المصنع/الخط") }),
            ["spare_suppliers"] = ("موردي قطع الغيار", "➕ إضافة مورد جديد", "id:i code name phone note active:b", "id,code,name,phone,note,active", new[] { ("name", "اسم المورد"), ("code", "الكود"), ("phone", "التليفون"), ("note", "ملاحظات") }),
            ["contractors"] = ("دليل غير المعيّنين والمقاولين", "➕ إضافة شخص / فني", "id:i name national_id phone job party active:b", "id,name,national_id,phone,job,party,active", new[] { ("name", "اسم الشخص"), ("national_id", "الرقم القومي"), ("phone", "التليفون"), ("job", "المهنة/التخصص"), ("party", "المقاول/الجهة") }),
        };
        public static List<Row> Registry(string t, string q) { var g = Reg[t]; var w = new W().Like(q, g.Fields.Select(f => f.Item1).ToArray()); using var s = new Sess(); var l = Rs(s, g.Map, $"SELECT {g.Cols} FROM {t}" + w.Sql + " ORDER BY id DESC", w.Ps); foreach (var r in l) r["state"] = r.B("active") ? "مفعّل" : "موقوف"; return l; }
        public static void AddRegistry(string t, Func<string, string> v, string user) { var g = Reg[t]; if (v("name") == "") throw new FinError("اكتب الاسم"); using var s = new Sess(true); s.Insert(t, g.Fields.Select(f => (f.Item1, (object?)v(f.Item1))).Append(("active", true)).Append(("created_by", user)).Append(("created_at", (object?)DateTime.Now)).ToArray()); s.Commit(); }

        /// <summary>تاريخ من ملف: فاضي = الافتراضي، ومكتوب غلط = خطأ (strict_date).</summary>
        internal static DateOnly Day(string t, DateOnly def) { t = t.Trim().Split(' ')[0]; if (t == "") return def; foreach (var f in new[] { "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "yyyy/MM/dd", "yyyy/M/d", "yyyy-M-d" }) if (DateOnly.TryParseExact(t, f, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d; throw new FinError($"التاريخ «{t}» مش مفهوم — اكتبه يوم/شهر/سنة"); }
        /// <summary>استيراد رصيد أول المدة أو حركات (import_opening / import_moves). أول المدة بيتبدّل مش بيتجمع، والمنصرف مايعدّيش الرصيد. المعاينة بتجرّب وترجع من غير حفظ.</summary>
        public static Func<string, bool, ImpResult> Import(long wid, bool moves) => (path, apply) =>
        {
            var res = new ImpResult(); var log = new List<(string C, double A, double B)>();
            using (var s = new Sess(true))
            {
                int n = 1; bool only = CountsOnly(s, wid); var seen = new HashSet<long>(); var todo = new List<(DateOnly D, bool Out, int N, long I, string C, string K, double B, double Q, string Nt)>();
                foreach (var row in ReadSheet(path))
                {
                    n++; string G(params string[] k) => k.Select(x => row.GetValueOrDefault(x, "").Trim()).FirstOrDefault(x => x != "") ?? ""; string code = G("كود الصنف", "الكود", "كود"); if (code == "") { if (row.Values.Any(v => v.Trim() != "")) res.Errors.Add($"سطر {n}: كود الصنف فاضي"); continue; }
                    if (s.One("SELECT id FROM items WHERE code=@c", ("c", code)) is not { } io) { res.Errors.Add($"سطر {n}: الصنف «{code}» مش موجود في دليل الأصناف"); continue; } long iid = Convert.ToInt64(io);
                    double b = ToNumber(G("الكمية", "العدد", "الكراتين", "الرصيد")), q = ToNumber(G("م²", "المتر", "م2", "المتر المربع"));
                    try
                    {
                        if (b < 0 || q < 0) throw new FinError("الكمية بالسالب — اكتبها موجبة"); if (b == 0 && q == 0) throw new FinError("مفيش كمية"); var d = Day(G("التاريخ"), moves ? Today : new DateOnly(Today.Year, 1, 1));
                        if (moves) { string kd = G("نوع الحركة", "الحركة") is { Length: > 0 } k0 ? k0 : "إضافة"; if (only) { if (q == 0) q = b; if (b == 0) b = q; } todo.Add((d, new[] { "صرف", "منصرف", "خصم", "إخراج" }.Any(kd.Contains), n, iid, code, kd, b, q, G("البيان", "ملاحظة", "الجهة") is { Length: > 0 } nt ? nt : "استيراد حركة")); continue; }
                        if (seen.Contains(iid)) throw new FinError("مكرر في الملف — لازم سطر واحد لكل صنف"); var was = PutOpening(s, iid, wid, q, b, d, "رصيد أول المدة (استيراد)", Session.Name, only); seen.Add(iid);
                        if (was is { } o) { res.Updated++; log.Add((code, o.B != 0 ? o.B : o.Q, b != 0 ? b : q)); } else res.New++; res.Preview.Add($"{code} — رصيد أول المدة — {(b != 0 ? b : q):0.##}{(was is { } z ? $" (بدل {(z.B != 0 ? z.B : z.Q):0.##})" : "")} — {d:dd/MM/yyyy}");
                    }
                    catch (FinError e) { res.Errors.Add($"سطر {n}: {code}: {e.Message}"); }
                }
                foreach (var t in todo.OrderBy(x => x.D).ThenBy(x => x.Out).ThenBy(x => x.N))      // بترتيب التاريخ، والوارد قبل المنصرف
                {
                    double q = t.Q, b = t.B; if (t.Out) try { var (oq, ob) = TakeOut(s, t.I, wid, q, b, only); q = -oq; b = -ob; } catch (FinError e) { res.Errors.Add($"سطر {t.N}: {e.Message}"); continue; } else if (!only) Pair2(s, t.I, ref q, ref b);
                    Ins(s, t.D, t.I, wid, q, b, t.K, t.Nt, Session.Name); res.New++; res.Preview.Add($"{t.C} — {t.K} — {(b != 0 ? b : q):0.##} — {t.D:dd/MM/yyyy}");
                }
                if (apply) s.Commit();
            }
            if (apply) foreach (var (c, a, b) in log) Audit("استبدال رصيد أول المدة", c, $"كان {a:N2} وبقى {b:N2}", Session.Name); return res;
        };
    }
    public static double Dn(string t) => double.TryParse(t.Replace(",", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    /// <summary>أول شيت: العنوان ← القيمة لكل سطر.</summary>
    public static List<Dictionary<string, string>> ReadSheet(string path)
    {
        using var wb = new ClosedXML.Excel.XLWorkbook(path); var ws = wb.Worksheets.First(); var o = new List<Dictionary<string, string>>(); var used = ws.RangeUsed(); if (used == null) return o; var rows = used.RowsUsed().ToList(); if (rows.Count == 0) return o;
        string V(ClosedXML.Excel.IXLCell c) => c.Value.IsDateTime ? c.GetDateTime().ToString("yyyy-MM-dd") : c.Value.IsNumber ? c.GetDouble().ToString("0.##########", CultureInfo.InvariantCulture) : c.GetString(); var h = rows[0].Cells().Select(c => c.GetString().Trim()).ToArray();
        foreach (var r in rows.Skip(1)) { var d = new Dictionary<string, string>(); int i = 0; foreach (var c in r.Cells(1, h.Length)) { if (h[i] != "") d[h[i]] = V(c); i++; } o.Add(d); } return o;
    }

    // =================================================================== التكاليف
    public static class Cost
    {
        public static readonly string[] Sections = { "خامات", "قطع غيار", "كرتون", "تعبئة", "زيوت" }; public static string Kind(string sec) => sec switch { "قطع غيار" => "spare", "كرتون" => "carton", "تعبئة" => "packaging", "زيوت" => "oils", _ => "raw" };
        /// <summary>المتوسط المرجح المتحرك: الوارد المسعّر بيحرّكه، غير المسعّر بيدخل بالمتوسط الحالي، والمنصرف بالمتوسط.</summary>
        /// <summary>وارد على المتوسط المرجح (costing.step): الرصيد السالب مالوش قيمة فمايدخلش في المتوسط.</summary>
        public static (double Bal, double Avg, double P) Step(double bal, double avg, double q, double cost) { double p = cost != 0 ? cost : avg, b = Math.Max(bal, 0); return (bal + q, (b * avg + q * p) / (b + q), p); }
        internal static double AvgOf(Sess s, long item, long wid) { double bal = 0, avg = 0; foreach (var (q, c) in s.All("SELECT qty,unit_cost FROM stock_moves WHERE warehouse_id=@w AND item_id=@i ORDER BY date,id", r => (r.IsDBNull(0) ? 0 : r.Dbl(0), r.IsDBNull(1) ? 0 : r.Dbl(1)), ("w", wid), ("i", item))) if (q > 0) (bal, avg, _) = Step(bal, avg, q, c); else bal += q; return R4(avg); }
        /// <summary>منصرف فعلي للإنتاج/الأقسام — مش تحويل ولا جرد ولا إلغاء مشتريات (زي الأستاذ).</summary>
        static bool IsIssue(string kind) => !new[] { "تحويل", "تسوية", "جرد", "مشتريات" }.Any(kind.Contains);
        static readonly string[] NotProduction = { "أول المدة", "افتتاحي", "إلغاء", "استرجاع", "مرتجع", "تسوية", "جرد", "تحويل", "مشتريات", "داخلي" }; internal static bool NotProd(string kind) => NotProduction.Any(kind.Contains);
        static List<Row> Moves(string sec, long item = 0)
        {
            using var s = new Sess(); var l = Rs(s, "id:i item:i date:d qty:n cost:n kind notes ref supplier code name size grp", "SELECT m.id,m.item_id,m.date,m.qty,m.unit_cost,m.kind,m.notes,m.ref_no,m.supplier,i.code,i.name,i.size,i.kind FROM stock_moves m JOIN items i ON i.id=m.item_id WHERE m.warehouse_id=@w" + (item != 0 ? " AND m.item_id=@i" : "") + " ORDER BY m.item_id,m.date,m.id", ("w", Wh.Id(Kind(sec))), ("i", item));
            double bal = 0, avg = 0; long cur = 0; foreach (var r in l) { if (r.L("item") != cur) { cur = r.L("item"); bal = avg = 0; } double q = r.D("qty"), c = r.D("cost"); if (q > 0) { (bal, avg, double p) = Step(bal, avg, q, c); r["price"] = p; r["priced"] = c != 0; } else { r["price"] = avg; r["priced"] = true; bal += q; } r["bal"] = bal; r["avg"] = avg; } return l;
        }
        public static List<Row> Items(string sec, string q = "") => Moves(sec).GroupBy(r => r.L("item")).Select(g => { var r = g.Last(); double b = R4(r.D("bal")), a = R4(r.D("avg")); return new Row { ["id"] = r.L("item"), ["code"] = r.S("code"), ["name"] = r.S("name"), ["grp"] = r.S("grp") != "" ? r.S("grp") : r.S("size"), ["unit"] = Wh.Unit(Kind(sec)), ["balance"] = b, ["avg"] = a, ["value"] = R(b * a) }; }).Where(r => q == "" || r.S("code").Hit(q) || r.S("name").Hit(q)).OrderBy(r => r.S("code"), StringComparer.Ordinal).ToList();
        public static List<Row> Unpriced(string sec, bool priced = false) { using var s = new Sess(); var l = Rs(s, "id:i date:d ref party qty:n code name price:n", "SELECT m.id,m.date,m.ref_no,m.supplier,m.qty,i.code,i.name,m.unit_cost FROM stock_moves m JOIN items i ON i.id=m.item_id WHERE m.warehouse_id=@w AND m.qty>0 AND " + (priced ? "m.unit_cost>0" : "(m.unit_cost=0 OR m.unit_cost IS NULL)") + " ORDER BY m.date DESC,m.id DESC" + Top(3000), ("w", Wh.Id(Kind(sec)))); foreach (var r in l) { r["unit"] = Wh.Unit(Kind(sec)); r["permit"] = MoveNo(r); } return l; }
        public static (double Value, int Count, int Unpriced) Stats(string sec) { var l = Items(sec); return (R(l.Sum(r => r.D("value"))), l.Count, Unpriced(sec).Count); }
        /// <summary>60x60 = 60*60 = ٦٠ × ٦٠ — نفس المقاس بأي كتابة (norm_size).</summary>
        public static string NormSize(string? t) { var c = (t ?? "").Trim().Select(x => x is >= '٠' and <= '٩' ? (char)('0' + (x - '٠')) : x).ToArray(); return System.Text.RegularExpressions.Regex.Replace(new string(c), @"(?<=\d)\s*[xX*×]\s*(?=\d)", "×"); }
        static string MoveNo(Row r) => r.S("ref") != "" ? r.S("ref") : (r.D("qty") < 0 ? "OUT-" : "IN-") + r.L("id");
        public static void Price(long move, double cost) { cost = R4(cost); if (cost <= 0) throw new FinError("اكتب سعر الوحدة"); Row? m; using (var s = new Sess(true)) { m = Rs(s, "id:i qty:n old:n ref code", "SELECT m.id,m.qty,m.unit_cost,m.ref_no,i.code FROM stock_moves m JOIN items i ON i.id=m.item_id WHERE m.id=@i AND m.qty>0", ("i", move)).FirstOrDefault(); if (m == null) throw new FinError("دي مش حركة وارد"); s.Exec("UPDATE stock_moves SET unit_cost=@c WHERE id=@i", ("c", cost), ("i", move)); s.Commit(); } double old = m.D("old"); Audit(old > 0 ? "تعديل سعر إذن" : "تسعير إذن", MoveNo(m), m.S("code") + " — " + (old > 0 ? $"{old:N4} ← " : "") + $"{cost:N4}", Session.Name); }
        public static List<Row> Card(string sec, long item) { var l = Moves(sec, item); foreach (var r in l) { double q = r.D("qty"); r["value"] = R(q * r.D("price")); r["price"] = R4(q > 0 ? r.D("cost") : r.D("avg")); r["bal"] = R4(r.D("bal")); r["avg"] = R4(r.D("avg")); } return l; }
        static bool In(Row r, DateOnly? a, DateOnly? b) => (a == null || r.Dt("date") >= a) && (b == null || r.Dt("date") <= b);
        public static List<Row> Issues(string sec, DateOnly? d1, DateOnly? d2) => Moves(sec).Where(r => r.D("qty") <= 0 && IsIssue(r.S("kind")) && In(r, d1, d2)).OrderByDescending(r => r.Dt("date")).ThenByDescending(r => r.L("id")).Select(r => { double q = R4(-r.D("qty")); r["value"] = R(-r.D("qty") * r.D("avg")); r["qty"] = q; r["unit_cost"] = R4(r.D("avg")); r["dept"] = r.S("notes").Split(" — ")[0].Trim() is { Length: > 0 } dp ? dp : "غير محدّد"; return r; }).ToList();
        public static List<Row> Receipts(string sec, DateOnly? d1, DateOnly? d2) => Moves(sec).Where(r => r.D("qty") > 0 && In(r, d1, d2)).OrderByDescending(r => r.Dt("date")).ThenByDescending(r => r.L("id")).Select(r => { r["value"] = R(r.D("qty") * r.D("price")); r["unit_cost"] = R4(r.D("price")); return r; }).ToList();
        public static List<Row> Depts(string sec, DateOnly? d1, DateOnly? d2) { var l = Issues(sec, d1, d2).GroupBy(r => r.S("dept")).Select(g => new Row { ["dept"] = g.Key, ["count"] = (long)g.Count(), ["qty"] = R4(g.Sum(x => x.D("qty"))), ["value"] = R(g.Sum(x => x.D("value"))) }).OrderByDescending(r => r.D("value")).ToList(); double t = l.Sum(r => r.D("value")); foreach (var r in l) r["pct"] = t == 0 ? 0 : r.D("value") / t * 100; return l; }
        public static void EditItem(long id, string code, string name, string grp) { if (code == "" || name == "") throw new FinError("اكتب الكود والاسم"); string was, now = $"{code} — {name} — {grp}"; using (var s = new Sess(true)) { if (s.One("SELECT id FROM items WHERE code=@c AND id<>@i", ("c", code), ("i", id)) != null) throw new FinError("الكود موجود لصنف تاني"); was = s.All("SELECT code,name,kind FROM items WHERE id=@i", r => $"{r.Str(0)} — {r.Str(1)} — {r.Str(2)}", ("i", id)).FirstOrDefault() ?? ""; s.Exec("UPDATE items SET code=@c,name=@n,kind=@k WHERE id=@i", ("c", code), ("n", name), ("k", grp), ("i", id)); s.Commit(); } if (was != now) Audit("تعديل صنف من التكاليف", code, $"{was} ← {now}", Session.Name); }

        public static (double C, double P, double T) Meter(double cp, double cm, double cpp, double pp, double wp) { double c = cm > 0 ? cp * (1 + wp / 100) / cm : 0, p = cm > 0 && cpp > 0 ? pp / (cm * cpp) : 0; return (R4(c), R4(p), R4(c + p)); }
        public static List<Row> Boms() { using var s = new Sess(); var l = Rs(s, "id:i size carton_item cp:n cm:n cpp:n pp:n wp:n", "SELECT id,size,carton_item,carton_price,carton_meters,cartons_per_pallet,pallet_price,waste_pct FROM cost_bom ORDER BY size"); foreach (var r in l) { var m = Meter(r.D("cp"), r.D("cm"), r.D("cpp"), r.D("pp"), r.D("wp")); r["c"] = m.C; r["p"] = m.P; r["t"] = m.T; } return l; }
        static void Up(Sess s, string t, string key, string val, (string, object?)[] v) { if (s.Exec($"UPDATE {t} SET {string.Join(",", v.Select(x => $"[{x.Item1}]=@{x.Item1}"))} WHERE [{key}]=@key_", v.Append(("key_", val)).ToArray()) == 0) s.Insert(t, v.Prepend((key, val)).ToArray()); }
        public static void SaveBom(string size, string item, double cp, double cm, double cpp, double pp, double wp)
        {
            size = NormSize(size); if (size == "") throw new FinError("اكتب المقاس"); foreach (var x in new[] { cp, cm, cpp, pp, wp }) Pos(x); if (R4(cp) <= 0 && R4(pp) <= 0) throw new FinError("اكتب سعر الكرتونة أو البالتة"); if (R4(cm) <= 0) throw new FinError("اكتب أمتار الكرتونة"); if (R4(pp) > 0 && R4(cpp) <= 0) throw new FinError("اكتب عدد الكراتين في البالتة");
            using (var s = new Sess(true))
            {
                long id = s.All("SELECT id,size FROM cost_bom", r => (r.Lng(0), r.Str(1))).FirstOrDefault(x => NormSize(x.Item2) == size).Item1; var v = new List<(string, object?)> { ("size", size), ("carton_item", item), ("carton_price", R4(cp)), ("carton_meters", R4(cm)), ("cartons_per_pallet", R4(cpp)), ("pallet_price", R4(pp)), ("waste_pct", R4(wp)) };
                if (id == 0) { v.Add(("notes", "")); s.Insert("cost_bom", v.ToArray()); } else s.Exec("UPDATE cost_bom SET " + string.Join(",", v.Select(x => $"{x.Item1}=@{x.Item1}")) + " WHERE id=@i", v.Select(x => (x.Item1, x.Item2)).Append(("i", (object?)id)).ToArray()); s.Commit();
            }
            Audit("حفظ معيار تعبئة", size, $"كرتونة {R4(cp)} / {R4(cm)} م² — بالتة {R4(pp)} / {R4(cpp)}", Session.Name);
        }
        public static bool HasBom(string size) => Boms().Any(b => NormSize(b.S("size")) == NormSize(size));
        public static List<Row> Recipes() { using var s = new Sess(); var l = Rs(s, "id:i code name kind comp notes", "SELECT id,code,name,kind,components,notes FROM recipes ORDER BY kind,code"); foreach (var r in l) { var a = Js(r.S("comp")) as JsonArray ?? new(); r["comp_txt"] = string.Join(" + ", a.Select(x => $"{x?["name"]} {x?["pct"]}%")); r["cost"] = R(a.Sum(x => Jn(x?["pct"]) / 100 * Jn(x?["price"]))); } return l; }
        static JsonNode? Js(string t) { try { return JsonNode.Parse(t == "" ? "null" : t); } catch (JsonException) { return null; } } static double Jn(JsonNode? n) => Dn(n?.ToString() ?? "");
        /// <summary>id = تعديل خلطة موجودة. من غيره = جديدة، والكود الموجود مرفوض عشان مكوّنات القديمة ماتتمسحش (save_recipe).</summary>
        public static void SaveRecipe(string code, string name, string kind, IEnumerable<(string N, double P, double C)> comp, long id = 0)
        {
            if (code == "") throw new FinError("اكتب كود الخلطة"); var l = comp.Where(x => x.N != "" && x.P > 0).ToList(); if (l.Count == 0) throw new FinError("اكتب خامة واحدة على الأقل ونسبتها"); double t = l.Sum(x => x.P); if (t > 100.01) throw new FinError($"مجموع النسب {t:0.##}% — مينفعش يعدّي 100%");
            var a = new JsonArray(l.Select(x => (JsonNode)new JsonObject { ["name"] = x.N, ["pct"] = x.P, ["price"] = Pos(x.C) }).ToArray()); using var s = new Sess(true); if (s.One("SELECT id FROM recipes WHERE code=@s AND id<>@i", ("s", code), ("i", id)) != null) throw new FinError($"الكود «{code}» موجود لخلطة تانية — لو عايز تغيّرها اختارها ودوس «تعديل المكوّنات»");
            if (id == 0) s.Insert("recipes", ("code", code), ("name", name), ("kind", kind), ("components", a.ToJsonString(Ju)), ("notes", "")); else s.Exec("UPDATE recipes SET code=@c,name=@n,kind=@k,components=@m WHERE id=@i", ("c", code), ("n", name), ("k", kind), ("m", a.ToJsonString(Ju)), ("i", id)); s.Commit();
        }
        public static List<(string N, double P, double C)> Components(Row r) => (Js(r.S("comp")) as JsonArray ?? new()).Select(x => (x?["name"]?.ToString() ?? "", Jn(x?["pct"]), Jn(x?["price"]))).ToList();
        public static List<Row> Designs(string q = "") { var w = new W().And("active=1").Like(q, "code", "name", "size"); using var s = new Sess(); var l = Rs(s, "id:i code name size machine total:n ink:n colors", "SELECT id,code,name,size,machine,total_grmq,ink_cost_m2,colors FROM design_cards" + w.Sql + " ORDER BY code", w.Ps); foreach (var r in l) r["txt"] = Js(r.S("colors")) is JsonObject o ? string.Join(" · ", o.Select(x => $"{x.Key}:{x.Value}")) : ""; foreach (var r in l) r["price"] = r.D("total") > 0 ? R(r.D("ink") / r.D("total") * 1000) : 0; return l; }
        public static readonly string[] Inks = { "أزرق", "بيج", "أسود", "وردي", "أصفر", "برتقالي" };
        public static Dictionary<string, double> Colors(Row r) => Js(r.S("colors")) is JsonObject o ? o.ToDictionary(x => x.Key, x => Jn(x.Value)) : new();
        /// <summary>id = تعديل بطاقة موجودة. من غيره = جديدة والكود الموجود مرفوض (save_design).</summary>
        public static void SaveDesign(string code, string name, string size, string machine, IEnumerable<(string, double)> colors, double inkPrice, long id = 0)
        {
            if (code == "") throw new FinError("اكتب كود التصميم"); var o = new JsonObject(); double t = 0, old = 0; foreach (var (k, v) in colors) if (Pos(v) > 0) { o[k] = v; t += v; } if (t <= 0) throw new FinError("اكتب معدل لون واحد على الأقل"); if (Pos(inkPrice) <= 0) throw new FinError("اكتب سعر كيلو الحبر"); double ink = R4(t * inkPrice / 1000); bool edit = id != 0;
            using (var s = new Sess(true))
            {
                var has = s.All("SELECT id,active FROM design_cards WHERE code=@c AND id<>@i", r => (Id: r.Lng(0), On: r.Lng(1) != 0), ("c", code), ("i", id)); if (has.Any(x => x.On) || (has.Count > 0 && edit)) throw new FinError($"الكود «{code}» موجود لتصميم تاني — لو عايز تغيّره اختاره ودوس «تعديل البطاقة»"); if (has.Count > 0) id = has[0].Id; if (edit) old = s.Num("SELECT ink_cost_m2 FROM design_cards WHERE id=@i", ("i", id));
                var u = new (string, object?)[] { ("code", code), ("name", name), ("size", NormSize(size)), ("machine", machine), ("colors", o.ToJsonString(Ju)), ("total_grmq", R4(t)), ("ink_cost_m2", ink), ("active", true) }; if (id == 0) s.Insert("design_cards", u); else s.Exec("UPDATE design_cards SET " + string.Join(",", u.Select(x => $"{x.Item1}=@{x.Item1}")) + " WHERE id=@i", u.Append(("i", (object?)id)).ToArray()); s.Commit();
            }
            Audit(edit ? "تعديل بطاقة تصميم" : "بطاقة تصميم جديدة", code, "تكلفة الحبر/م²: " + (edit ? $"{old:N4} ← " : "") + $"{ink:N4}", Session.Name);
        }
        public static List<Row> Census(DateOnly? d1, DateOnly? d2) { var w = new W().From("date", d1).To("date", d2); using var s = new Sess(); var l = Rs(s, "id:i date:d line design size first:n second:n commercial:n fourth:n", "SELECT id,date,line,design,size,[first],[second],commercial,fourth FROM production_runs" + w.Sql + " ORDER BY date DESC,id DESC" + Top(5000), w.Ps); foreach (var r in l) r["total"] = R(r.D("first") + r.D("second") + r.D("commercial") + r.D("fourth")); return l; }
        static void InsRun(Sess s, DateOnly d, string line, string design, string size, double[] v) => s.Insert("production_runs", ("date", d), ("line", line), ("design", design), ("size", NormSize(size)), ("first", R4(v[0])), ("second", R4(v[1])), ("commercial", R4(v[2])), ("fourth", R4(v[3])), ("notes", ""), ("created_by", Session.Name), ("created_at", DateTime.Now));
        public static void AddRun(DateOnly d, string line, string design, string size, double[] v) { foreach (var x in v) Pos(x); if (v.All(x => R4(x) == 0)) throw new FinError("اكتب كمية فرز واحد على الأقل"); using (var s = new Sess(true)) { InsRun(s, d, line, design, size, v); s.Commit(); } Audit("حصر إنتاج", $"{d:dd/MM/yyyy} — {line} — {design} {NormSize(size)}", $"{v.Sum():N2} م²", Session.Name); }
        /// <summary>كله أو مفيش: سطر غلط بيوقف الاستيراد برقمه، والسطر المتسجّل قبل كده بالظبط بيتساب.</summary>
        public static ImpResult ImportRuns(string path, bool apply)
        {
            var res = new ImpResult(); var add = new List<(DateOnly D, string L, string G, string Z, double[] V)>(); int n = 1, skip = 0; string Key(DateOnly d, string l, string g, string z, double[] v) => $"{d:yyyyMMdd}|{l}|{g}|{NormSize(z)}|{string.Join("|", v.Select(x => R4(x).ToString("0.####", CultureInfo.InvariantCulture)))}";
            using (var s = new Sess(apply))
            {
                var have = s.All("SELECT date,line,design,size,[first],[second],commercial,fourth FROM production_runs", r => Key(Date(r, 0) ?? default, r.Str(1), r.Str(2), r.Str(3), new[] { r.Dbl(4), r.Dbl(5), r.Dbl(6), r.Dbl(7) })).ToHashSet();
                foreach (var r in ReadSheet(path))
                {
                    n++; string G(string k) => r.GetValueOrDefault(k, "").Trim(); if (r.Values.All(x => x.Trim() == "") || (G("التصميم") == "" && Norm(G("التاريخ")).Contains(Norm("إجمالي")))) continue;
                    try
                    {
                        if (G("التاريخ") == "") throw new FinError("التاريخ فاضي"); var d = Wh.Day(G("التاريخ"), Today); var v = new[] { "فرز أول م²", "فرز ثاني م²", "تجاري م²", "رابع/كسر م²" }.Select(k => G(k) == "" ? 0 : NumOr(G(k), k)).ToArray(); if (v.Any(x => x < 0)) throw new FinError("الكمية بالسالب"); if (v.All(x => R4(x) == 0)) throw new FinError("كل الكميات أصفار");
                        if (have.Contains(Key(d, G("الخط"), G("التصميم"), G("المقاس"), v))) { skip++; continue; } add.Add((d, G("الخط"), G("التصميم"), G("المقاس"), v)); res.New++; res.Preview.Add($"{d:dd/MM/yyyy} — {G("الخط")} — {G("التصميم")} — {NormSize(G("المقاس"))} — {v.Sum():0.##}");
                    }
                    catch (FinError e) { res.Errors.Add($"سطر {n}: {e.Message}"); }
                }
                if (res.Errors.Count > 0) { res.New = 0; res.Preview.Clear(); res.Errors.Insert(0, "مش هيتسجّل حاجة لحد ما السطور دي تتصلّح:"); return res; }
                if (skip > 0) res.Preview.Insert(0, $"متسجّل قبل كده واتساب: {skip} سطر"); if (apply) { foreach (var x in add) InsRun(s, x.D, x.L, x.G, x.Z, x.V); s.Commit(); }
            }
            if (apply && add.Count > 0) Audit("استيراد حصر إنتاج", $"{add.Count} سطر", $"متسجّل قبل كده: {skip}", Session.Name); return res;
        }
        public static Func<string, bool, ImpResult> ImportPrices(string sec) => (path, apply) =>
        {
            var res = new ImpResult(); long w = Wh.Id(Kind(sec)); int moves; using (var s = new Sess(apply)) { const string cond = " WHERE warehouse_id=@w AND item_id=@i AND qty>0 AND (unit_cost=0 OR unit_cost IS NULL)";
            foreach (var r in ReadSheet(path)) { string c = r.GetValueOrDefault("كود الصنف", "").Trim(); double p = R4(Dn(r.GetValueOrDefault("سعر الوحدة", ""))); if (c == "" || r.GetValueOrDefault("سعر الوحدة", "").Trim() == "") continue; if (p <= 0) { res.Errors.Add($"«{c}»: السعر «{r.GetValueOrDefault("سعر الوحدة", "")}» مش مظبوط"); continue; } if (s.One("SELECT id FROM items WHERE code=@c", ("c", c)) is not { } i) { res.Errors.Add($"الصنف «{c}» مش موجود"); continue; } int n = (int)s.Num("SELECT COUNT(*) FROM stock_moves" + cond, ("w", w), ("i", i)); if (n == 0) { res.Errors.Add($"«{c}»: مفيش حركات وارد من غير سعر"); continue; } res.Updated += n; res.Preview.Add($"{c} — {p:0.####} — {n} حركة"); if (apply) s.Exec("UPDATE stock_moves SET unit_cost=@p" + cond, ("p", p), ("w", w), ("i", i)); }
            if (apply) s.Commit(); moves = res.Updated; } if (apply && moves > 0) Audit("استيراد أسعار تكاليف", sec, $"{moves} حركة", Session.Name); return res;
        };
        public static (double Ink, double Pack, double Total, string Size) Product(string design, string size) { double ink = 0, pack = 0; if (design != "" && Designs().FirstOrDefault(x => x.S("code") == design) is { } d) { ink = d.D("ink"); if (size == "") size = d.S("size"); } if (size != "" && Boms().FirstOrDefault(x => NormSize(x.S("size")) == NormSize(size)) is { } b) pack = b.D("t"); return (R4(ink), R4(pack), R4(ink + pack), size); }
        public static (double Census, double Added, double Diff) Cps(DateOnly? d1, DateOnly? d2) { double c = R(Census(d1, d2).Sum(r => r.D("total"))); var w = new W().And("warehouse_id IN (@w,@we)", ("w", Wh.Id("finished")), ("we", Wh.Id("export"))).And("qty>0").From("date", d1).To("date", d2); foreach (var x in NotProduction.Select((k, i) => (k, i))) w.And($"COALESCE(kind,'') NOT LIKE @np{x.i}", ($"np{x.i}", $"%{x.k}%")); using var s = new Sess(); double a = R(s.Num("SELECT COALESCE(SUM(qty),0) FROM stock_moves" + w.Sql, w.Ps)); return (c, a, R(c - a)); }
    }
}
