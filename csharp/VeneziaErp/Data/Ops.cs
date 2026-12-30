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
    public static class Wh
    {
        public static readonly (string Kind, string Name, string Unit)[] Kinds = { ("finished", "مخزن الإنتاج التام", "كرتونة"), ("spare", "مخزن قطع الغيار", "عدد"), ("carton", "مخزن الكرتون", "كرتونة"), ("packaging", "مخزن مهمات التعبئة والتغليف", "وحدة"), ("raw", "مخزن المواد الخام", "طن/كجم"), ("oils", "مخزن الزيوت والشحومات", "لتر/عدد") };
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
            s.Exec("UPDATE warehouses SET name=@n WHERE id=@i", ("n", name), ("i", id)); s.Commit();
        }
        public static void SetActive(long id, bool active) { using var s = new Sess(true); s.Exec("UPDATE warehouses SET active=@a WHERE id=@i", ("a", active), ("i", id)); s.Commit(); }
        public static List<string> ItemLabels() { using var s = new Sess(); return s.All("SELECT code,name FROM items ORDER BY code" + Top(6000), r => $"{r.Str(0)} — {r.Str(1)}"); }
        public static (long Id, string Code, string Name) Item(string text)
        { string c = text.Split(" — ")[0].Trim(); if (c == "") throw new FinError("اختار الصنف الأول"); using var s = new Sess(); var l = s.All("SELECT id,code,name FROM items WHERE code=@c", r => (r.Lng(0), r.Str(1), r.Str(2)), ("c", c)); return l.Count > 0 ? l[0] : throw new FinError($"الصنف «{text}» مش موجود في دليل الأصناف"); }

        public static Row Summary(long wid)
        {
            using var s = new Sess(); var r = s.All("SELECT COALESCE(SUM(qty),0),COALESCE(SUM(boxes),0) FROM stock_moves WHERE warehouse_id=@w GROUP BY item_id", x => (Q: x.Dbl(0), B: x.Dbl(1)), ("w", wid)); double V((double Q, double B) x) => x.B != 0 ? x.B : x.Q;
            double T(string sg) => R(Math.Abs(s.Num($"SELECT COALESCE(SUM(boxes),0) FROM stock_moves WHERE warehouse_id=@w AND date=@d AND (qty{sg}0 OR boxes{sg}0)", ("w", wid), ("d", Today))));
            return new Row { ["n"] = (long)r.Count, ["boxes"] = R(r.Sum(x => x.B)), ["low"] = (long)r.Count(x => V(x) > 0 && V(x) <= 10), ["out"] = (long)r.Count(x => Math.Abs(x.Q) < .001 && Math.Abs(x.B) < .001), ["tin"] = T(">"), ["tout"] = T("<") };
        }
        public static double[] TodaySales(long wid)
        {
            using var s = new Sess(); double P(params string[] k) => R(s.Num("SELECT COALESCE(SUM(-boxes),0) FROM stock_moves WHERE warehouse_id=@w AND date=@d AND qty<0" + (k.Length == 0 ? "" : " AND (" + string.Join(" OR ", k.Select((_, i) => $"kind LIKE @k{i}")) + ")"), k.Select((x, i) => ($"k{i}", (object?)$"%{x}%")).Append(("w", wid)).Append(("d", (object?)Today)).ToArray()));
            return new[] { P("مبيعات", "تسليم", "محلي"), P("تصدير"), P("دعاية"), P() };
        }
        public static List<Row> Moves(long wid, string dir, DateOnly? d1, DateOnly? d2, string q)
        {
            var w = new W().And("m.warehouse_id=@w", ("w", wid)).From("m.date", d1).To("m.date", d2).Like(q, "i.code", "i.name", "m.notes", "m.kind", "m.supplier", "m.ref_no"); if (dir != "") w.And(dir == "in" ? "(m.qty>0 OR m.boxes>0)" : "(m.qty<0 OR m.boxes<0)"); using var s = new Sess();
            var l = Rs(s, "id:i date:d kind qty:n boxes:n notes user code name supplier ref_no unit_cost:n", "SELECT m.id,m.date,m.kind,m.qty,m.boxes,m.notes,m.created_by,i.code,i.name,m.supplier,m.ref_no,m.unit_cost FROM stock_moves m JOIN items i ON i.id=m.item_id" + w.Sql + " ORDER BY m.date DESC,m.id DESC" + Top(1000), w.Ps);
            foreach (var r in l) { r["value"] = R(Math.Abs(r.D("boxes") != 0 ? r.D("boxes") : r.D("qty")) * r.D("unit_cost")); r["number"] = r.S("ref_no") != "" ? r.S("ref_no") : $"{(r.D("qty") >= 0 ? "IN" : "OUT")}-{r.L("id")}"; } return l;
        }
        public static List<Row> Balances(long wid, string q, string st)
        {
            var w = new W().And("m.warehouse_id=@w", ("w", wid)).Like(q, "i.code", "i.name"); using var s = new Sess();
            var l = Rs(s, "id:i code name size group qty:n boxes:n", "SELECT i.id,i.code,i.name,i.size,i.kind,SUM(m.qty),SUM(m.boxes) FROM stock_moves m JOIN items i ON i.id=m.item_id" + w.Sql + " GROUP BY i.id,i.code,i.name,i.size,i.kind ORDER BY i.code", w.Ps);
            foreach (var r in l) { double b = R(r.D("boxes")), y = R(r.D("qty")); r["boxes"] = b; r["qty"] = y; r["state"] = Math.Abs(b) < .001 && Math.Abs(y) < .001 ? "نافد" : (b != 0 ? b : y) <= 10 ? "منخفض" : "متوفر"; } return st == "" ? l : l.Where(r => r.S("state") == st).ToList();
        }
        public static (double Open, double In, double Out, double Bal, List<Row> Rows) BinCard(long item, long wid, DateOnly? d1, DateOnly? d2)
        {
            using var s = new Sess(); double ob = 0, oq = 0; if (d1 != null) { var o = s.All("SELECT COALESCE(SUM(boxes),0),COALESCE(SUM(qty),0) FROM stock_moves WHERE warehouse_id=@w AND item_id=@i AND date<@d", r => (r.Dbl(0), r.Dbl(1)), ("w", wid), ("i", item), ("d", d1))[0]; ob = o.Item1; oq = o.Item2; }
            var w = new W().And("warehouse_id=@w", ("w", wid)).And("item_id=@i", ("i", item)).From("date", d1).To("date", d2); var l = Rs(s, "id:i date:d kind source b:n q:n user", "SELECT id,date,kind,notes,boxes,qty,created_by FROM stock_moves" + w.Sql + " ORDER BY date,id", w.Ps); double rb = R(ob), rq = R(oq), tin = 0, tout = 0;
            foreach (var r in l) { double b = r.D("b"), q = r.D("q"); rb = R(rb + b); rq = R(rq + q); if (b >= 0) tin += b; else tout -= b; r["number"] = r.S("id"); r["vin"] = b >= 0 ? R(b) : 0.0; r["vout"] = b < 0 ? R(-b) : 0.0; r["qvin"] = q > 0 ? R(q) : 0.0; r["qvout"] = q < 0 ? R(-q) : 0.0; r["running"] = rb; r["running_qty"] = rq; }
            return (R(ob), R(tin), R(tout), R(ob + tin - tout), l);
        }
        public static List<Row> Groups(long wid, string q)
        {
            using var s = new Sess(); var cost = s.All("SELECT item_id,MAX(unit_cost) FROM stock_moves WHERE warehouse_id=@w AND unit_cost>0 GROUP BY item_id", r => (r.Lng(0), r.Dbl(1)), ("w", wid)).ToDictionary(x => x.Item1, x => x.Item2);
            return Rs(s, "id:i group qty:n boxes:n", "SELECT i.id,i.kind,SUM(m.qty),SUM(m.boxes) FROM stock_moves m JOIN items i ON i.id=m.item_id WHERE m.warehouse_id=@w GROUP BY i.id,i.kind", ("w", wid)).GroupBy(r => r.S("group") == "" ? "— بدون مجموعة —" : r.S("group")).Where(g => q == "" || g.Key.Contains(q))
                .Select(g => new Row { ["group"] = g.Key, ["items"] = (long)g.Count(), ["qty"] = R(g.Sum(x => x.D("qty"))), ["boxes"] = R(g.Sum(x => x.D("boxes"))), ["value"] = R(g.Sum(x => Math.Abs(x.D("boxes") != 0 ? x.D("boxes") : x.D("qty")) * cost.GetValueOrDefault(x.L("id")))) }).OrderByDescending(r => r.D("value")).ToList();
        }
        static bool CountsOnly(Sess s, long wid) => s.One("SELECT kind FROM warehouses WHERE id=@i", ("i", wid)) is string k && k != "" && k != "finished";
        public static void AddMove(long item, long wid, double qty, double boxes, string kind, DateOnly date, string notes, string user, string supplier = "", string refNo = "", double cost = 0)
        {
            if (item == 0 || wid == 0) throw new FinError("اختار الصنف والمخزن"); if (qty == 0 && boxes == 0) throw new FinError("اكتب الكمية"); using var s = new Sess(true); if (qty == 0 && CountsOnly(s, wid)) qty = boxes;      // مخازن الخامات والقطع: الكمية = العدد (التكاليف بتقرا من الكمية)
            s.Insert("stock_moves", ("date", date), ("item_id", item), ("warehouse_id", wid), ("qty", qty), ("boxes", boxes), ("kind", kind), ("invoice_id", null), ("notes", notes), ("created_by", user), ("created_at", DateTime.Now), ("supplier", supplier.Trim()), ("ref_no", refNo.Trim()), ("unit_cost", cost)); s.Commit();
        }
        /// <summary>تحويل رصيد صنف من مخزن لمخزن (حركتين مربوطتين: صادر -qty من المصدر + وارد +qty للهدف) — بيتأكد إن رصيد المصدر يكفي. نقل transfer_stock من البايثون.</summary>
        public static void Transfer(long item, long fromWid, long toWid, double qty, double boxes, string user, DateOnly date, string notes)
        {
            if (item == 0) throw new FinError("اختار الصنف");
            if (fromWid == 0 || toWid == 0) throw new FinError("اختار المخزن المصدر والهدف");
            if (fromWid == toWid) throw new FinError("المخزن المصدر والهدف لازم يكونوا مختلفين");
            if (qty <= 0 && boxes <= 0) throw new FinError("اكتب الكمية");
            using var s = new Sess(true);
            double bal = Convert.ToDouble(s.One("SELECT COALESCE(SUM(qty),0) FROM stock_moves WHERE item_id=@i AND warehouse_id=@w", ("i", item), ("w", fromWid)) ?? 0.0);
            if (qty > bal + 0.0001) throw new FinError($"الرصيد في المخزن المصدر ({bal:N2} م²) أقل من كمية التحويل ({qty:N2} م²)");
            string nt = string.IsNullOrWhiteSpace(notes) ? "تحويل بين المخازن" : notes.Trim();
            double fq = qty, tq = qty;                                   // مخازن العدد: الكمية = العدد (زي AddMove)
            if (fq == 0 && CountsOnly(s, fromWid)) fq = boxes;
            if (tq == 0 && CountsOnly(s, toWid)) tq = boxes;
            s.Insert("stock_moves", ("date", date), ("item_id", item), ("warehouse_id", fromWid), ("qty", -fq), ("boxes", -boxes), ("kind", "تحويل صادر"), ("invoice_id", null), ("notes", nt), ("created_by", user), ("created_at", DateTime.Now), ("supplier", ""), ("ref_no", ""), ("unit_cost", 0.0));
            s.Insert("stock_moves", ("date", date), ("item_id", item), ("warehouse_id", toWid), ("qty", tq), ("boxes", boxes), ("kind", "تحويل وارد"), ("invoice_id", null), ("notes", nt), ("created_by", user), ("created_at", DateTime.Now), ("supplier", ""), ("ref_no", ""), ("unit_cost", 0.0));
            s.Commit();
        }

        /// <summary>آخر 300 حركة تحويل بين المخازن (للعرض) — صادر/وارد، بالقيم المطلقة.</summary>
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
            Pos(actual, "الرصيد الفعلي"); var c = BinCard(item, wid, null, null); double rq = R(c.Rows.Count > 0 ? c.Rows[^1].D("running_qty") : 0); bool only; using (var s = new Sess()) only = CountsOnly(s, wid);
            if (only)        // العدد والكمية يتظبطوا سوا على الفعلي
            {
                double bk = c.Bal != 0 ? c.Bal : rq; if (Math.Abs(actual - bk) < .0001) return "الرصيد مطابق — مفيش تسوية";
                using var s = new Sess(true); s.Insert("stock_moves", ("date", Today), ("item_id", item), ("warehouse_id", wid), ("qty", R(actual - rq)), ("boxes", R(actual - c.Bal)), ("kind", "تسوية جرد"), ("invoice_id", null), ("notes", $"جرد فعلي: كان {bk:0.##} وبقى {actual:0.##}"), ("created_by", user), ("created_at", DateTime.Now), ("supplier", ""), ("ref_no", ""), ("unit_cost", 0.0)); s.Commit(); return $"اتعملت تسوية بالفرق {actual - bk:+0.##;-0.##} ✓";
            }
            double now = boxes ? c.Bal : R(c.Rows.Count > 0 ? c.Rows[^1].D("running_qty") : 0), d = R(actual - now); if (Math.Abs(d) < .001) return "الرصيد مطابق — مفيش تسوية";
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

        /// <summary>استيراد رصيد أول المدة أو حركات (import_opening / import_moves).</summary>
        public static Func<string, bool, ImpResult> Import(long wid, bool moves) => (path, apply) =>
        {
            var res = new ImpResult(); using var s = new Sess(apply); int n = 1; bool only = CountsOnly(s, wid);
            foreach (var row in ReadSheet(path))
            {
                n++; string G(params string[] k) => k.Select(x => row.GetValueOrDefault(x, "").Trim()).FirstOrDefault(x => x != "") ?? ""; string code = G("كود الصنف", "الكود", "كود"); if (code == "") { if (row.Values.Any(v => v.Trim() != "")) res.Errors.Add($"سطر {n}: كود الصنف فاضي"); continue; }
                if (s.One("SELECT id FROM items WHERE code=@c", ("c", code)) is not { } iid) { res.Errors.Add($"سطر {n}: الصنف «{code}» مش موجود في دليل الأصناف"); continue; }
                string kind = moves ? (G("نوع الحركة", "الحركة") is { Length: > 0 } k0 ? k0 : "إضافة") : "رصيد أول المدة"; int sg = moves && new[] { "صرف", "منصرف", "خصم", "إخراج" }.Any(kind.Contains) ? -1 : 1; double b = sg * Dn(G("الكمية", "العدد", "الكراتين", "الرصيد")), q = sg * Dn(G("م²", "المتر", "م2", "المتر المربع"));
                if (b == 0 && q == 0) { res.Errors.Add($"سطر {n}: مفيش كمية"); continue; } if (q == 0 && only) q = b; var d = DateOnly.TryParse(G("التاريخ").Split(' ')[0], CultureInfo.InvariantCulture, out var dd) ? dd : moves ? Today : new DateOnly(Today.Year, 1, 1); res.New++; res.Preview.Add($"{code} — {kind} — {b:0.##} — {d:yyyy-MM-dd}");
                if (apply) s.Insert("stock_moves", ("date", d), ("item_id", iid), ("warehouse_id", wid), ("qty", q), ("boxes", b), ("kind", kind), ("invoice_id", null), ("notes", moves ? (G("البيان", "ملاحظة", "الجهة") is { Length: > 0 } nt ? nt : "استيراد حركة") : "رصيد أول المدة (استيراد)"), ("created_by", Session.Name), ("created_at", DateTime.Now), ("supplier", ""), ("ref_no", ""), ("unit_cost", 0.0));
            }
            if (apply) s.Commit(); return res;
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
        static List<Row> Moves(string sec, long item = 0)
        {
            using var s = new Sess(); var l = Rs(s, "id:i item:i date:d qty:n cost:n kind notes ref supplier code name size grp", "SELECT m.id,m.item_id,m.date,m.qty,m.unit_cost,m.kind,m.notes,m.ref_no,m.supplier,i.code,i.name,i.size,i.kind FROM stock_moves m JOIN items i ON i.id=m.item_id WHERE m.warehouse_id=@w" + (item != 0 ? " AND m.item_id=@i" : "") + " ORDER BY m.item_id,m.date,m.id", ("w", Wh.Id(Kind(sec))), ("i", item));
            double bal = 0, avg = 0; long cur = 0; foreach (var r in l) { if (r.L("item") != cur) { cur = r.L("item"); bal = avg = 0; } double q = r.D("qty"), c = r.D("cost"); if (q > 0) { double p = c != 0 ? c : avg, nb = bal + q; if (nb > 0) avg = (bal * avg + q * p) / nb; bal = nb; r["price"] = p; r["priced"] = c != 0; } else { r["price"] = avg; r["priced"] = true; bal += q; } r["bal"] = bal; r["avg"] = avg; } return l;
        }
        public static List<Row> Items(string sec, string q = "") => Moves(sec).GroupBy(r => r.L("item")).Select(g => { var r = g.Last(); double b = R4(r.D("bal")), a = R4(r.D("avg")); return new Row { ["id"] = r.L("item"), ["code"] = r.S("code"), ["name"] = r.S("name"), ["grp"] = r.S("grp") != "" ? r.S("grp") : r.S("size"), ["unit"] = Wh.Unit(Kind(sec)), ["balance"] = b, ["avg"] = a, ["value"] = R(b * a) }; }).Where(r => q == "" || r.S("code").Contains(q, StringComparison.OrdinalIgnoreCase) || r.S("name").Contains(q, StringComparison.OrdinalIgnoreCase)).OrderBy(r => r.S("code"), StringComparer.Ordinal).ToList();
        public static List<Row> Unpriced(string sec) { using var s = new Sess(); var l = Rs(s, "id:i date:d permit party qty:n code name", "SELECT m.id,m.date,m.ref_no,m.supplier,m.qty,i.code,i.name FROM stock_moves m JOIN items i ON i.id=m.item_id WHERE m.warehouse_id=@w AND m.qty>0 AND (m.unit_cost=0 OR m.unit_cost IS NULL) ORDER BY m.date DESC,m.id DESC" + Top(3000), ("w", Wh.Id(Kind(sec)))); foreach (var r in l) r["unit"] = Wh.Unit(Kind(sec)); return l; }
        public static (double Value, int Count, int Unpriced) Stats(string sec) { var l = Items(sec); return (R(l.Sum(r => r.D("value"))), l.Count, Unpriced(sec).Count); }
        public static void Price(long move, double cost) { cost = R4(cost); if (cost <= 0) throw new FinError("اكتب سعر الوحدة"); using var s = new Sess(true); if (s.Exec("UPDATE stock_moves SET unit_cost=@c WHERE id=@i AND qty>0", ("c", cost), ("i", move)) == 0) throw new FinError("دي مش حركة وارد"); s.Commit(); }
        public static List<Row> Card(string sec, long item) { var l = Moves(sec, item); foreach (var r in l) { double q = r.D("qty"); r["value"] = R(q * r.D("price")); r["price"] = R4(q > 0 ? r.D("cost") : r.D("avg")); r["bal"] = R4(r.D("bal")); r["avg"] = R4(r.D("avg")); } return l; }
        static bool In(Row r, DateOnly? a, DateOnly? b) => (a == null || r.Dt("date") >= a) && (b == null || r.Dt("date") <= b);
        public static List<Row> Issues(string sec, DateOnly? d1, DateOnly? d2) => Moves(sec).Where(r => r.D("qty") <= 0 && In(r, d1, d2)).OrderByDescending(r => r.Dt("date")).ThenByDescending(r => r.L("id")).Select(r => { double q = R4(-r.D("qty")); r["value"] = R(-r.D("qty") * r.D("avg")); r["qty"] = q; r["unit_cost"] = R4(r.D("avg")); r["dept"] = r.S("notes") != "" ? r.S("notes") : "غير محدّد"; return r; }).ToList();
        public static List<Row> Receipts(string sec, DateOnly? d1, DateOnly? d2) => Moves(sec).Where(r => r.D("qty") > 0 && In(r, d1, d2)).OrderByDescending(r => r.Dt("date")).ThenByDescending(r => r.L("id")).Select(r => { r["value"] = R(r.D("qty") * r.D("price")); r["unit_cost"] = R4(r.D("price")); return r; }).ToList();
        public static List<Row> Depts(string sec, DateOnly? d1, DateOnly? d2) { var l = Issues(sec, d1, d2).GroupBy(r => r.S("dept")).Select(g => new Row { ["dept"] = g.Key, ["count"] = (long)g.Count(), ["qty"] = R4(g.Sum(x => x.D("qty"))), ["value"] = R(g.Sum(x => x.D("value"))) }).OrderByDescending(r => r.D("value")).ToList(); double t = l.Sum(r => r.D("value")); foreach (var r in l) r["pct"] = t == 0 ? 0 : r.D("value") / t * 100; return l; }
        public static void EditItem(long id, string code, string name, string grp) { if (code == "" || name == "") throw new FinError("اكتب الكود والاسم"); using var s = new Sess(true); if (s.One("SELECT id FROM items WHERE code=@c AND id<>@i", ("c", code), ("i", id)) != null) throw new FinError("الكود موجود لصنف تاني"); s.Exec("UPDATE items SET code=@c,name=@n,kind=@k WHERE id=@i", ("c", code), ("n", name), ("k", grp), ("i", id)); s.Commit(); }

        public static (double C, double P, double T) Meter(double cp, double cm, double cpp, double pp, double wp) { double c = cm > 0 ? cp * (1 + wp / 100) / cm : 0, p = cm > 0 && cpp > 0 ? pp / (cm * cpp) : 0; return (R4(c), R4(p), R4(c + p)); }
        public static List<Row> Boms() { using var s = new Sess(); var l = Rs(s, "id:i size carton_item cp:n cm:n cpp:n pp:n wp:n", "SELECT id,size,carton_item,carton_price,carton_meters,cartons_per_pallet,pallet_price,waste_pct FROM cost_bom ORDER BY size"); foreach (var r in l) { var m = Meter(r.D("cp"), r.D("cm"), r.D("cpp"), r.D("pp"), r.D("wp")); r["c"] = m.C; r["p"] = m.P; r["t"] = m.T; } return l; }
        static void Up(Sess s, string t, string key, string val, (string, object?)[] v) { if (s.Exec($"UPDATE {t} SET {string.Join(",", v.Select(x => $"[{x.Item1}]=@{x.Item1}"))} WHERE [{key}]=@key_", v.Append(("key_", val)).ToArray()) == 0) s.Insert(t, v.Prepend((key, val)).ToArray()); }
        public static void SaveBom(string size, string item, double cp, double cm, double cpp, double pp, double wp)
        { if (size == "") throw new FinError("اكتب المقاس"); foreach (var x in new[] { cp, cm, cpp, pp, wp }) Pos(x); using var s = new Sess(true); bool ex = s.One("SELECT id FROM cost_bom WHERE size=@s", ("s", size)) != null; var v = new List<(string, object?)> { ("carton_item", item), ("carton_price", R4(cp)), ("carton_meters", R4(cm)), ("cartons_per_pallet", R4(cpp)), ("pallet_price", R4(pp)), ("waste_pct", R4(wp)) }; if (!ex) v.Add(("notes", "")); Up(s, "cost_bom", "size", size, v.ToArray()); s.Commit(); }
        public static List<Row> Recipes() { using var s = new Sess(); var l = Rs(s, "id:i code name kind comp notes", "SELECT id,code,name,kind,components,notes FROM recipes ORDER BY kind,code"); foreach (var r in l) { var a = Js(r.S("comp")) as JsonArray ?? new(); r["comp_txt"] = string.Join(" + ", a.Select(x => $"{x?["name"]} {x?["pct"]}%")); r["cost"] = R(a.Sum(x => Jn(x?["pct"]) / 100 * Jn(x?["price"]))); } return l; }
        static JsonNode? Js(string t) { try { return JsonNode.Parse(t == "" ? "null" : t); } catch (JsonException) { return null; } } static double Jn(JsonNode? n) => Dn(n?.ToString() ?? "");
        public static void SaveRecipe(string code, string name, string kind, IEnumerable<(string N, double P, double C)> comp)
        { if (code == "") throw new FinError("اكتب كود الخلطة"); var a = new JsonArray(comp.Where(x => x.N != "" && x.P > 0).Select(x => (JsonNode)new JsonObject { ["name"] = x.N, ["pct"] = x.P, ["price"] = Pos(x.C) }).ToArray()); using var s = new Sess(true); bool ex = s.One("SELECT id FROM recipes WHERE code=@s", ("s", code)) != null; var v = new List<(string, object?)> { ("name", name), ("kind", kind), ("components", a.ToJsonString(Ju)) }; if (!ex) v.Add(("notes", "")); Up(s, "recipes", "code", code, v.ToArray()); s.Commit(); }
        public static List<Row> Designs(string q = "") { var w = new W().And("active=1").Like(q, "code", "name"); using var s = new Sess(); var l = Rs(s, "id:i code name size machine total:n ink:n colors", "SELECT id,code,name,size,machine,total_grmq,ink_cost_m2,colors FROM design_cards" + w.Sql + " ORDER BY code", w.Ps); foreach (var r in l) r["txt"] = Js(r.S("colors")) is JsonObject o ? string.Join(" · ", o.Select(x => $"{x.Key}:{x.Value}")) : ""; return l; }
        public static readonly string[] Inks = { "أزرق", "بيج", "أسود", "وردي", "أصفر", "برتقالي" };
        public static void SaveDesign(string code, string name, string size, string machine, IEnumerable<(string, double)> colors, double inkPrice)
        { if (code == "") throw new FinError("اكتب كود التصميم"); Pos(inkPrice); var o = new JsonObject(); double t = 0; foreach (var (k, v) in colors) if (Pos(v) > 0) { o[k] = v; t += v; } using var s = new Sess(true); bool ex = s.One("SELECT id FROM design_cards WHERE code=@s", ("s", code)) != null; var u = new List<(string, object?)> { ("name", name), ("size", size), ("machine", machine), ("colors", o.ToJsonString(Ju)), ("total_grmq", R4(t)), ("ink_cost_m2", R4(t * inkPrice / 1000)) }; if (!ex) u.Add(("active", true)); Up(s, "design_cards", "code", code, u.ToArray()); s.Commit(); }
        public static List<Row> Census(DateOnly? d1, DateOnly? d2) { var w = new W().From("date", d1).To("date", d2); using var s = new Sess(); var l = Rs(s, "id:i date:d line design size first:n second:n commercial:n fourth:n", "SELECT id,date,line,design,size,[first],[second],commercial,fourth FROM production_runs" + w.Sql + " ORDER BY date DESC,id DESC" + Top(5000), w.Ps); foreach (var r in l) r["total"] = R(r.D("first") + r.D("second") + r.D("commercial") + r.D("fourth")); return l; }
        static void InsRun(Sess s, DateOnly d, string line, string design, string size, double[] v) => s.Insert("production_runs", ("date", d), ("line", line), ("design", design), ("size", size), ("first", R4(v[0])), ("second", R4(v[1])), ("commercial", R4(v[2])), ("fourth", R4(v[3])), ("notes", ""), ("created_by", Session.Name), ("created_at", DateTime.Now));
        public static void AddRun(DateOnly d, string line, string design, string size, double[] v) { foreach (var x in v) Pos(x); using var s = new Sess(true); InsRun(s, d, line, design, size, v); s.Commit(); }
        public static ImpResult ImportRuns(string path, bool apply) { var res = new ImpResult(); using var s = new Sess(apply); foreach (var r in ReadSheet(path)) { string G(string k) => r.GetValueOrDefault(k, "").Trim(); if (G("التاريخ") == "") continue; var d = DateOnly.TryParse(G("التاريخ").Split(' ')[0], CultureInfo.InvariantCulture, out var x) ? x : Today; var v = new[] { Dn(G("فرز أول م²")), Dn(G("فرز ثاني م²")), Dn(G("تجاري م²")), Dn(G("رابع/كسر م²")) }; res.New++; res.Preview.Add($"{d:yyyy-MM-dd} — {G("الخط")} — {G("التصميم")} — {G("المقاس")} — {v.Sum():0.##}"); if (apply) InsRun(s, d, G("الخط"), G("التصميم"), G("المقاس"), v); } if (apply) s.Commit(); return res; }
        public static Func<string, bool, ImpResult> ImportPrices(string sec) => (path, apply) =>
        {
            var res = new ImpResult(); long w = Wh.Id(Kind(sec)); using var s = new Sess(apply); const string cond = " WHERE warehouse_id=@w AND item_id=@i AND qty>0 AND (unit_cost=0 OR unit_cost IS NULL)";
            foreach (var r in ReadSheet(path)) { string c = r.GetValueOrDefault("كود الصنف", "").Trim(); double p = R4(Dn(r.GetValueOrDefault("سعر الوحدة", ""))); if (c == "" || p <= 0) continue; if (s.One("SELECT id FROM items WHERE code=@c", ("c", c)) is not { } i) { res.Errors.Add($"الصنف «{c}» مش موجود"); continue; } int n = (int)s.Num("SELECT COUNT(*) FROM stock_moves" + cond, ("w", w), ("i", i)); if (n == 0) { res.Errors.Add($"«{c}»: مفيش حركات وارد من غير سعر"); continue; } res.Updated += n; res.Preview.Add($"{c} — {p:0.####} — {n} حركة"); if (apply) s.Exec("UPDATE stock_moves SET unit_cost=@p" + cond, ("p", p), ("w", w), ("i", i)); }
            if (apply) s.Commit(); return res;
        };
        public static (double Ink, double Pack, double Total, string Size) Product(string design, string size) { double ink = 0, pack = 0; if (design != "" && Designs().FirstOrDefault(x => x.S("code") == design) is { } d) { ink = d.D("ink"); if (size == "") size = d.S("size"); } if (size != "" && Boms().FirstOrDefault(x => x.S("size") == size) is { } b) pack = b.D("t"); return (R4(ink), R4(pack), R4(ink + pack), size); }
        public static (double Census, double Added, double Diff) Cps(DateOnly? d1, DateOnly? d2) { double c = R(Census(d1, d2).Sum(r => r.D("total"))); var w = new W().And("warehouse_id=@w", ("w", Wh.Id("finished"))).And("qty>0").From("date", d1).To("date", d2); using var s = new Sess(); double a = R(s.Num("SELECT COALESCE(SUM(qty),0) FROM stock_moves" + w.Sql, w.Ps)); return (c, a, R(c - a)); }
    }
}
