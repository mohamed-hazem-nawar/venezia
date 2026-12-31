using VeneziaErp.Logic;

namespace VeneziaErp.Data;

/// <summary>
/// تعديل كمية فاتورة تبع إذن صرف (قرار المستخدم 31-12-2026): المبيعات تعدّل بإيدها لحد الاعتماد، والمخزن يوصله علم وورقة (رده اختياري)،
/// والفاتورة ماتبقاش نهائية غير بموافقة المراجع والمدير — بأي ترتيب. الرصيد بيتحرّك لما المخزن أو المراجع يأكد.
/// </summary>
public static partial class Fin
{
    public static partial class Sa
    {
        // status: التسوية مع المخزن — mgr: رأي المدير ('' لسه / ok / no)
        public const string QWait = "لسه متأكدتش", QDone = "اتأكدت", QUndo = "رجعت زي ما كانت", QOld = "اتعدّلت تاني", PlStock = "سليمة في المخزن (ماتحملتش أو رجعت)", PlLost = "اتكسرت أو ضاعت (الرصيد مايزيدش)", PlOut = "الزيادة خرجت فعلًا";
        const string QM = "id:i at:t delivery_id:i line:i code name old:n new:n reason user status decided_by decided_at:t place mgr mgr_by mgr_at:t note seen:i delivery cp invoice customer permit dstatus channel",
            QS = "SELECT q.id,q.at,q.delivery_id,q.delivery_line_id,q.code,q.name,q.old_boxes,q.new_boxes,q.reason,q.[user],q.status,q.decided_by,q.decided_at,q.place,q.mgr,q.mgr_by,q.mgr_at,q.note,q.seen,d.number,d.cp_number,i.number,c.name,p.number,d.status,p.channel FROM qty_requests q JOIN deliveries d ON d.id=q.delivery_id LEFT JOIN invoices i ON i.id=d.invoice_id LEFT JOIN customers c ON c.id=d.customer_id LEFT JOIN permits p ON p.id=d.permit_id";
        const string Live = "q.status IN ('" + QWait + "','" + QDone + "')";
        static string QIn(string s) => s.Replace("IN ('", "IN (N'").Replace(",'", ",N'");
        static string LiveQ => Db.IsMssql ? QIn(Live) : Live;
        static List<Row> Qs(Sess s, string where, params (string, object?)[] ps) => Rs(s, QM, QS + " WHERE " + where, ps);

        /// <summary>كل التعديلات على إذون معينة: السارية بس.</summary>
        public static List<Row> QtyOf(IEnumerable<long> deliveries) { var l = deliveries.ToList(); if (l.Count == 0) return new(); using var s = new Sess(); return Qs(s, $"{LiveQ} AND q.delivery_id IN {In(l)} ORDER BY q.id"); }
        public static List<Row> QtyPending(IEnumerable<long> deliveries) => QtyOf(deliveries).Where(r => r.S("status") == QWait).ToList();
        public static List<Row> QtyLog(int days = 60) { using var s = new Sess(); var l = Qs(s, "q.at>=@a ORDER BY q.id DESC" + Top(1500), ("a", DateTime.Today.AddDays(-days))); return MyChannels() is { } my ? l.Where(r => my.Contains(r.S("channel"))).ToList() : l; }

