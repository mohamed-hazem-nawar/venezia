using VeneziaErp.Logic;

namespace VeneziaErp.Data;

/// <summary>
/// تحويل فيه مخزن التصدير (قرار المستخدم 31-12-2026): مسؤول المخزن يسجّل الطلب، وواحد من المبيعات المحلية وواحد من التصدير يوافقوا
/// بأي ترتيب، والرصيد مايتحركش غير بعد الموافقتين. الرفض بسبب مكتوب ويرجع للمخزن يتعدّل أو يتلغي.
/// </summary>
public static partial class Fin
{
    public static partial class Tr
    {
        public const string Wait = "مستني الموافقات", Done = "اتنفّذ", No = "مرفوض", Off = "ملغي";
        public sealed record Ln(long Item, string Code, string Name, double Boxes);
        const string M = "id:i number at:t from_id:i to_id:i notes user status loc loc_by loc_at:t exp exp_by exp_at:t reason done_at:t seen:i wf wt",
            S = "SELECT r.id,r.number,r.at,r.from_id,r.to_id,r.notes,r.[user],r.status,r.loc,r.loc_by,r.loc_at,r.exp,r.exp_by,r.exp_at,r.reason,r.done_at,r.seen,a.name,b.name FROM transfer_requests r LEFT JOIN warehouses a ON a.id=r.from_id LEFT JOIN warehouses b ON b.id=r.to_id WHERE ";
        // 3 صلاحيات لوحدها في «المستخدمين والصلاحيات» — المدير يقدر يسد مكان أي قسم واسمه بيتكتب على الورقة
        public static bool IsStore => Session.Has("transfer_request");
        public static bool CanLoc => Session.Has("transfer_ok_local");
        public static bool CanExp => Session.Has("transfer_ok_export");
        /// <summary>أي تحويل طرفه مخزن التصدير لازم موافقتين — حتى لو الطرف التاني مخزن مخصّص (مفيش لف من ورا الموافقة).</summary>
        public static bool Needs(long from, long to) { using var s = new Sess(); return Needs(s, from, to); }
        internal static bool Needs(Sess s, long from, long to) => s.Num($"SELECT COUNT(*) FROM warehouses WHERE kind='export' AND id IN (@a,@b)", ("a", from), ("b", to)) > 0;

        public static List<Row> Lines(long id) { using var s = new Sess(); return LinesOf(s, id); }
        static List<Row> LinesOf(Sess s, long id) => Rs(s, "id:i item_id:i code name size sorting boxes:n qty:n f0:n t0:n", "SELECT l.id,l.item_id,l.code,l.name,COALESCE(i.size,''),COALESCE(i.sorting,''),l.boxes,l.qty,l.from_before,l.to_before FROM transfer_lines l LEFT JOIN items i ON i.id=l.item_id WHERE l.request_id=@i ORDER BY l.id", ("i", id));
        public static string Desc(long item) { using var s = new Sess(); return s.All("SELECT name,size,sorting FROM items WHERE id=@i", r => string.Join("  ", new[] { r.Str(0), r.Str(1), r.Str(2) }.Where(x => x != "")), ("i", item)).FirstOrDefault() ?? ""; }
        public static Row Get(long id) { using var s = new Sess(); return Get(s, id); }
        static Row Get(Sess s, long id) => Rs(s, M, S + "r.id=@i", ("i", id)).FirstOrDefault() ?? throw new FinError("طلب التحويل مش موجود");
        static List<Row> Fill(Sess s, List<Row> l) { foreach (var r in l) { var x = LinesOf(s, r.L("id")); r["items"] = string.Join("، ", x.Select(z => $"{z.S("code")} ({z.D("boxes"):0.###})")); r["boxes"] = x.Sum(z => z.D("boxes")); r["n"] = (long)x.Count; } return l; }
        public static List<Row> Log(int days = 60) { using var s = new Sess(); return Fill(s, Rs(s, M, S + "r.at>=@a OR r.status=@w ORDER BY r.id DESC" + Top(500), ("a", DateTime.Today.AddDays(-days)), ("w", Wait))); }

