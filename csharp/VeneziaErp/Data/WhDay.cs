namespace VeneziaErp.Data;

/// <summary>إضافات مخزن الإنتاج (موافقة المستخدم 1-1-2027): صرف/إضافة داخلي (شنفرة)، حفظ الأرصدة اليومي، وبيان الإنتاج التام بالمتر (المقاس × الفرز).</summary>
public static partial class Fin
{
    public static partial class Wh
    {
        public const string InCh = "إضافة داخلية — شنفرة", InRt = "إضافة داخلية — مردودات مصنع", OutCh = "صرف داخلي — شنفرة", OutIn = "صرف داخلي — داخل المصنع"; public static readonly string[] Internal = { OutCh, OutIn, InCh, InRt };
        public sealed record ILn(long Item, string Code, string Name, double Boxes, double Qty);
        /// <summary>إذن داخلي برقم لوحده (IO-) بكذا صنف: كلهم أو ولا واحد، والصرف مايعدّيش الرصيد.</summary>
        public static string AddInternal(long wid, string kind, DateOnly date, List<ILn> l, string who, string notes, string user)
        {
            if (!Session.Has("warehouses")) throw new FinError("مالكش صلاحية على المخازن"); if (!Internal.Contains(kind)) throw new FinError("اختار نوع الإذن"); if (l.Count == 0) throw new FinError("ضيف صنف واحد على الأقل"); if (l.Any(x => x.Boxes < 0 || x.Qty < 0 || x.Boxes == 0 && x.Qty == 0)) throw new FinError("اكتب كمية لكل صنف");
            using var s = new Sess(true); int n = int.TryParse(s.One("SELECT value FROM settings" + (Db.IsMssql ? " WITH (UPDLOCK, HOLDLOCK)" : "") + " WHERE [key]=@k", ("k", "io_next")) as string, out var v) ? v : 1; while (s.Num("SELECT COUNT(*) FROM stock_moves WHERE ref_no=@r", ("r", $"IO-{n}")) > 0) n++; PutSetting(s, "io_next", (n + 1).ToString()); string no = $"IO-{n}"; bool o = kind is OutCh or OutIn; string nt = string.Join(" — ", new[] { T(who), T(notes) }.Where(x => x != ""));
            foreach (var x in l) { double q = x.Qty, b = x.Boxes; if (o) { (q, b) = TakeOut(s, x.Item, wid, q, b, CountsOnly(s, wid)); q = -q; b = -b; } else Pair2(s, x.Item, ref q, ref b); Ins(s, date, x.Item, wid, q, b, kind, nt, user, "", no); } s.Commit(); Audit("إذن داخلي", no, $"{kind} — {l.Count} صنف", user); return no;
        }
        /// <summary>إلغاء الإذن الداخلي كله (بينزل «المحذوفات»). الإضافة اللي اتصرف منها ماتتلغيش.</summary>
        public static void CancelInternal(long wid, string no, string why, string user)
        {
            if (!Session.Has("warehouses")) throw new FinError("مالكش صلاحية على المخازن"); why = T(why); if (why == "") throw new FinError("اكتب سبب الإلغاء");
            using var s = new Sess(true); var l = s.All("SELECT m.id,m.item_id,m.qty,m.boxes,i.code,i.name FROM stock_moves m JOIN items i ON i.id=m.item_id WHERE m.warehouse_id=@w AND m.ref_no=@n AND m.kind IN (@a,@b,@c,@d)", r => (id: r.Lng(0), it: r.Lng(1), q: r.Dbl(2), b: r.Dbl(3), c: r.Str(4), nm: r.Str(5)), ("w", wid), ("n", no), ("a", Internal[0]), ("b", Internal[1]), ("c", Internal[2]), ("d", Internal[3])); if (l.Count == 0) throw new FinError("الإذن مش موجود (يمكن اتلغى)");
            foreach (var m in l) if (m.b > 0 || m.q > 0) { var (q, b) = StockOf(s, m.it, wid); if (b - m.b < -.001 || q - m.q < -.001) throw new FinError($"الصنف {m.c} اتصرف من الكمية دي — لو اتلغى الإذن رصيده هيبقى بالسالب"); }
            foreach (var m in l) { Trash.Deleted(s, "المخازن", "إذن داخلي", $"{no} — {m.c} {m.nm}", "stock_moves", m.id, user); s.Exec("UPDATE trash SET reason=@r WHERE table_name='stock_moves' AND row_id=@i AND restored_at IS NULL", ("r", Cut(why, 300)), ("i", m.id)); s.Exec("DELETE FROM stock_moves WHERE id=@i", ("i", m.id)); }
            s.Commit(); Audit("إلغاء إذن داخلي", no, why, user);
        }
        public static List<Row> InternalMoves(long wid, string kind, DateOnly? a, DateOnly? b, string q)
        {
            var w = new W().And("m.warehouse_id=@w", ("w", wid)).From("m.date", a).To("m.date", b).Like(q, "i.code", "i.name", "m.ref_no", "m.notes"); if (kind != "") w.And("m.kind=@k", ("k", kind)); else w.And("m.kind IN (@k0,@k1,@k2,@k3)", ("k0", Internal[0]), ("k1", Internal[1]), ("k2", Internal[2]), ("k3", Internal[3])); using var s = new Sess();
            var l = Rs(s, "id:i number date:d kind code name size sorting boxes:n qty:n notes user", "SELECT m.id,m.ref_no,m.date,m.kind,i.code,i.name,i.size,i.sorting,m.boxes,m.qty,m.notes,m.created_by FROM stock_moves m JOIN items i ON i.id=m.item_id" + w.Sql + " ORDER BY m.date DESC,m.id DESC" + Top(3000), w.Ps); foreach (var r in l) { r["out"] = r.S("kind") is OutCh or OutIn; r["boxes"] = Math.Abs(r.D("boxes")); r["qty"] = Math.Abs(r.D("qty")); } return l;
        }

