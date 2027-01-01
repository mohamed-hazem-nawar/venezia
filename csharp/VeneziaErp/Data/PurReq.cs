namespace VeneziaErp.Data;

/// <summary>طلب الشراء (طلب المستخدم 1-1-2027): ورقة داخلية — القسم الطالب واسم الطالب والأصناف بالرصيد والكمية. فاتورة المشتريات مش مستنياه ولا بتتوقف عليه.</summary>
public static partial class Fin
{
    public static class Pq
    {
        public const string Open = "مفتوح", Done = "اتشترى", Off = "ملغي";
        public sealed record Ln(string Code, string Name, string Unit, double Stock, double Qty, string Notes);
        public static bool Ed => Session.Has("warehouses", "settings");
        const string M = "id:i number date:d dept requester wh notes status done_ref reason user at:t", S = "SELECT id,number,date,dept,requester,wh,notes,status,done_ref,reason,[user],at FROM purchase_requests";
        public static readonly string[] Head = { "القسم الطالب", "اسم الطالب", "التاريخ", "المخزن", "كود الصنف", "اسم الصنف", "الوحدة", "الكمية", "ملاحظات" };
        public static string[] Whs => Wh.Kinds.Where(k => k.Kind is not ("finished" or "export")).Select(k => k.Name).Append("أخرى").ToArray();
        static void Chk() { if (!Ed) throw new FinError("مالكش صلاحية على طلبات الشراء"); }