        /// <summary>طلب جديد أو تعديل طلب مستني/مرفوض: أي تعديل بيرجّع الموافقتين من الأول.</summary>
        public static (long Id, string Number) Save(long id, long from, long to, List<Ln> lines, string notes, string user)
        {
            if (!IsStore) throw new FinError("التحويل من أو إلى مخزن التصدير محتاج صلاحية «تسجيل الطلب» — مسؤول المخزن بس"); if (from == 0 || to == 0) throw new FinError("اختار المخزن المصدر والهدف"); if (from == to) throw new FinError("المخزن المصدر والهدف لازم يكونوا مختلفين"); if (lines.Count == 0) throw new FinError("ضيف صنف واحد على الأقل"); if (lines.Any(l => l.Item == 0 || l.Boxes <= 0)) throw new FinError("اكتب عدد الكراتين لكل صنف"); if (lines.GroupBy(l => l.Item).FirstOrDefault(g => g.Count() > 1) is { } dup) throw new FinError($"الصنف {dup.First().Code} مكرر — اجمع كميته في سطر واحد"); if ((notes ?? "").Trim() == "") throw new FinError("اكتب سبب التحويل");
            using var s = new Sess(true); if (!Needs(s, from, to)) throw new FinError("التحويل ده مش محتاج موافقات"); foreach (var l in lines) Wh.CheckOut(s, l.Item, from, l.Boxes); string no;
            var v = new (string, object?)[] { ("at", DateTime.Now), ("from_id", from), ("to_id", to), ("notes", Cut(notes!.Trim(), 300)), ("user", Cut(user, 60)), ("status", Wait), ("loc", ""), ("loc_by", ""), ("loc_at", null), ("exp", ""), ("exp_by", ""), ("exp_at", null), ("reason", ""), ("done_at", null), ("seen", 0) };
            if (id == 0) { no = Next(s, "transfer_requests", "TR", "transfer_no"); id = s.Insert("transfer_requests", v.Prepend(("number", no)).ToArray()); }
            else
            {
                if (s.Exec("UPDATE transfer_requests SET at=@t,from_id=@f,to_id=@o,notes=@n,[user]=@u,status=@w,loc=@e,loc_by=@e,loc_at=NULL,exp=@e,exp_by=@e,exp_at=NULL,reason=@e,seen=0 WHERE id=@i AND status IN (@w,@x)", ("t", DateTime.Now), ("f", from), ("o", to), ("n", Cut(notes!.Trim(), 300)), ("u", Cut(user, 60)), ("w", Wait), ("x", No), ("e", ""), ("i", id)) != 1) throw new FinError($"الطلب حالته «{Get(s, id).S("status")}» — ماينفعش يتعدّل"); no = Get(s, id).S("number"); s.Exec("DELETE FROM transfer_lines WHERE request_id=@i", ("i", id));
            }
            foreach (var l in lines) s.Insert("transfer_lines", ("request_id", id), ("item_id", l.Item), ("code", Cut(l.Code, 40)), ("name", Cut(l.Name, 200)), ("boxes", Services.R3(l.Boxes)), ("qty", 0.0), ("from_before", 0.0), ("to_before", 0.0)); s.Commit(); Audit("طلب تحويل بين المخازن", no, string.Join("، ", lines.Take(12).Select(l => $"{l.Code}: {l.Boxes:0.###}")), user); return (id, no);
        }
        /// <summary>موافقة قسم. لما الموافقتين يكملوا الرصيد بيتحرك في نفس الخطوة. بيرجّع true لو التحويل اتنفّذ.</summary>
        public static bool Approve(long id, bool local, string user)
        {
            if (!(local ? CanLoc : CanExp)) throw new FinError(local ? "معندكش صلاحية موافقة المبيعات المحلية على التحويل" : "معندكش صلاحية موافقة مبيعات التصدير على التحويل"); string c = local ? "loc" : "exp"; using var s = new Sess(true);
            if (s.Exec($"UPDATE transfer_requests SET {c}=@k,{c}_by=@u,{c}_at=@t WHERE id=@i AND status=@w AND {c}=@e", ("k", "ok"), ("u", Cut(user, 60)), ("t", DateTime.Now), ("i", id), ("w", Wait), ("e", "")) != 1) throw new FinError("الطلب ده اتوافق عليه من قسمك أو اتقفل خلاص — حدّث الشاشة");
            var r = Get(s, id); if (r.S("user") == user && Session.Current?.IsAdmin != true) throw new FinError("اللي عمل طلب التحويل مايوافقش عليه بنفسه"); bool go = r.S("loc") == "ok" && r.S("exp") == "ok";
            if (go)
            {
                string by = $"{r.S("number")} — محلي: {r.S("loc_by")}، تصدير: {r.S("exp_by")} — {r.S("notes")}";
                foreach (var l in LinesOf(s, id)) { var m = Wh.MoveOver(s, l.L("item_id"), r.L("from_id"), r.L("to_id"), l.D("boxes"), r.S("user"), Cut(by, 250)); s.Exec("UPDATE transfer_lines SET qty=@q,from_before=@f,to_before=@t WHERE id=@i", ("q", m.Qty), ("f", m.From), ("t", m.To), ("i", l.L("id"))); }
                if (s.Exec("UPDATE transfer_requests SET status=@d,done_at=@t WHERE id=@i AND status=@w", ("d", Done), ("t", DateTime.Now), ("i", id), ("w", Wait)) != 1) throw new FinError("حد تاني نفّذ الطلب دلوقتي — حدّث الشاشة");
            }
            s.Commit(); Audit(local ? "موافقة المحلي على تحويل" : "موافقة التصدير على تحويل", r.S("number"), go ? "التحويل اتنفّذ" : "مستني القسم التاني", user); return go;
        }
        public static void Reject(long id, bool local, string why, string user)
        {
            if (!(local ? CanLoc : CanExp)) throw new FinError("الرفض للقسم صاحب الموافقة بس"); if ((why ?? "").Trim() == "") throw new FinError("اكتب سبب الرفض"); string c = local ? "loc" : "exp"; using var s = new Sess(true);
            if (s.Exec($"UPDATE transfer_requests SET status=@n,{c}=@k,{c}_by=@u,{c}_at=@t,reason=@r,seen=0 WHERE id=@i AND status=@w", ("n", No), ("k", "no"), ("u", Cut(user, 60)), ("t", DateTime.Now), ("r", Cut(why!.Trim(), 300)), ("i", id), ("w", Wait)) != 1) throw new FinError("الطلب ده اتقفل خلاص — حدّث الشاشة"); string no = Get(s, id).S("number"); s.Commit(); Audit("رفض تحويل بين المخازن", no, why.Trim(), user);
        }
        public static void Cancel(long id, string user)
        { if (!IsStore) throw new FinError("الإلغاء لمسؤول المخزن بس"); using var s = new Sess(true); if (s.Exec("UPDATE transfer_requests SET status=@o,seen=1 WHERE id=@i AND status IN (@w,@n)", ("o", Off), ("i", id), ("w", Wait), ("n", No)) != 1) throw new FinError($"الطلب حالته «{Get(s, id).S("status")}» — لو اتنفّذ اعمل طلب عكسي"); string no = Get(s, id).S("number"); s.Commit(); Audit("إلغاء طلب تحويل", no, "", user); }

