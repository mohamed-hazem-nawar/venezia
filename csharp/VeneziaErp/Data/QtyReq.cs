using VeneziaErp.Logic;

namespace VeneziaErp.Data;

/// <summary>طلب تعديل كمية فاتورة بعد خروج العربية: الموظف يطلب والمدير يوافق من عنده ويقول الفرق راح فين (قرار المستخدم 31-12-2026).</summary>
public static partial class Fin
{
    public static partial class Sa
    {
        public const string QWait = "بانتظار المدير", QYes = "اتوافق عليه", QNo = "اترفض", PlStock = "سليمة في المخزن (ماتحملتش أو رجعت)", PlLost = "اتكسرت أو ضاعت (الرصيد مايزيدش)";
        const string QM = "id:i at:t delivery_id:i invoice_id:i delivery_line_id:i batch code name old:n new:n reason user status decided_by decided_at:t place note seen:i delivery invoice customer permit",
            QS = "SELECT q.id,q.at,q.delivery_id,q.invoice_id,q.delivery_line_id,q.batch,q.code,q.name,q.old_boxes,q.new_boxes,q.reason,q.[user],q.status,q.decided_by,q.decided_at,q.place,q.note,q.seen,d.number,i.number,c.name,p.number FROM qty_requests q JOIN deliveries d ON d.id=q.delivery_id LEFT JOIN invoices i ON i.id=d.invoice_id LEFT JOIN customers c ON c.id=d.customer_id LEFT JOIN permits p ON p.id=d.permit_id";
        /// <summary>قبل الخروج الإذن بيتلغي ويتصرف من جديد؛ بعد الاعتماد/الفوترة مفيش تعديل. فاضي = مسموح يطلب.</summary>
        public static string QtyLock(string status) => status switch
        {
            DOut or DFix => "",
            DIssued or DWait => "العربية لسه ماخرجتش: لو الكمية غلط ألغي إذن الصرف واصرفه من جديد بالكمية الصح — الرصيد بيتظبط لوحده.",
            DOk => "المراجع اعتمد الإذن خلاص. لو في بضاعة رجعت اعمل مرتجع بعد ما الفاتورة تبقى نهائية.",
            _ => $"الإذن حالته «{status}» — الكمية ماتتعدّلش. لو في بضاعة رجعت اعمل مرتجع."
        };
        public static bool QtyWaiting(long delivery) { using var s = new Sess(); return s.Num("SELECT COUNT(*) FROM qty_requests WHERE delivery_id=@d AND status=@s", ("d", delivery), ("s", QWait)) > 0; }
        /// <summary>الموظف: الكميات الجديدة (رقم سطر الإذن ← الكراتين) والسبب. النقص بس.</summary>
        public static string AskQty(long delivery, Dictionary<long, double> boxes, string reason, string user)
        {
            if (T(reason) == "") throw new FinError("اكتب السبب"); var (d, L) = Delivery(delivery); string no = QtyLock(d.S("status")); if (no != "") throw new FinError(no); var ch = L.Where(l => boxes.TryGetValue(l.L("id"), out var b) && Math.Abs(b - l.D("boxes")) >= .001).ToList(); if (ch.Count == 0) throw new FinError("مفيش كمية اتغيّرت");
            foreach (var l in ch) { double b = boxes[l.L("id")]; if (b < 0) throw new FinError($"الصنف {l.S("code")}: الكمية ماينفعش بالسالب"); if (b > l.D("boxes")) throw new FinError($"الصنف {l.S("code")}: الزيادة مش بتعديل الفاتورة — المخزن يصرف الزيادة بإذن جديد"); }
            if (L.Sum(l => boxes.GetValueOrDefault(l.L("id"), l.D("boxes"))) < .001) throw new FinError("لو البضاعة كلها رجعت: خلّي الفاتورة تبقى نهائية واعمل عليها مرتجع بالكامل.");
            using var s = new Sess(true); if (s.Num("SELECT COUNT(*) FROM qty_requests WHERE delivery_id=@d AND status=@s", ("d", delivery), ("s", QWait)) > 0) throw new FinError("فيه طلب على الإذن ده مستني رد المدير"); string batch = $"{delivery}-{DateTime.Now:yyyyMMddHHmmssfff}";
            foreach (var l in ch) s.Insert("qty_requests", ("at", DateTime.Now), ("batch", batch), ("delivery_id", delivery), ("invoice_id", d["invoice_id"]), ("delivery_line_id", l.L("id")), ("code", Cut(l.S("code"), 40)), ("name", Cut(l.S("description"), 200)), ("old_boxes", l.D("boxes")), ("new_boxes", Math.Round(boxes[l.L("id")], 3)), ("reason", Cut(T(reason), 300)), ("user", Cut(user, 60)), ("status", QWait), ("decided_by", ""), ("decided_at", null), ("place", ""), ("note", ""), ("seen", 0));
            s.Commit(); Log("طلب تعديل كمية", "deliveries", new[] { delivery }, user, string.Join("، ", ch.Select(l => $"{l.S("code")}: {l.D("boxes"):0.###}←{boxes[l.L("id")]:0.###}")) + $" — {T(reason)}"); return batch;
        }
        public static List<Row> QtyReqs(string batch) { using var s = new Sess(); return Rs(s, QM, QS + " WHERE q.batch=@b ORDER BY q.id", ("b", batch)); }
        /// <summary>المدير: الطلبات المستنية. الموظف: ردود المدير اللي لسه ماشافهاش.</summary>
        public static List<Row> QtyNews()
        {
            var u = Session.Current; if (u == null) return new(); using var s = new Sess();
            var l = Rs(s, QM, QS + " WHERE q.status<>@w AND q.seen=0 AND q.[user]=@u ORDER BY q.id DESC", ("w", QWait), ("u", Session.Name)); if (u.IsAdmin) l.InsertRange(0, Rs(s, QM, QS + " WHERE q.status=@w ORDER BY q.id", ("w", QWait))); return l;
        }
        public static void QtySeen(string batch) { using var s = new Sess(true); s.Exec("UPDATE qty_requests SET seen=1 WHERE batch=@b AND status<>@w", ("b", batch), ("w", QWait)); s.Commit(); }
        public static void QtyDecide(string batch, bool yes, string place, string note, string user)
        {
            if (Session.Current?.IsAdmin != true) throw new FinError("الموافقة للمدير بس"); if (yes && place is not (PlStock or PlLost)) throw new FinError("اختار الكمية الناقصة راحت فين"); if (!yes && T(note) == "") throw new FinError("اكتب سبب الرفض");
            var l = QtyReqs(batch); if (l.Count == 0) throw new FinError("الطلب مش موجود"); long did = l[0].L("delivery_id"); using var s = new Sess(true);
            // أول واحد يرد هو اللي يمشي — ماينفعش مديرين يوافقوا على نفس الطلب مرتين
            if (s.Exec("UPDATE qty_requests SET status=@s,decided_by=@u,decided_at=@t,place=@p,note=@n WHERE batch=@b AND status=@w", ("s", yes ? QYes : QNo), ("u", Cut(user, 60)), ("t", DateTime.Now), ("p", yes ? place : ""), ("n", Cut(T(note), 300)), ("b", batch), ("w", QWait)) != l.Count) throw new FinError("الطلب ده اترد عليه خلاص");
            if (yes) Apply(s, did, l, place, user); s.Commit(); Log(yes ? "موافقة على تعديل كمية" : "رفض تعديل كمية", "deliveries", new[] { did }, user, string.Join("، ", l.Select(r => $"{r.S("code")}: {r.D("old"):0.###}←{r.D("new"):0.###}")) + $" — طلب {l[0].S("user")}: {l[0].S("reason")}" + (yes ? $" — {place}" : "") + (T(note) != "" ? $" — {T(note)}" : ""));
        }
        static void Apply(Sess s, long did, List<Row> reqs, string place, string user)
        {
            var d = s.All("SELECT number,cp_number,status,permit_id,warehouse_id,invoice_id FROM deliveries WHERE id=@i", r => (No: r.Str(0), Cp: r.Str(1), St: r.Str(2), P: r.Lng(3), W: r.Lng(4), V: r.IsDBNull(5) ? 0 : r.Lng(5)), ("i", did)).First(); string no = QtyLock(d.St); if (no != "") throw new FinError(no);
            if (d.V != 0 && s.One("SELECT status FROM invoices WHERE id=@i", ("i", d.V)) as string != PDraft) throw new FinError("الفاتورة مش مسودة — مينفعش تتعدّل"); const string LM = "id:i pl:i item_id:i code mpb:n boxes:n qty:n p:n disc:n vr:n", IM = "id:i code boxes:n qty:n p:n disc:n vr:n", IQ = "SELECT id,code,boxes,qty,unit_price,discount_pct,vat_rate FROM invoice_lines WHERE invoice_id=@i ORDER BY line_no,id";
            var dl = Rs(s, LM, "SELECT id,permit_line_id,item_id,code,m_per_box,boxes,qty,unit_price,discount_pct,vat_rate FROM delivery_lines WHERE delivery_id=@i ORDER BY line_no", ("i", did)); var il = d.V == 0 ? new() : Rs(s, IM, IQ, ("i", d.V));
            foreach (var q in reqs)
            {
                var l = dl.FirstOrDefault(x => x.L("id") == q.L("delivery_line_id")); if (l == null || Math.Abs(l.D("boxes") - q.D("old")) >= .001) throw new FinError($"الصنف {q.S("code")}: كمية الإذن اتغيّرت بعد الطلب — ارفضه واطلب من جديد"); double nb = q.D("new"), nq = nb == 0 ? 0 : l.D("mpb") != 0 ? Cycle.M2(nb, l.D("mpb")) : Services.R3(l.D("qty") * nb / l.D("boxes")), fb = Services.R3(l.D("boxes") - nb), fq = Services.R3(l.D("qty") - nq);
                Row? v = il.FirstOrDefault(x => x.S("code") == l.S("code") && Math.Abs(x.D("boxes") - l.D("boxes")) < .001) ?? il.FirstOrDefault(x => x.S("code") == l.S("code")); if (d.V != 0 && v == null) throw new FinError($"الصنف {q.S("code")} مش موجود في الفاتورة — راجعها الأول"); Write("delivery_lines", l, nb, nq); if (v != null) { Write("invoice_lines", v, nb, nq); il.Remove(v); } dl.Remove(l);
                if (l.L("pl") != 0) s.Exec("UPDATE permit_lines SET delivered_boxes=ROUND(delivered_boxes-@b,3), delivered_qty=ROUND(delivered_qty-@q,3) WHERE id=@i", ("b", fb), ("q", fq), ("i", l.L("pl")));
                if (l.L("item_id") != 0) { string n = $"{d.Cp} / {d.No} — طلب {q.S("user")}"; Move(s, Today, l.L("item_id"), d.W, fq, fb, "تعديل تسليم", n, user); if (place == PlLost) Move(s, Today, l.L("item_id"), d.W, -fq, -fb, "هالك تحميل", n, user); }
            }
            var all = Rs(s, "id:i boxes:n qty:n p:n disc:n vr:n", "SELECT id,boxes,qty,unit_price,discount_pct,vat_rate FROM delivery_lines WHERE delivery_id=@i", ("i", did)); var t = Services.CalcTotals(all.Select(C)); s.Exec("UPDATE deliveries SET subtotal=@a,discount=@b,vat=@v,total=@t,boxes=@x,meters=@m WHERE id=@i", ("a", t.Subtotal), ("b", t.Discount), ("v", t.Vat), ("t", t.Total), ("x", Q2(all.Sum(x => x.D("boxes")))), ("m", Q2(all.Sum(x => x.D("qty")))), ("i", did));
            if (d.V != 0) { t = Services.CalcTotals(Rs(s, IM, IQ, ("i", d.V)).Select(C)); s.Exec("UPDATE invoices SET subtotal=@a,discount=@b,vat=@v,total=@t WHERE id=@i", ("a", t.Subtotal), ("b", t.Discount), ("v", t.Vat), ("t", t.Total), ("i", d.V)); }
            // التصريح يرجع «مصروف جزئي» عشان المخزن يقدر يصرف الباقي بإذن جديد (أو يتقفل الباقي)
            if (s.One("SELECT status FROM permits WHERE id=@i", ("i", d.P)) as string == PDone) s.Exec("UPDATE permits SET status=@s WHERE id=@i", ("s", s.Num("SELECT COUNT(*) FROM permit_lines WHERE permit_id=@i AND delivered_boxes>0.000001", ("i", d.P)) > 0 ? PPart : POk), ("i", d.P));
            static Services.LineCalc C(Row r) => Services.CalcLine(r.D("qty"), r.D("p"), r.D("disc"), r.D("vr"));
            void Write(string tb, Row r, double b, double q) { if (b < .001) { s.Exec($"DELETE FROM {tb} WHERE id=@i", ("i", r.L("id"))); return; } var c = Services.CalcLine(q, r.D("p"), r.D("disc"), r.D("vr")); s.Exec($"UPDATE {tb} SET boxes=@b,qty=@q,net=@n,vat=@v,total=@t WHERE id=@i", ("b", b), ("q", q), ("n", c.Net), ("v", c.Vat), ("t", c.Total), ("i", r.L("id"))); }
        }
        /// <summary>فاتورة تبع إذن: الأصناف والكميات لازم تفضل زي ما هي — التعديل بطلب للمدير.</summary>
        static void SameQty(Sess s, long inv, List<Line> n)
        {
            var o = s.All("SELECT code,boxes,qty FROM invoice_lines WHERE invoice_id=@i", r => (r.Str(0), B: r.Dbl(1), Q: r.Dbl(2)), ("i", inv)).OrderBy(x => x.Item1).ThenBy(x => x.B).ToList(); var m = n.Select(l => (l.Code, B: l.Boxes, Q: l.Qty)).OrderBy(x => x.Code).ThenBy(x => x.B).ToList();
            if (o.Count != m.Count || o.Zip(m).Any(z => z.First.Item1 != z.Second.Code || Math.Abs(z.First.B - z.Second.B) >= .001 || Math.Abs(z.First.Q - z.Second.Q) >= .006)) throw new FinError("الفاتورة تبع إذن صرف: الأصناف والكميات مقفولة. السعر والخصم يتعدّلوا هنا، والكمية من «✎ طلب تعديل الكمية» والمدير يوافق.");
        }
    }
}