        // ------------------------------------------------------------------ الأرصدة اليومية
        /// <summary>رصيد كل صنف آخر اليوم من الحركات.</summary>
        static List<Row> BalAt(Sess s, long wid, DateOnly d) { var l = Rs(s, "item:i code name size sorting boxes:n qty:n", "SELECT i.id,i.code,i.name,i.size,i.sorting,SUM(m.boxes),SUM(m.qty) FROM stock_moves m JOIN items i ON i.id=m.item_id WHERE m.warehouse_id=@w AND m.date<=@d GROUP BY i.id,i.code,i.name,i.size,i.sorting ORDER BY i.code", ("w", wid), ("d", d)); foreach (var r in l) { r["boxes"] = Logic.Services.R3(r.D("boxes")); r["qty"] = Logic.Services.R3(r.D("qty")); } return l; }
        /// <summary>بيحفظ أرصدة اليوم زي ما هي دلوقتي؛ حفظ تاني لنفس اليوم بيحل محل الأول.</summary>
        public static int SaveDay(long wid, DateOnly d, string user)
        {
            if (!Session.Has("warehouses")) throw new FinError("مالكش صلاحية على المخازن"); if (d > Today) throw new FinError("ماينفعش تحفظ أرصدة يوم لسه ماجاش"); using var s = new Sess(true); var l = BalAt(s, wid, d); if (l.Count == 0) throw new FinError("مفيش أصناف ليها حركة في المخزن لحد اليوم ده"); s.Exec("DELETE FROM daily_balances WHERE warehouse_id=@w AND date=@d", ("w", wid), ("d", d)); var now = DateTime.Now;
            foreach (var r in l) s.Insert("daily_balances", ("date", d), ("warehouse_id", wid), ("item_id", r.L("item")), ("boxes", r.D("boxes")), ("qty", r.D("qty")), ("by_user", Cut(user, 60)), ("at", now)); s.Commit(); Audit("حفظ الأرصدة اليومي", $"{d:dd/MM/yyyy}", $"مخزن {wid} — {l.Count} صنف", user); return l.Count;
        }
        public static List<Row> Days(long wid) { using var s = new Sess(); return Rs(s, "date:d n:i boxes:n qty:n by at:t", "SELECT date,COUNT(*),SUM(boxes),SUM(qty),MAX(by_user),MAX(at) FROM daily_balances WHERE warehouse_id=@w GROUP BY date ORDER BY date DESC", ("w", wid)); }
        /// <summary>المحفوظ لليوم، وجنبه رصيد نفس اليوم من الحركات دلوقتي (الفرق = حركة اتسجلت أو اتعدلت بتاريخ قديم بعد الحفظ).</summary>
        public static List<Row> Day_(long wid, DateOnly d, string q)
        {
            using var s = new Sess(); var sv = Rs(s, "item:i code name size sorting boxes:n qty:n", "SELECT b.item_id,i.code,i.name,i.size,i.sorting,b.boxes,b.qty FROM daily_balances b JOIN items i ON i.id=b.item_id WHERE b.warehouse_id=@w AND b.date=@d ORDER BY i.code", ("w", wid), ("d", d)); if (sv.Count == 0) return sv; var now = BalAt(s, wid, d).ToDictionary(r => r.L("item"));
            var miss = now.Values.Where(r => sv.All(x => x.L("item") != r.L("item")) && (r.D("boxes") != 0 || r.D("qty") != 0)).Select(r => { var c = new Row(); foreach (var (k, v) in r) c[k] = v; c["boxes"] = 0.0; c["qty"] = 0.0; return c; }).ToList(); sv.AddRange(miss); foreach (var r in sv) { var n = now.GetValueOrDefault(r.L("item")); r["id"] = r.L("item"); r["nboxes"] = n?.D("boxes") ?? 0; r["nqty"] = n?.D("qty") ?? 0; double db = r.D("nboxes") - r.D("boxes"), dq = r.D("nqty") - r.D("qty"); r["diff"] = Logic.Services.R3(db != 0 ? db : dq); } return sv.Where(r => T(q) == "" || r.S("code").Hit(q) || r.S("name").Hit(q)).ToList();
        }