        /// <summary>بعد حفظ فاتورة تبع إذن: يقارن كميتها بالمنصرف ويسجّل الفرق (أو يشيله لو رجعت زي ما كانت).</summary>
        static bool SyncQty(Sess s, long did, List<Line> lines, string reason, string user)
        {
            string st = s.One("SELECT status FROM deliveries WHERE id=@i", ("i", did)) as string ?? ""; var dl = Rs(s, "id:i code description boxes:n", "SELECT id,code,description,boxes FROM delivery_lines WHERE delivery_id=@i ORDER BY line_no", ("i", did)); var pool = lines.ToList(); var ch = new List<(Row L, double New)>();
            foreach (var l in dl) { var v = pool.FirstOrDefault(x => x.Code == l.S("code") && Math.Abs(x.Boxes - l.D("boxes")) < .001) ?? pool.FirstOrDefault(x => x.Code == l.S("code")); if (v != null) pool.Remove(v); double nb = v == null ? 0 : Math.Round(v.Boxes, 3); if (Math.Abs(nb - l.D("boxes")) >= .001) ch.Add((l, nb)); }
            if (pool.Count > 0) throw new FinError($"الصنف {pool[0].Code} مش في إذن الصرف — الفاتورة دي تبع إذن، والأصناف اللي فيها بس هي اللي كميتها تتعدّل. الصنف الجديد بتصريح جديد.");
            var pend = Qs(s, "q.delivery_id=@d AND q.status=@w ORDER BY q.id", ("d", did), ("w", QWait)); if (pend.Count == ch.Count && ch.All(c => pend.Any(p => p.L("line") == c.L.L("id") && Math.Abs(p.D("new") - c.New) < .001))) return false;
            if (st is not (DWait or DOut or DFix)) throw new FinError(st == DOk ? "المراجع اعتمد الإذن خلاص — الكمية اتقفلت. لو لازم تتعدّل خلّيه يرجّعه للمبيعات." : $"الإذن حالته «{st}» — الكمية ماتتعدّلش.");
            if (T(reason) == "") throw new FinError("اكتب سبب تعديل الكمية");
            // اللي اترفض أو لسه متأكدش بيحل محله التعديل الجديد
            s.Exec("UPDATE qty_requests SET status=@o WHERE delivery_id=@d AND status=@w", ("o", QOld), ("d", did), ("w", QWait)); s.Exec("UPDATE qty_requests SET mgr=@x WHERE delivery_id=@d AND mgr=@n", ("x", "old"), ("d", did), ("n", "no")); bool adm = Session.Current?.IsAdmin == true;
            void Add(Row l, double o, double n, string status) => s.Insert("qty_requests", ("at", DateTime.Now), ("delivery_id", did), ("delivery_line_id", l.L("id")), ("code", Cut(l.S("code"), 40)), ("name", Cut(l.S("description"), 200)), ("old_boxes", o), ("new_boxes", n), ("reason", Cut(T(reason), 300)), ("user", Cut(user, 60)), ("status", status), ("decided_by", ""), ("decided_at", null), ("place", ""), ("mgr", adm && status == QWait ? "ok" : ""), ("mgr_by", adm && status == QWait ? Cut(user, 60) : ""), ("mgr_at", adm && status == QWait ? DateTime.Now : null), ("note", ""), ("seen", 0));
            foreach (var (l, n) in ch) Add(l, l.D("boxes"), n, QWait); foreach (var p in pend.Where(p => ch.All(c => c.L.L("id") != p.L("line")))) if (dl.FirstOrDefault(x => x.L("id") == p.L("line")) is { } l) Add(l, p.D("new"), l.D("boxes"), QUndo); return true;
        }
        /// <summary>المخزن أو المراجع: الكميات اتأكدت — الإذن والتصريح والرصيد بيتظبطوا. place: رقم التعديل ← الناقص راح فين.</summary>
        public static int QtySettle(IEnumerable<long> deliveries, Dictionary<long, string> place, string user)
        {
            if (!Session.Has("warehouse_issue", "delivery_review")) throw new FinError("التأكيد للمخزن أو المراجعة بس"); var ids = deliveries.Distinct().ToList(); int n = 0; using var s = new Sess(true); var det = new List<string>();
            foreach (long did in ids)
            {
                var q = Qs(s, "q.delivery_id=@d AND q.status=@w ORDER BY q.id", ("d", did), ("w", QWait)); if (q.Count == 0) continue; foreach (var r in q) if (r.D("new") < r.D("old") && place.GetValueOrDefault(r.L("id")) is not (PlStock or PlLost)) throw new FinError($"الصنف {r.S("code")}: اختار الكمية الناقصة راحت فين");
                foreach (var r in q) { string pl = r.D("new") > r.D("old") ? PlOut : place[r.L("id")]; if (s.Exec("UPDATE qty_requests SET status=@s,decided_by=@u,decided_at=@t,place=@p WHERE id=@i AND status=@w", ("s", QDone), ("u", Cut(user, 60)), ("t", DateTime.Now), ("p", pl), ("i", r.L("id")), ("w", QWait)) != 1) throw new FinError("حد تاني أكّد التعديل ده دلوقتي — حدّث الشاشة"); r["place"] = pl; det.Add($"{r.S("delivery")} {r.S("code")}: {r.D("old"):0.###}←{r.D("new"):0.###} {pl}"); n++; }
                Apply(s, did, q, user);
            }
            s.Commit(); if (n > 0) Log("تأكيد تعديل كمية", "deliveries", ids, user, string.Join("، ", det.Take(12))); return n;
        }
        static void Apply(Sess s, long did, List<Row> reqs, string user)
        {
            var d = s.All("SELECT number,cp_number,status,permit_id,warehouse_id FROM deliveries WHERE id=@i", r => (No: r.Str(0), Cp: r.Str(1), St: r.Str(2), P: r.Lng(3), W: r.Lng(4)), ("i", did)).First(); if (d.St == DCan) throw new FinError($"الإذن {d.No} ملغي"); var dl = Rs(s, "id:i pl:i item_id:i mpb:n boxes:n qty:n p:n disc:n vr:n", "SELECT id,permit_line_id,item_id,m_per_box,boxes,qty,unit_price,discount_pct,vat_rate FROM delivery_lines WHERE delivery_id=@i", ("i", did));
            foreach (var q in reqs)
            {
                var l = dl.FirstOrDefault(x => x.L("id") == q.L("line")); if (l == null || Math.Abs(l.D("boxes") - q.D("old")) >= .001) throw new FinError($"الصنف {q.S("code")}: كمية الإذن اتغيّرت — افتح الفاتورة واحفظها تاني"); double nb = q.D("new"), nq = nb == 0 ? 0 : l.D("mpb") != 0 ? Cycle.M2(nb, l.D("mpb")) : Services.R3(l.D("qty") * nb / l.D("boxes")), fb = Services.R3(l.D("boxes") - nb), fq = Services.R3(l.D("qty") - nq);
                // سطر الإذن بيفضل حتى لو بقى صفر، عشان لو الكمية رجعت تاني
                var c = Services.CalcLine(nq, l.D("p"), l.D("disc"), l.D("vr")); s.Exec("UPDATE delivery_lines SET boxes=@b,qty=@q,net=@n,vat=@v,total=@t WHERE id=@i", ("b", nb), ("q", nq), ("n", c.Net), ("v", c.Vat), ("t", c.Total), ("i", l.L("id")));
                if (l.L("pl") != 0) s.Exec("UPDATE permit_lines SET delivered_boxes=ROUND(delivered_boxes-@b,3), delivered_qty=ROUND(delivered_qty-@q,3) WHERE id=@i", ("b", fb), ("q", fq), ("i", l.L("pl")));
                if (l.L("item_id") != 0) { string n = $"{d.Cp} / {d.No} — عدّلها {q.S("user")}"; Move(s, Today, l.L("item_id"), d.W, fq, fb, "تعديل تسليم", n, user); if (q.S("place") == PlLost) Move(s, Today, l.L("item_id"), d.W, -fq, -fb, "هالك تحميل", n, user); }
            }
            var all = Rs(s, "boxes:n qty:n p:n disc:n vr:n", "SELECT boxes,qty,unit_price,discount_pct,vat_rate FROM delivery_lines WHERE delivery_id=@i", ("i", did)); var t = Services.CalcTotals(all.Select(r => Services.CalcLine(r.D("qty"), r.D("p"), r.D("disc"), r.D("vr")))); s.Exec("UPDATE deliveries SET subtotal=@a,discount=@b,vat=@v,total=@t,boxes=@x,meters=@m WHERE id=@i", ("a", t.Subtotal), ("b", t.Discount), ("v", t.Vat), ("t", t.Total), ("x", Q2(all.Sum(x => x.D("boxes")))), ("m", Q2(all.Sum(x => x.D("qty")))), ("i", did));
            // حالة التصريح على حسب الباقي: المخزن يقدر يصرف الباقي بإذن جديد، أو يتقفل
            var ps = s.One("SELECT status FROM permits WHERE id=@i", ("i", d.P)) as string; if (ps is PDone or PPart) { bool left = s.Num("SELECT COUNT(*) FROM permit_lines WHERE permit_id=@i AND boxes-delivered_boxes>0.001", ("i", d.P)) > 0, any = s.Num("SELECT COUNT(*) FROM permit_lines WHERE permit_id=@i AND delivered_boxes>0.000001", ("i", d.P)) > 0; s.Exec("UPDATE permits SET status=@s WHERE id=@i", ("s", !left ? PDone : any ? PPart : POk), ("i", d.P)); }
        }
        /// <summary>المدير: موافق أو رافض. الرفض بيرجّع الإذن للمبيعات بالسبب.</summary>
        public static void QtyManager(IEnumerable<long> deliveries, bool yes, string note, string user)
        {
            if (Session.Current?.IsAdmin != true) throw new FinError("الموافقة دي للمدير بس"); if (!yes && T(note) == "") throw new FinError("اكتب سبب الرفض"); var ids = deliveries.Distinct().ToList(); using var s = new Sess(true); int n = MgrSet(s, ids, yes ? "ok" : "no", note, user); if (n == 0) throw new FinError("مفيش تعديل مستني موافقة المدير هنا");
            if (!yes) foreach (long i in ids) { s.Exec("UPDATE deliveries SET status=@s WHERE id=@i AND status IN (@a,@b)", ("s", DFix), ("i", i), ("a", DOut), ("b", DOk)); s.Exec("UPDATE deliveries SET review_notes=@n WHERE id=@i", ("n", Cut($"المدير رفض تعديل الكمية: {T(note)}", 300)), ("i", i)); }
            s.Commit(); Log(yes ? "المدير وافق على تعديل كمية" : "المدير رفض تعديل كمية", "deliveries", ids, user, T(note));
        }
        static int MgrSet(Sess s, List<long> ids, string v, string note, string user) => ids.Count == 0 ? 0 : s.Exec($"UPDATE qty_requests SET mgr=@m,mgr_by=@u,mgr_at=@t,note=@n WHERE mgr=@e AND status IN (@a,@b) AND delivery_id IN {In(ids)}", ("m", v), ("u", Cut(user, 60)), ("t", DateTime.Now), ("n", Cut(T(note), 300)), ("e", ""), ("a", QWait), ("b", QDone));
        /// <summary>قبل اعتماد المراجع: كل تعديل لازم يتأكد، والمرفوض يرجع للمبيعات. لو المراجع هو المدير تبقى موافقة واحدة.</summary>
        static void BeforeReview(IEnumerable<long> ids, string user)
        {
            var l = ids.ToList(); var q = QtyOf(l); static string No(IEnumerable<Row> r) => string.Join("، ", r.Select(x => x.S("delivery")).Distinct()); var no = q.Where(r => r.S("mgr") == "no").ToList(); if (no.Count > 0) throw new FinError($"المدير رفض تعديل الكمية في: {No(no)} — رجّعها للمبيعات تتعدّل."); var w = q.Where(r => r.S("status") == QWait).ToList(); if (w.Count > 0) throw new FinError($"فيه كمية اتعدّلت ولسه متأكدتش في: {No(w)} — اعتمدها من زرار الاعتماد اللي في الشاشة عشان تحدد الفرق راح فين.");
            if (Session.Current?.IsAdmin == true && q.Any(r => r.S("mgr") == "")) { using var s = new Sess(true); MgrSet(s, l, "ok", "", user); s.Commit(); }
        }
        static bool MgrBlocks(Sess s, long did) => Qs(s, $"{LiveQ} AND q.delivery_id=@d", ("d", did)).Any(r => r.S("mgr") is "" or "no");
        public static List<string> MgrWaiting(string channel) => QtyOf(Deliveries(null, null, DOk, "", null, channel).Select(r => r.L("id"))).Where(r => r.S("mgr") is "" or "no").Select(r => r.S("delivery")).Distinct().ToList();
        static void QtyDrop(Sess s, long did) => s.Exec("UPDATE qty_requests SET status=@o WHERE delivery_id=@d AND status=@w", ("o", QUndo), ("d", did), ("w", QWait));