        /// <summary>الجرس: كل قسم اللي مستني موافقته (بيفضل لحد ما يرد)، والمخزن نتيجة طلباته لحد ما يطّلع.</summary>
        public static List<Row> News()
        {
            if (Session.Current == null) return new(); using var s = new Sess(); var l = new List<Row>(); if (CanLoc) l.AddRange(Rs(s, M, S + "r.status=@w AND r.loc=@e", ("w", Wait), ("e", ""))); if (CanExp) l.AddRange(Rs(s, M, S + "r.status=@w AND r.exp=@e", ("w", Wait), ("e", "")));
            l.AddRange(Rs(s, M, S + "r.[user]=@u AND r.seen=0 AND r.status IN (@d,@n)", ("u", Session.Name), ("d", Done), ("n", No))); return Fill(s, l.GroupBy(r => r.L("id")).Select(g => g.First()).OrderByDescending(r => r.L("id")).ToList());
        }
        public static void Seen(IEnumerable<Row> l) { var ids = l.Where(r => r.S("status") is Done or No && r.S("user") == Session.Name).Select(r => r.L("id")).ToList(); if (ids.Count == 0) return; using var s = new Sess(true); s.Exec($"UPDATE transfer_requests SET seen=1 WHERE id IN ({string.Join(",", ids)})"); s.Commit(); }
        public static string Side(Row r, string c) => r.S(c) switch { "ok" => $"وافق ✓ ({r.S(c + "_by")})", "no" => $"رفض ✗ ({r.S(c + "_by")})", _ => r.S("status") == Wait ? "لسه" : "—" };
    }
}