        // ------------------------------------------------------------------ بيان الإنتاج التام بالمتر
        static readonly string[] DayCols = { "prod", "internal_in", "ret", "local", "export", "internal_out", "other" };
        /// <summary>المقاس × الفرز بالمتر: أول الفترة + إنتاج + إضافة داخلي + مرتجع − محلي − تصدير − داخلي ± أخرى = آخر الفترة.</summary>
        public static List<Row> DayStatement(long wid, DateOnly a, DateOnly b)
        {
            using var s = new Sess(); var ch = new Dictionary<string, string>(); foreach (var (n, c) in s.All("SELECT d.number,p.channel FROM deliveries d JOIN permits p ON p.id=d.permit_id", r => (r.Str(0), r.Str(1)))) ch[n] = c; var ic = s.All("SELECT id,channel FROM invoices", r => (r.Lng(0), r.Str(1))).ToDictionary(x => x.Item1, x => x.Item2); var g = new Dictionary<(string Z, string F), Row>();
            Row Of(string z, string f) { z = T(z) == "" ? "—" : T(z); f = T(f) == "" ? "—" : T(f); if (!g.TryGetValue((z, f), out var r)) { g[(z, f)] = r = new Row { ["size"] = z, ["sorting"] = f, ["open"] = 0.0 }; foreach (var k in DayCols) r[k] = 0.0; } return r; }
            foreach (var (z, f, q) in s.All("SELECT i.size,i.sorting,SUM(m.qty) FROM stock_moves m JOIN items i ON i.id=m.item_id WHERE m.warehouse_id=@w AND m.date<@a GROUP BY i.size,i.sorting", r => (r.Str(0), r.Str(1), r.Dbl(2)), ("w", wid), ("a", a))) { var r = Of(z, f); r["open"] = r.D("open") + q; }
            foreach (var m in s.All("SELECT i.size,i.sorting,m.kind,m.notes,m.invoice_id,m.qty FROM stock_moves m JOIN items i ON i.id=m.item_id WHERE m.warehouse_id=@w AND m.date>=@a AND m.date<=@b", r => (Z: r.Str(0), F: r.Str(1), K: r.Str(2), N: r.Str(3), I: r.IsDBNull(4) ? 0 : r.Lng(4), Q: r.IsDBNull(5) ? 0 : r.Dbl(5)), ("w", wid), ("a", a), ("b", b)))
            {
                string c = m.K is OutCh or OutIn ? "internal_out" : m.K is InCh or InRt ? "internal_in" : m.K.Contains("مرتجع") ? "ret" : m.K is "صرف تسليم" or "إلغاء صرف" or "استرجاع صرف" ? ch.GetValueOrDefault(m.N.Split(" / ").ElementAtOrDefault(1)?.Trim() ?? "") == "export" ? "export" : "local" : m.I != 0 || m.K == "مبيعات" ? ic.GetValueOrDefault(m.I) == "export" ? "export" : "local" : m.Q > 0 && !Cost.NotProd(m.K) ? "prod" : "other"; var r = Of(m.Z, m.F); r[c] = r.D(c) + (c is "local" or "export" or "internal_out" ? -m.Q : m.Q);
            }
            static int O(string f) => f.Contains("أول") || f.Contains("اول") ? 0 : f.Contains("ثان") ? 1 : f.Contains("تجار") ? 2 : f.Contains("راب") ? 3 : 4; foreach (var r in g.Values) { foreach (var k in DayCols.Append("open")) r[k] = Logic.Services.R3(r.D(k)); r["close"] = Logic.Services.R3(r.D("open") + r.D("prod") + r.D("internal_in") + r.D("ret") - r.D("local") - r.D("export") - r.D("internal_out") + r.D("other")); } return g.Values.Where(r => DayCols.Append("open").Any(k => r.D(k) != 0)).OrderBy(r => r.S("size"), StringComparer.Ordinal).ThenBy(r => O(r.S("sorting"))).ToList();
        }
    }
    /// <summary>شهادة مسحوبات عميل: فواتيره النهائية ناقص مرتجعاته في الفترة، مجمّعة بالمقاس والفرز.</summary>
    public static (Row Cust, int Invoices, double Meters, double Net, double Vat, double Total, string Cur, List<Row> Rows) CustCert(long cid, DateOnly a, DateOnly b)
    {
        var c = Sa.Customer(cid); using var s = new Sess(); var p = new (string, object?)[] { ("i", cid), ("s", "نهائية"), ("a", a), ("b", b) }; var inv = s.All("SELECT kind,currency,subtotal,discount,vat,total FROM invoices WHERE customer_id=@i AND status=@s AND date>=@a AND date<=@b", r => (G: r.Str(0) == "sale" ? 1 : -1, C: r.Str(1), N: r.Dbl(2) - r.Dbl(3), V: r.Dbl(4), T: r.Dbl(5)), p); if (inv.Count == 0) throw new FinError("العميل ده مالوش فواتير نهائية في الفترة دي"); if (inv.Select(x => x.C).Distinct().Count() > 1) throw new FinError("فواتير الفترة دي فيها جنيه ودولار — اختار فترة بعملة واحدة");
        var l = Rs(s, "k size sorting boxes:n qty:n net:n", "SELECT i.kind,l.size,l.sorting,l.boxes,l.qty,l.net FROM invoice_lines l JOIN invoices i ON i.id=l.invoice_id WHERE i.customer_id=@i AND i.status=@s AND i.date>=@a AND i.date<=@b", p).GroupBy(r => (r.S("size"), r.S("sorting"))).Select(g => { double Sm(string k) => g.Sum(r => (r.S("k") == "sale" ? 1 : -1) * r.D(k)); return new Row { ["size"] = g.Key.Item1, ["sorting"] = g.Key.Item2, ["boxes"] = Logic.Services.R3(Sm("boxes")), ["qty"] = Logic.Services.R3(Sm("qty")), ["net"] = R(Sm("net")) }; }).OrderBy(r => r.S("size"), StringComparer.Ordinal).ThenBy(r => r.S("sorting"), StringComparer.Ordinal).ToList();
        return (c, inv.Count(x => x.G > 0), Logic.Services.R3(l.Sum(r => r.D("qty"))), R(inv.Sum(x => x.G * x.N)), R(inv.Sum(x => x.G * x.V)), R(inv.Sum(x => x.G * x.T)), inv[0].C, l);
    }
}