        internal static void QtyDropped(Sess s, long did) => s.Exec("UPDATE qty_requests SET status=@o WHERE delivery_id=@d AND status IN (@w,@x)", ("o", QOld), ("d", did), ("w", QWait), ("x", QDone));

        // ---------------------------------------------------- الجرس
        static string QSeenKey => $"qty_seen_{Session.Current?.Id}";
        /// <summary>المدير: اللي مستني موافقته + الجديد. المخزن والمراجعة: الجديد للعلم. الموظف: رد المدير على تعديله.</summary>
        public static List<Row> QtyNews()
        {
            var u = Session.Current; if (u == null) return new(); bool st = Session.Has("warehouse_issue", "delivery_review"); long seen = long.TryParse(Setting(QSeenKey), out var n) ? n : 0; using var s = new Sess(); var l = new List<Row>();
            if (u.IsAdmin) l.AddRange(Qs(s, $"{LiveQ} AND q.mgr=@e ORDER BY q.id DESC", ("e", ""))); if (st) l.AddRange(Qs(s, "q.id>@n AND q.status<>@o AND q.[user]<>@u ORDER BY q.id DESC" + Top(500), ("n", seen), ("o", QOld), ("u", Session.Name)));
            l.AddRange(Qs(s, "q.[user]=@u AND q.seen=0 AND q.mgr IN (@a,@b) AND q.mgr_by<>@u ORDER BY q.id DESC", ("u", Session.Name), ("a", "ok"), ("b", "no"))); return l.GroupBy(r => r.L("id")).Select(g => g.First()).OrderByDescending(r => r.L("id")).ToList();
        }
        public static void QtySeen(List<Row> l) { if (l.Count == 0) return; if (Session.Has("warehouse_issue", "delivery_review")) { long seen = long.TryParse(Setting(QSeenKey), out var n) ? n : 0; SetSetting(QSeenKey, Math.Max(seen, l.Max(r => r.L("id"))).ToString()); } using var s = new Sess(true); s.Exec("UPDATE qty_requests SET seen=1 WHERE [user]=@u AND mgr<>@e AND id<=@m", ("u", Session.Name), ("e", ""), ("m", l.Max(r => r.L("id")))); s.Commit(); }
        public static string MgrText(Row r) => r.S("status") is QUndo or QOld ? "—" : r.S("mgr") switch { "ok" => $"وافق ✓ ({r.S("mgr_by")})", "no" => $"رفض ✗ ({r.S("mgr_by")}): {r.S("note")}", "old" => "اترفض واتعدّل", _ => "لسه" };
        public static string StText(Row r) => r.S("status") == QDone ? $"{r.S("place").Split(" (")[0]} — {r.S("decided_by")}" : r.S("status");
    }
}