        /// <summary>رصيد الصنف في مخزن الطلب، والوحدة.</summary>
        public static (string Name, string Unit, double Stock) Item(string wh, string code)
        {
            var k = Wh.Kinds.FirstOrDefault(x => x.Name == wh); using var s = new Sess(); var it = s.All("SELECT id,name FROM items WHERE code=@c", r => (I: r.Lng(0), N: r.Str(1)), ("c", code)); if (it.Count == 0) return ("", k.Unit ?? "", 0);
            return (it[0].N, k.Unit ?? "", k.Kind == null ? 0 : R(s.All("SELECT COALESCE(SUM(qty),0),COALESCE(SUM(boxes),0) FROM stock_moves m JOIN warehouses w ON w.id=m.warehouse_id WHERE m.item_id=@i AND w.kind=@k", r => r.Dbl(1) != 0 ? r.Dbl(1) : r.Dbl(0), ("i", it[0].I), ("k", k.Kind))[0]));
        }
        static void Put(Sess s, long id, IEnumerable<Ln> l) { s.Exec("DELETE FROM purchase_request_lines WHERE request_id=@i", ("i", id)); foreach (var x in l) s.Insert("purchase_request_lines", ("request_id", id), ("code", Cut(x.Code, 40)), ("name", Cut(x.Name, 200)), ("unit", Cut(x.Unit, 30)), ("stock", x.Stock), ("qty", x.Qty), ("notes", Cut(x.Notes, 200))); }
        static (long, string) Ins(Sess s, DateOnly d, string dept, string who, string wh, string notes, List<Ln> l, string user)
        { string no = Next(s, "purchase_requests", "PR", "pr_next"); long id = s.Insert("purchase_requests", ("number", no), ("date", d), ("dept", Cut(dept, 100)), ("requester", Cut(who, 100)), ("wh", Cut(wh, 80)), ("notes", Cut(notes, 300)), ("status", Open), ("done_ref", ""), ("reason", ""), ("user", Cut(user, 60)), ("at", DateTime.Now)); Put(s, id, l); return (id, no); }
        public static (long Id, string Number) Save(long id, DateOnly d, string dept, string who, string wh, string notes, List<Ln> l, string user)
        {
            Chk(); dept = T(dept); who = T(who); if (dept == "") throw new FinError("اكتب القسم الطالب"); if (who == "") throw new FinError("اكتب اسم الطالب من القسم"); if (l.Count == 0) throw new FinError("ضيف صنف واحد على الأقل"); if (l.Any(x => T(x.Name) == "")) throw new FinError("فيه سطر من غير اسم صنف"); if (l.FirstOrDefault(x => x.Qty <= 0) is { } z) throw new FinError($"اكتب كمية «{z.Name}»");
            using var s = new Sess(true); string no; if (id == 0) (id, no) = Ins(s, d, dept, who, wh, T(notes), l, user);
            else { if (s.Exec("UPDATE purchase_requests SET date=@d,dept=@p,requester=@r,wh=@w,notes=@n WHERE id=@i AND status=@o", ("d", d), ("p", Cut(dept, 100)), ("r", Cut(who, 100)), ("w", Cut(wh, 80)), ("n", Cut(T(notes), 300)), ("i", id), ("o", Open)) != 1) throw new FinError($"الطلب حالته «{Get(s, id).S("status")}» — ماينفعش يتعدّل"); Put(s, id, l); no = Get(s, id).S("number"); }
            s.Commit(); Audit("طلب شراء", no, $"{dept} — {who} — {l.Count} صنف", user); return (id, no);
        }
        static Row Get(Sess s, long id) => Rs(s, M, S + " WHERE id=@i", ("i", id)).FirstOrDefault() ?? throw new FinError("الطلب مش موجود");
        public static Row Get(long id) { using var s = new Sess(); return Get(s, id); }
        public static List<Row> Lines(long id) { using var s = new Sess(); return Rs(s, "id:i code name unit stock:n qty:n notes", "SELECT id,code,name,unit,stock,qty,notes FROM purchase_request_lines WHERE request_id=@i ORDER BY id", ("i", id)); }
        public static List<Row> List(DateOnly? a, DateOnly? b, string st, string q)
        {
            var w = new W().From("date", a).To("date", b).Like(q, "number", "dept", "requester", "notes", "done_ref"); if (st != "") w.And("status=@s", ("s", st)); using var s = new Sess(); var l = Rs(s, M, S + w.Sql + " ORDER BY id DESC" + Top(3000), w.Ps); if (l.Count == 0) return l;
            var it = Rs(s, "r:i name qty:n", "SELECT request_id,name,qty FROM purchase_request_lines WHERE request_id>=@a AND request_id<=@b ORDER BY id", ("a", l.Min(r => r.L("id"))), ("b", l.Max(r => r.L("id")))).ToLookup(r => r.L("r")); foreach (var r in l) { var x = it[r.L("id")].ToList(); r["n"] = (long)x.Count; r["items"] = string.Join("، ", x.Take(6).Select(y => $"{y.S("name")} ({y.D("qty"):0.###})")) + (x.Count > 6 ? " …" : ""); } return l;
        }
        /// <summary>سطر لكل صنف (للعرض والتصدير).</summary>
        public static List<Row> AllLines(DateOnly? a, DateOnly? b, string st, string q)
        {
            var w = new W().From("r.date", a).To("r.date", b).Like(q, "r.number", "r.dept", "r.requester", "l.code", "l.name"); if (st != "") w.And("r.status=@s", ("s", st)); using var s = new Sess();
            return Rs(s, "id:i number date:d dept requester wh code name unit stock:n qty:n notes status", "SELECT l.id,r.number,r.date,r.dept,r.requester,r.wh,l.code,l.name,l.unit,l.stock,l.qty,l.notes,r.status FROM purchase_request_lines l JOIN purchase_requests r ON r.id=l.request_id" + w.Sql + " ORDER BY r.id DESC,l.id" + Top(5000), w.Ps);
        }
        public static void Bought(long id, string reff, string user) { Chk(); using var s = new Sess(true); string no = Get(s, id).S("number"); if (s.Exec("UPDATE purchase_requests SET status=@d,done_ref=@r WHERE id=@i AND status=@o", ("d", Done), ("r", Cut(T(reff), 60)), ("i", id), ("o", Open)) != 1) throw new FinError("الطلب ده مش مفتوح"); s.Commit(); Audit("طلب شراء اتشترى", no, T(reff), user); }
        public static void Cancel(long id, string why, string user) { Chk(); if (T(why) == "") throw new FinError("اكتب سبب الإلغاء"); using var s = new Sess(true); string no = Get(s, id).S("number"); if (s.Exec("UPDATE purchase_requests SET status=@d,reason=@r WHERE id=@i AND status=@o", ("d", Off), ("r", Cut(T(why), 200)), ("i", id), ("o", Open)) != 1) throw new FinError("الطلب ده مش مفتوح"); s.Commit(); Audit("إلغاء طلب شراء", no, T(why), user); }
        public static List<string> Depts() { using var s = new Sess(); return s.All("SELECT DISTINCT dept FROM purchase_requests", r => r.Str(0)).Concat(s.All("SELECT DISTINCT form_emp FROM employees", r => r.Str(0))).Where(x => x != "").Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList(); }
        /// <summary>استيراد: السطور اللي ليها نفس القسم والطالب والتاريخ والمخزن بتبقى طلب واحد.</summary>
        public static ImpResult Import(string path, bool apply)
        {
            Chk(); var o = new ImpResult(); var g = new Dictionary<(string, string, DateOnly, string), List<Ln>>();
            foreach (var r in ReadRows(path, Head))
            {
                string dp = r.T("القسم الطالب", "القسم"), wo = r.T("اسم الطالب", "اسم الموظف من القسم الطالب"), wh = r.T("المخزن"), c = r.T("كود الصنف", "الكود"), n = r.T("اسم الصنف", "الصنف"); double q = r.F("الكمية"); if (wh == "") wh = "أخرى"; else if (Whs.FirstOrDefault(x => Norm(x) == Norm(wh) || Norm(x).Contains(Norm(wh))) is { } f) wh = f; else { o.Errors.Add($"سطر {r.N}: المخزن «{wh}» مش معروف"); continue; }
                if (dp == "" || wo == "") { o.Errors.Add($"سطر {r.N}: القسم أو اسم الطالب فاضي"); continue; } var it = c != "" ? Item(wh, c) : ("", "", 0); if (n == "") n = it.Item1; if (n == "") { o.Errors.Add($"سطر {r.N}: " + (c == "" ? "اسم الصنف فاضي" : $"الكود «{c}» مش موجود ومفيش اسم")); continue; } if (q <= 0) { o.Errors.Add($"سطر {r.N}: الكمية مش مظبوطة ({n})"); continue; }
                var k = (dp, wo, Dy(r.Pick("التاريخ")), wh); if (!g.TryGetValue(k, out var l)) g[k] = l = new(); l.Add(new(c, n, r.T("الوحدة") is { Length: > 0 } u ? u : it.Item2, it.Item3, q, r.T("ملاحظات")));
            }
            using var s = new Sess(true); foreach (var (k, l) in g) { o.New++; o.Preview.Add($"＋ طلب: {k.Item1} — {k.Item2} — {k.Item3:yyyy-MM-dd} — {l.Count} صنف"); if (apply) Ins(s, k.Item3, k.Item1, k.Item2, k.Item4, "", l, Session.Name); } if (apply) { s.Commit(); Audit("استيراد طلبات شراء", $"{g.Count} طلب", "", Session.Name); } return o;
        }
    }
}
