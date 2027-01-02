using System.Text.Json;
using System.Text.RegularExpressions;

namespace VeneziaErp.Data;

/// <summary>منطق الشؤون الإدارية — نقل sales/hr.py بنفس المعادلات والدورات (21→20) على نفس الجداول.</summary>
public static partial class Fin
{
    public static partial class Hd
    {
        // ------------------------------------------------------------------ ثوابت
        public const string S1 = "الوردية الأولى", S2 = "الوردية الثانية", S3 = "الوردية الثالثة", AllF = "كل المصانع";
        public static readonly string[] Shifts = { S1, S2, S3 }, ArDays = { "الأحد", "الإثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت" };
        public static readonly string[] ArMonths = { "", "يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر" };
        public static readonly string[] Effects = { "حضور", "غياب", "راحة", "يوم سنوي", "نصف يوم سنوي", "عارضة", "مرضى", "إصابة", "بدون أجر", "نصف يوم بدون أجر", "يوم مدفوع الأجر", "عيادة", "بدل راحة", "بدل إصابة", "بدل إضافي", "مأمورية", "غير مكلف", "لا تغيير" };
        public static readonly string[] WarnKinds = { "لفت نظر", "إنذار أول", "إنذار ثانٍ", "إنذار ثالث", "إنذار نهائي" }, CertKinds = { "شهادة خبرة", "إفادة تأمينية", "بيان حالة وظيفية" }, Marital = { "أعزب", "متزوج", "مطلق", "أرمل" };
        public static readonly string[] Govs = { "القاهرة", "الجيزة", "القليوبية", "الإسكندرية", "الشرقية", "المنوفية", "الغربية", "الدقهلية", "البحيرة", "كفر الشيخ", "دمياط", "بورسعيد", "الإسماعيلية", "السويس", "الفيوم", "بني سويف", "المنيا", "أسيوط", "سوهاج", "قنا", "الأقصر", "أسوان", "مطروح", "شمال سيناء", "جنوب سيناء", "البحر الأحمر", "الوادي الجديد", "دمنهور" };
        public static readonly Dictionary<string, string> StLabel = new() { ["active"] = "على رأس العمل", ["suspended_temp"] = "موقوف مؤقتًا", ["suspended_final"] = "موقوف نهائي" };
        static double An(string e) => e == "يوم سنوي" ? 1 : e == "نصف يوم سنوي" ? .5 : 0; static double Ca(string e) => e == "عارضة" ? 1 : 0;
        static readonly Dictionary<string, string> LeaveTypes = new() { ["يوم سنوي"] = "annual", ["نصف يوم سنوي"] = "annual", ["عارضة"] = "casual", ["مرضى"] = "sick", ["إصابة"] = "injury", ["بدون أجر"] = "unpaid", ["نصف يوم بدون أجر"] = "unpaid" };
        public static string DayName(DateOnly d) => ArDays[(int)d.DayOfWeek]; static double R1(double x) => Math.Round(x, 1, MidpointRounding.ToEven);
        public static (DateOnly A, DateOnly B) Cycle(int y, int m) => (new DateOnly(y, m, 1).AddMonths(-1).AddDays(20), new DateOnly(y, m, 20));
        public static string CycleLabel(int y, int m) { int p = m == 1 ? 12 : m - 1; return $"{ArMonths[m]} {y} (21 {ArMonths[p]} – 20 {ArMonths[m]})"; }
        static bool Hit(Row e, string q) => q == "" || e.S("code").Hit(q) || e.S("name").Hit(q) || (T(q).All(c => char.IsDigit(c)) ? T(q).Length >= 7 ? new[] { "national_id", "insurance_no", "mobile", "phone", "card_code" } : new[] { "card_code" } : T(q).Length >= 3 ? new[] { "job", "form_emp", "sub_form_emp", "card_code" } : Array.Empty<string>()).Any(k => e.S(k).Hit(q));   // رقم قصير = كود بس، عشان كود 103193 ماجيبش موظف رقمه القومي فيه نفس الأرقام
        static bool Fac(Row e, string f) => f is "" or "all" or AllF || e.S("factory") == f;

        // ------------------------------------------------------------------ الموظفين
        const string EM = "id:i code name factory form_emp sub_form_emp job hire_date:d hire_date_old:d leave_date:d national_id insurance_no insurance_job insurance_date:d education marital address box_no phone mobile specialty card_code contract contract_end:d shift status status_note notes photo managers_gate:b leave_blocked:b pay_method";
        static readonly string EC = string.Join(",", EM.Split(' ').Select(x => x.Split(':')[0]));
        static List<Row> Emps(Sess s, string where = "", params (string, object?)[] ps) => Rs(s, EM, $"SELECT {EC} FROM employees{(where == "" ? "" : " WHERE " + where)} ORDER BY code", ps);
        public static List<Row> All() { using var s = new Sess(); return Emps(s); }
        public static Row? Get(long id) { using var s = new Sess(); return Emps(s, "id=@i", ("i", id)).FirstOrDefault(); }
        public static string[] Factories() { using var s = new Sess(); return s.All("SELECT DISTINCT factory FROM employees", r => r.Str(0)).Where(x => x != "").ToArray(); }
        public static string[] Departments() { using var s = new Sess(); return s.All("SELECT DISTINCT form_emp FROM employees", r => r.Str(0)).Where(x => x != "").OrderBy(x => x, StringComparer.Ordinal).ToArray(); }
        public static List<string> Labels() { using var s = new Sess(); return s.All("SELECT code,name FROM employees ORDER BY code", r => $"{r.Str(0)} — {r.Str(1)}"); }
        public static long Find(string text) { string c = T(text).Split(" — ")[0].Trim(); if (c == "") throw new FinError("اختار الموظف الأول"); using var s = new Sess(); return s.One("SELECT id FROM employees WHERE code=@c", ("c", c)) is { } i ? Convert.ToInt64(i) : throw new FinError($"الكود «{c}» مش موجود في الموظفين"); }
        public static List<long> FindMany(string text) { var c = Regex.Split(T(text), @"[\s,،;]+").Where(x => x != "").Distinct().ToList(); if (c.Count == 0) throw new FinError("اكتب كود موظف واحد على الأقل"); return c.Select(Find).ToList(); }
        static string Nm(Row e) => $"{e.S("code")} — {e.S("name")}"; static string NmOf(Sess s, long id) => s.All("SELECT code,name FROM employees WHERE id=@i", r => $"{r.Str(0)} — {r.Str(1)}", ("i", id)).FirstOrDefault() ?? "";
        public static List<Row> Directory(string status, string factory, string q)
        { using var s = new Sess(); return Emps(s).Where(e => (status is "all" or "gate" || e.S("status") == status) && (status != "gate" || e.B("managers_gate")) && Fac(e, factory) && (q == "" || new[] { "name", "code", "national_id", "phone", "mobile", "sub_form_emp" }.Any(k => e.S(k).Hit(q)))).ToList(); }
        public static (int Total, int Active, int Temp, int Final, int Photos, int Gate) DirStats() { var e = All(); int N(string k) => e.Count(x => x.S("status") == k); return (e.Count, N("active"), N("suspended_temp"), N("suspended_final"), e.Count(x => x.S("photo") != ""), e.Count(x => x.B("managers_gate"))); }
        public static string NormMobile(string m) { string s = new(T(m).Where(char.IsAsciiDigit).ToArray()); if (s.StartsWith("0020")) s = s[4..]; else if (s.StartsWith("20") && s.Length >= 12) s = s[2..]; return s.Length == 10 && s[0] == '1' ? "0" + s : s; }
        static string FactoryOf(string t) { t = t.Replace("فينسيا", "فينيسيا"); foreach (char n in "123") if (t.Contains($"فينيسيا {n}") || t.Contains($"فينيسيا{n}")) return $"فينيسيا {n}"; return ""; }
        static readonly string[] EmpText = { "name", "factory", "form_emp", "sub_form_emp", "job", "national_id", "insurance_no", "insurance_job", "education", "specialty", "notes", "marital", "address", "box_no", "phone", "mobile", "contract", "shift", "photo", "status" };
        /// <summary>save_employee: إضافة أو تعديل (الموجود في data بس).</summary>
        public static long SaveEmployee(Dictionary<string, object?> d, long id = 0, string? seen = null)
        { using var s = new Sess(true); Same(s, "employees", id, seen); id = SaveEmp(s, d, id); s.Commit(); return id; }
        /// <summary>الرقم القومي (14 رقم بتاريخ ميلاد معقول ومش مكرر) والموبايل — اللي اتغيّر بس، عشان القديم الغلط مايمنعش تعديل باقي البيانات.</summary>
        internal static void CheckIds(Sess s, long id, string? nid, string? mob)
        {
            var o = id == 0 ? null : Emps(s, "id=@i", ("i", id)).FirstOrDefault(); if (nid is { Length: > 0 } && nid != (o?.S("national_id") ?? ""))
            {
                if (nid.Length != 14 || !nid.All(char.IsAsciiDigit)) throw new FinError($"الرقم القومي لازم يكون 14 رقم بالظبط (دخلت {nid.Length})."); if (Nid(nid).B is not { } b || b > Today.AddYears(-14)) throw new FinError("الرقم القومي مش مظبوط — تاريخ الميلاد اللي جواه غلط، راجعه من البطاقة");
                if (Emps(s, "national_id=@n AND id<>@i", ("n", nid), ("i", id)).FirstOrDefault() is { } x) throw new FinError($"الرقم القومي ده متسجّل للموظف {x.S("name")} ({x.S("code")})");
            }
            if (mob is { Length: > 0 } && mob != (o?.S("mobile") ?? "") && (mob.Length != 11 || !mob.StartsWith("01"))) throw new FinError($"رقم الموبايل لازم يكون 11 رقم ويبدأ بـ01 (دخلت «{mob}»)");
        }
        static long SaveEmp(Sess s, Dictionary<string, object?> d, long id)
        {
            string code = T(d.GetValueOrDefault("code") as string);
            if (id == 0) { if (code == "") throw new FinError("لازم كود الموظف"); if (s.One("SELECT id FROM employees WHERE code=@c", ("c", code)) != null) throw new FinError($"الكود {code} متسجّل قبل كده"); if (T(d.GetValueOrDefault("name") as string) == "") throw new FinError("لازم اسم الموظف"); }
            else if (d.ContainsKey("code") && (code == "" || s.One("SELECT id FROM employees WHERE code=@c AND id<>@i", ("c", code), ("i", id)) != null)) throw new FinError($"الكود «{code}» فاضي أو مستخدم لموظف تاني");
            var v = new Dictionary<string, object?>(); if (d.ContainsKey("code") || id == 0) v["code"] = code; foreach (var k in EmpText) if (d.TryGetValue(k, out var x)) v[k] = k == "mobile" ? NormMobile(x as string ?? "") : T(x as string);
            CheckIds(s, id, v.GetValueOrDefault("national_id") as string, v.GetValueOrDefault("mobile") as string);
            foreach (var k in new[] { "hire_date", "hire_date_old", "insurance_date", "leave_date", "contract_end" }) if (d.TryGetValue(k, out var x)) v[k] = x as DateOnly?; if (d.TryGetValue("managers_gate", out var g)) v["managers_gate"] = g is true; if (d.TryGetValue("status_note", out var sn)) v["status_note"] = T(sn as string);
            string fe = v.GetValueOrDefault("form_emp") as string ?? (id == 0 ? "" : s.One("SELECT form_emp FROM employees WHERE id=@i", ("i", id)) as string ?? ""), fa = v.GetValueOrDefault("factory") as string ?? (id == 0 ? "" : s.One("SELECT factory FROM employees WHERE id=@i", ("i", id)) as string ?? ""); if (fa == "" && fe != "") v["factory"] = FactoryOf(fe);
            if (id == 0)
            {
                var a = new Dictionary<string, object?>(); foreach (var c in EM.Split(' ').Skip(1)) { var p = c.Split(':'); a[p[0]] = p.Length == 1 ? "" : p[1] == "b" ? false : null; } a["contract"] = "عقد"; a["shift"] = S1; a["status"] = "active"; a["pay_method"] = "بنك"; foreach (var (k, x) in v) if (x is not "" || a[k] is null) a[k] = x;
                a["extra"] = ""; a["created_at"] = DateTime.Now; return s.Insert("employees", a.Select(x => (x.Key, x.Value)).ToArray());
            }
            if (v.Count > 0) s.Exec("UPDATE employees SET " + string.Join(",", v.Keys.Select(k => $"{k}=@{k}")) + " WHERE id=@id", v.Select(x => (x.Key, x.Value)).Append(("id", id)).ToArray()); if (v.GetValueOrDefault("status") as string is "active") Trash.Close(s, "employees", id); return id;
        }
        public static void SetStatus(long id, string st, string note = "")
        {
            using var s = new Sess(true); var e = Emps(s, "id=@i", ("i", id)).FirstOrDefault() ?? throw new FinError("الموظف مش موجود"); if (e.S("status") == st) return;
            if (st == "active") Trash.Close(s, "employees", id); else if (e.S("status") == "active") Trash.Hidden(s, Trash.Stop, "الشؤون الإدارية", "موظف", Nm(e), "employees", id, "status", e.S("status"), note, Session.Name);
            s.Exec("UPDATE employees SET status=@s" + (note != "" ? ",status_note=@n" : "") + " WHERE id=@i", ("s", st), ("n", note), ("i", id)); s.Commit(); Audit("حالة موظف", Nm(e), $"{StLabel.GetValueOrDefault(e.S("status"), "")} ← {StLabel.GetValueOrDefault(st, st)}{(note == "" ? "" : " — " + note)}", Session.Name);
        }
        public static void Transfer(long id, string factory, string dept) { using var s = new Sess(true); var e0 = Emps(s, "id=@i", ("i", id)).FirstOrDefault() ?? throw new FinError("الموظف مش موجود"); if (T(dept) == e0.S("form_emp")) dept = ""; /* نفس القسم: الفرعي يفضل زي ما هو */ if (T(factory) != "") s.Exec("UPDATE employees SET factory=@f WHERE id=@i", ("f", T(factory)), ("i", id)); if (T(dept) != "") s.Exec("UPDATE employees SET form_emp=@d,sub_form_emp=@d WHERE id=@i", ("d", T(dept)), ("i", id)); s.Commit(); if (T(dept) != "" || T(factory) != "" && T(factory) != e0.S("factory")) Audit("نقل موظف", Nm(e0), $"{e0.S("factory")} / {e0.S("form_emp")} ← {(T(factory) == "" ? e0.S("factory") : T(factory))} / {(T(dept) == "" ? e0.S("form_emp") : T(dept))}", Session.Name); }
        public static readonly (string Key, string Label)[] Scopes = { ("all", "كل الموظفين"), ("factory", "مصنع"), ("dept", "قسم"), ("sub", "قسم فرعي"), ("code", "كود موظف"), ("codes", "أكواد (قايمة)") };
        public static string ScopeKey(string label) => Scopes.First(x => x.Label == label).Key;
        static List<Row> InScope(Sess s, string scope, string v, bool active = true)
        {
            v = T(v); var codes = Regex.Split(v, @"[,،\s]+").Where(x => x != "").ToHashSet();
            if (v == "" && scope is not ("all" or "search")) throw new FinError("اكتب القيمة (المصنع / القسم / الكود) — من غيرها كان هيتطبّق على كل الموظفين"); return Emps(s).Where(e => (!active || e.S("status") == "active") && (v == "" || scope switch { "factory" => v == "all" || e.S("factory") == v, "dept" => e.S("form_emp") == v, "sub" => e.S("sub_form_emp").Contains(v), "code" => e.S("code") == v, "codes" => codes.Contains(e.S("code")), "search" => Hit(e, v), _ => true })).ToList();
        }
        /// <summary>اللي التعديل الجماعي هيغيّرهم فعلًا. الحالة مابتلمسش الموقوف نهائي (ده واحد واحد).</summary>
        static List<Row> Targets(Sess s, string scope, string v, string field, string nv, bool active) => InScope(s, scope, v, active).Where(e => e.S(field) != T(nv) && !(field == "status" && e.S("status") == "suspended_final")).ToList();
        public static List<string> BulkTargets(string scope, string v, string field, string nv, bool active = true) { using var s = new Sess(); return Targets(s, scope, v, field, nv, active).Select(Nm).ToList(); }
        public static int BulkUpdate(string scope, string value, string field, string nv, bool active = true)
        {
            if (field is not ("factory" or "form_emp" or "sub_form_emp" or "shift" or "contract" or "status") || T(nv) == "") throw new FinError("اختار الحقل واكتب القيمة الجديدة"); if (scope != "all" && T(value) == "") throw new FinError("اكتب قيمة النطاق (المصنع/القسم/الكود)");
            using var s = new Sess(true); var l = Targets(s, scope, value, field, nv, active); foreach (var e in l) s.Exec($"UPDATE employees SET {field}=@v WHERE id=@i", ("v", T(nv)), ("i", e.L("id"))); s.Commit(); if (l.Count > 0) Audit("تعديل جماعي للموظفين", $"{scope}={value}", $"{field}={nv}", Session.Name); return l.Count;
        }

        // ------------------------------------------------------------------ المؤثرات
        const string FM = "id:i eid:i date:d effect shift late:i log_in out_time note";
        static List<Row> Logs(Sess s, DateOnly a, DateOnly b, string extra = "", params (string, object?)[] ps) => Rs(s, FM, "SELECT id,employee_id,date,effect,shift,late_minutes,log_in,out_time,note FROM employee_effects WHERE date>=@a AND date<=@b" + extra + " ORDER BY date,id", ps.Append(("a", a)).Append(("b", b)).ToArray());
        static Row Join(Row l, Row e, params string[] keys) { foreach (var k in keys) l[k] = e.TryGetValue(k, out var v) ? v : ""; return l; }
        static List<(Row L, Row E)> Pair(Sess s, List<Row> logs, string factory = "all") { var m = Emps(s).ToDictionary(e => e.L("id")); return logs.Where(l => m.TryGetValue(l.L("eid"), out var e) && Fac(e, factory)).Select(l => (l, m[l.L("eid")])).ToList(); }
        static Row? LogOf(Sess s, long eid, DateOnly d) => Logs(s, d, d, " AND employee_id=@e", ("e", eid)).FirstOrDefault();
        static void AddLog(Sess s, long eid, DateOnly d, string effect, string shift, long late, string user, string logIn = "") => s.Insert("employee_effects", ("employee_id", eid), ("date", d), ("effect", effect), ("shift", shift), ("late_minutes", late), ("log_in", logIn), ("out_time", ""), ("note", ""), ("extra", ""), ("created_by", user), ("created_at", DateTime.Now));
        /// <summary>الأيام اللي عليها مؤثر تاني في الفترة — عشان الشاشة تسأل قبل ما تبدّله.</summary>
        public static List<(DateOnly D, string E)> EffectsBetween(long eid, DateOnly a, DateOnly b) { using var s = new Sess(); return s.All("SELECT date,effect FROM employee_effects WHERE employee_id=@e AND date>=@a AND date<=@b ORDER BY date", r => (Date(r, 0) ?? default, r.Str(1)), ("e", eid), ("a", a), ("b", b)); }
        public static void SetEffect(long eid, DateOnly d, string effect, string shift = "", long late = 0, string user = "", bool force = false) { using var s = new Sess(true); SetFx(s, eid, d, effect, shift, late, user, force); s.Commit(); }
        static void SetFx(Sess s, long eid, DateOnly d, string effect, string shift, long late, string user, bool force)
        {
            if (!force && effect is ("يوم سنوي" or "نصف يوم سنوي" or "عارضة")) { var e = Emps(s, "id=@i", ("i", eid)).FirstOrDefault(); if (e != null && e.B("leave_blocked")) throw new FinError($"الموظف «{e.S("name")}» موقوف صرف إجازات (استنفد رصيده). لازم إعادة تفعيل من صحيفة الإجازات."); }
            var l = LogOf(s, eid, d); if (effect is "" or "لا تغيير") { if (l != null) { Trash.Deleted(s, "الشؤون الإدارية", "مؤثر", $"{NmOf(s, eid)} — {l.S("effect")} — {d:dd/MM/yyyy}", "employee_effects", l.L("id"), user); s.Exec("DELETE FROM employee_effects WHERE id=@i", ("i", l.L("id"))); } return; }
            if (shift == "") shift = l?.S("shift") is { Length: > 0 } o ? o : ShiftOn(s, eid, d); if (l == null) AddLog(s, eid, d, effect, shift, late, user); else s.Exec("UPDATE employee_effects SET effect=@e,shift=@s,late_minutes=@l,created_by=@u WHERE id=@i", ("e", effect), ("s", shift), ("l", late), ("u", user), ("i", l.L("id")));
        }
        public static List<Row> CycleRows(long eid, DateOnly a, DateOnly b)
        { using var s = new Sess(); var m = Logs(s, a, b, " AND employee_id=@e", ("e", eid)).GroupBy(x => x.Dt("date")!.Value).ToDictionary(g => g.Key, g => g.Last()); var o = new List<Row>(); for (var d = a; d <= b; d = d.AddDays(1)) { var l = m.GetValueOrDefault(d); o.Add(new Row { ["date"] = d, ["day"] = DayName(d), ["effect"] = l?.S("effect") ?? "", ["shift"] = l?.S("shift") ?? "", ["late"] = l?.L("late") ?? 0L, ["id"] = l?.L("id") ?? 0L }); } return o; }
        public static Row CycleCounts(long eid, int y, int m)
        {
            var (a, b) = Cycle(y, m); var r = CycleRows(eid, a, b); var bd = r.Where(x => x.S("effect") is not ("" or "حضور" or "لا تغيير")).GroupBy(x => x.S("effect")).Select(g => (g.Key, g.Count(), string.Join("، ", g.Select(x => x.S("date"))))).ToList();
            using var s = new Sess(); double ex = s.Num("SELECT COUNT(*) FROM card_swipes WHERE employee_id=@e AND kind=@k AND swipe_at>=@a AND swipe_at<@b", ("e", eid), ("k", "انصراف"), ("a", a.ToDateTime(TimeOnly.MinValue)), ("b", b.AddDays(1).ToDateTime(TimeOnly.MinValue)));
            return new Row { ["present"] = (long)r.Count(x => x.S("effect") == "حضور"), ["absent"] = (long)r.Count(x => x.S("effect") == "غياب"), ["late_days"] = (long)r.Count(x => x.L("late") > 0), ["late_min"] = r.Sum(x => x.L("late")), ["exits"] = (long)ex, ["bd"] = bd };
        }
        /// <summary>سنة واحدة من رصيد موظف: O = رصيد السنة نفسها، K = المرحّل من اللي قبلها، At/Ct = الإجمالي، Au/Cu = المستخدم (أيام مسجّلة + X مستخدم من بره البرنامج)، Row = ليها رصيد متسجّل، Year = آخر سنة نزل فيها رصيد.</summary>
        public readonly record struct Lv(double Oa, double Oc, double Ka, double Kc, double Au, double Cu, double Xa, double Xc, bool Carry, bool Row, int Year) { public double At => Oa + Ka; public double Ct => Oc + Kc; public double Al => At - Au; public double Cl => Ct - Cu; }
        /// <summary>رصيد الإجازات سنة ورا سنة من أول سنة مسجّلة لحد y — أي عدد سنين. الترحيل محسوب: باقي السنة اللي قبلها (لو مش سالب) فوق رصيد السنة. سنة منزلش ليها رصيد بتكمّل بالباقي زي ما هو.</summary>
        static Dictionary<long, SortedDictionary<int, Lv>> LeaveAll(Sess s, int y, long eid = 0)
        {
            string w = eid > 0 ? "employee_id=@e" : "employee_id>@e"; var own = new Dictionary<long, SortedDictionary<int, (double A, double C, bool K, double Xa, double Xc)>>(); SortedDictionary<int, (double A, double C, bool K, double Xa, double Xc)> Of(long i) { if (!own.TryGetValue(i, out var d)) own[i] = d = new(); return d; }
            foreach (var r in Rs(s, "i:i y:i a:n c:n k:b xa:n xc:n", $"SELECT employee_id,year,annual,casual,carry,used_a,used_c FROM leave_years WHERE {w}", ("e", eid))) Of(r.L("i"))[(int)r.L("y")] = (r.D("a"), r.D("c"), r.B("k"), r.D("xa"), r.D("xc"));
            foreach (var r in Rs(s, "i:i y:i a:n c:n", $"SELECT employee_id,year,annual_total,casual_total FROM employee_balances WHERE {w}", ("e", eid))) { int q = r.L("y") <= 2000 ? Today.Year : (int)r.L("y"); Of(r.L("i")).TryAdd(q, (r.D("a"), r.D("c"), false, 0, 0)); }
            var used = new Dictionary<long, SortedDictionary<int, (double A, double C)>>();
            foreach (var l in Rs(s, "eid:i date:d effect", $"SELECT employee_id,date,effect FROM employee_effects WHERE {w} AND date<=@z AND effect IN(@x1,@x2,@x3)", ("e", eid), ("z", new DateOnly(y, 12, 31)), ("x1", "يوم سنوي"), ("x2", "نصف يوم سنوي"), ("x3", "عارضة"))) { if (l.Dt("date") is not { } t) continue; long i = l.L("eid"); if (!used.TryGetValue(i, out var d)) used[i] = d = new(); var (a, c) = d.GetValueOrDefault(t.Year); d[t.Year] = (a + An(l.S("effect")), c + Ca(l.S("effect"))); }
            var o = new Dictionary<long, SortedDictionary<int, Lv>>();
            foreach (long i in own.Keys.Concat(used.Keys).Distinct())
            {
                var w1 = own.GetValueOrDefault(i); var u1 = used.GetValueOrDefault(i); int from = new[] { w1?.Keys.First() ?? y, u1?.Keys.First() ?? y }.Min(), last = 0; double pa = 0, pc = 0; var d = o[i] = new();
                for (int q = from; q <= y; q++)
                {
                    var (ua, uc) = u1?.GetValueOrDefault(q) ?? default; Lv v;
                    if (w1 != null && w1.TryGetValue(q, out var b)) { last = q; v = new(b.A, b.C, b.K ? Math.Max(0, pa) : 0, b.K ? Math.Max(0, pc) : 0, ua + b.Xa, uc + b.Xc, b.Xa, b.Xc, b.K, true, q); } else v = new(0, 0, last > 0 ? pa : 0, last > 0 ? pc : 0, ua, uc, 0, 0, last > 0, false, last);
                    d[q] = v; pa = v.Al; pc = v.Cl;
                }
            }
            return o;
        }
        static Dictionary<long, Lv> LeaveOf(Sess s, int y, long eid = 0) => LeaveAll(s, y, eid).Where(x => x.Value.ContainsKey(y)).ToDictionary(x => x.Key, x => x.Value[y]);
        public static Lv LeaveYear(long eid, int y) { using var s = new Sess(); return LeaveOf(s, y, eid).GetValueOrDefault(eid); }
        /// <summary>السنين اللي تتاح للاختيار: من السنة الجاية لحد 30 سنة ورا.</summary>
        public static List<string> Years(int next = 1) => Enumerable.Range(0, 31 + next).Select(i => (Today.Year + next - i).ToString()).ToList();
        public static Row EffectsSummary(long eid)
        { using var s = new Sess(); var lv = LeaveOf(s, Today.Year, eid).GetValueOrDefault(eid); double at = lv.At, ct = lv.Ct, au = lv.Au, cu = lv.Cu; var l = s.All("SELECT effect,late_minutes FROM employee_effects WHERE employee_id=@e", r => (E: r.Str(0), L: r.Lng(1)), ("e", eid)); return new Row { ["annual_total"] = at, ["casual_total"] = ct, ["annual_used"] = au, ["casual_used"] = cu, ["annual_left"] = at - au, ["casual_left"] = ct - cu, ["late_total"] = l.Sum(x => x.L) }; }
        public static void SetBalance(long eid, double? a, double? c, bool add = false, int year = 0, bool? carry = null, double? ua = null, double? uc = null) { using var s = new Sess(true); SetBal(s, eid, a, c, add, year, carry, ua, uc); s.Commit(); }
        /// <summary>رصيد سنة معيّنة (0 = الحالية). carry = رحّل باقي اللي قبلها فوقه. ua/uc = إجمالي المستخدم في السنة (بيتخصم منه المسجّل بالتاريخ والباقي بيتحفظ كمستخدم من بره البرنامج).</summary>
        static void SetBal(Sess s, long eid, double? a, double? c, bool add, int year = 0, bool? carry = null, double? ua = null, double? uc = null)
        {
            if (year <= 0) year = Today.Year; if (year < 1980 || year > Today.Year + 2) throw new FinError($"السنة {year} مش مظبوطة");
            var cur = Rs(s, "y:i a:n c:n", "SELECT year,annual_total,casual_total FROM employee_balances WHERE employee_id=@e", ("e", eid)).FirstOrDefault(); int cy = cur == null ? 0 : cur.L("y") <= 2000 ? Today.Year : (int)cur.L("y"); if (cur != null && Id(cy) == null) Ins(cy, cur.D("a"), cur.D("c"), false, 0, 0);
            var l = LeaveOf(s, year, eid).GetValueOrDefault(eid); double na = (add || a == null ? l.Oa : 0) + (a ?? 0), nc = (add || c == null ? l.Oc : 0) + (c ?? 0); bool k = carry ?? (l.Row ? l.Carry : add);
            double X(double? tot, double x, double all, string n) { if (tot == null) return x; double days = all - x; if (tot < days - 1e-9) throw new FinError($"مسجّل له {days:0.##} يوم {n} بالتاريخ في سنة {year} — المستخدم مينفعش يبقى أقل من كده"); return tot.Value - days; }
            double xa = X(ua, l.Xa, l.Au, "سنوي"), xc = X(uc, l.Xc, l.Cu, "عارضة"); if (Id(year) is { } id) s.Exec("UPDATE leave_years SET annual=@a,casual=@c,carry=@k,used_a=@x,used_c=@z,updated_at=@t WHERE id=@i", ("a", na), ("c", nc), ("k", k), ("x", xa), ("z", xc), ("t", DateTime.Now), ("i", id)); else Ins(year, na, nc, k, xa, xc);
            int top = Math.Max(year, cy); var v = LeaveOf(s, top, eid).GetValueOrDefault(eid); if (cur == null) s.Insert("employee_balances", ("employee_id", eid), ("annual_total", v.At), ("casual_total", v.Ct), ("year", (long)top), ("updated_at", DateTime.Now)); else s.Exec("UPDATE employee_balances SET annual_total=@a,casual_total=@c,year=@y,updated_at=@t WHERE employee_id=@e", ("a", v.At), ("c", v.Ct), ("y", (long)top), ("t", DateTime.Now), ("e", eid));
            object? Id(int y) => s.One("SELECT id FROM leave_years WHERE employee_id=@e AND year=@y", ("e", eid), ("y", (long)y)); void Ins(int y, double x1, double x2, bool x3, double x4, double x5) => s.Insert("leave_years", ("employee_id", eid), ("year", (long)y), ("annual", x1), ("casual", x2), ("carry", x3), ("used_a", x4), ("used_c", x5), ("updated_at", DateTime.Now));
        }

        // المؤثرات المخصصة (EffectTypesDialog)
        static readonly (string, string)[] Pal = { ("#0D9488", "#CCFBF1"), ("#CA8A04", "#FEF9C3"), ("#DB2777", "#FCE7F3"), ("#7C3AED", "#EDE9FE"), ("#EA580C", "#FFEDD5"), ("#0369A1", "#E0F2FE"), ("#65A30D", "#ECFCCB"), ("#C026D3", "#FAE8FF"), ("#B91C1C", "#FEE2E2"), ("#1D4ED8", "#DBEAFE"), ("#047857", "#D1FAE5"), ("#9A3412", "#FFEDD5") };
        public static List<Row> CustomEffects() { var o = new List<Row>(); try { string v = Setting("custom_effects"); if (v != "") foreach (var x in JsonDocument.Parse(v).RootElement.EnumerateArray()) { string G(string k) => x.TryGetProperty(k, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString()! : ""; if (G("label") != "" && !Effects.Contains(G("label"))) o.Add(new Row { ["label"] = G("label"), ["color"] = G("color"), ["bg"] = G("bg"), ["desc"] = G("desc") }); } } catch (JsonException) { } return o; }
        public static void SetCustomEffects(IEnumerable<(string Label, string Desc)> items)
        { var old = CustomEffects().ToDictionary(x => x.S("label")); int i = 0; var used = old.Values.Select(x => x.S("color")).ToHashSet(); var o = new List<object>(); foreach (var (l0, d) in items) { string l = T(l0); if (l == "" || Effects.Contains(l)) continue; string c, b; if (old.TryGetValue(l, out var p) && p.S("color") != "") { c = p.S("color"); b = p.S("bg"); } else { while (i < Pal.Length && used.Contains(Pal[i].Item1)) i++; (c, b) = Pal[i % Pal.Length]; i++; used.Add(c); } o.Add(new { label = l, color = c, bg = b, desc = T(d) }); } SetSetting("custom_effects", JsonSerializer.Serialize(o, Ju)); }
        public static string[] EffectsAll(bool none = true) => Effects.Where(e => e != "لا تغيير").Concat(CustomEffects().Select(c => c.S("label"))).Concat(none ? new[] { "لا تغيير" } : Array.Empty<string>()).ToArray();

        static Dictionary<string, long> Cnt(IEnumerable<Row> l) => l.GroupBy(x => x.S("effect")).ToDictionary(g => g.Key, g => (long)g.Count());
        public static List<Row> Matrix(int y, int m, string factory)
        { var (a, b) = Cycle(y, m); using var s = new Sess(); return Pair(s, Logs(s, a, b), factory).GroupBy(p => p.E.L("id")).Select(g => { var e = g.First().E; return new Row { ["id"] = e["id"], ["code"] = e["code"], ["name"] = e["name"], ["dept"] = e.S("sub_form_emp") != "" ? e["sub_form_emp"] : e["form_emp"], ["counts"] = Cnt(g.Select(x => x.L)), ["late"] = g.Sum(x => x.L.L("late")) }; }).OrderBy(r => r.S("code"), StringComparer.Ordinal).ToList(); }
        public static long C(Row r, string k) => r["counts"] is Dictionary<string, long> d ? d.GetValueOrDefault(k) : 0;
        public static List<Row> DeptSummary(int y, int m, string factory)
        { var (a, b) = Cycle(y, m); using var s = new Sess(); return Pair(s, Logs(s, a, b), factory).GroupBy(p => p.E.S("form_emp") is "" ? "—" : p.E.S("form_emp")).Select(g => new Row { ["dept"] = g.Key, ["counts"] = Cnt(g.Select(x => x.L)), ["late"] = g.Sum(x => x.L.L("late")), ["total"] = (long)g.Count() }).OrderByDescending(r => r.L("total")).ToList(); }
        public static Row Stats(int y, int m, string factory) { var (a, b) = Cycle(y, m); using var s = new Sess(); var p = Pair(s, Logs(s, a, b), factory); return new Row { ["counts"] = Cnt(p.Select(x => x.L)), ["employees"] = (long)p.Select(x => x.E.L("id")).Distinct().Count(), ["late_total"] = p.Sum(x => x.L.L("late")), ["late_emps"] = (long)p.Count(x => x.L.L("late") > 0), ["total"] = (long)p.Count }; }
        public static List<Row> Absence(int y, int m, int min, string factory)
        {
            var (a, b) = Cycle(y, m); using var s = new Sess(); return Pair(s, Logs(s, a, b, " AND effect=@x", ("x", "غياب")), factory).GroupBy(p => p.E.L("id")).Select(g => { var e = g.First().E; return new Row { ["id"] = e["id"], ["code"] = e["code"], ["name"] = e["name"], ["dept"] = e["form_emp"], ["factory"] = e["factory"], ["mobile"] = e["mobile"], ["absences"] = (long)g.Count(), ["over"] = g.Count() > min, ["days_text"] = string.Join("، ", g.OrderBy(x => x.L.Dt("date")).Select(x => x.L.S("date"))) }; }).OrderByDescending(r => r.L("absences")).ToList();
        }
        public static List<Row> AbsenceList(DateOnly a, DateOnly b, string factory) { using var s = new Sess(); return Pair(s, Logs(s, a, b, " AND effect=@x", ("x", "غياب")), factory).Select(p => { p.L["dept"] = p.E.S("sub_form_emp") != "" ? p.E["sub_form_emp"] : p.E["form_emp"]; return Join(p.L, p.E, "code", "name"); }).OrderByDescending(r => r.Dt("date")).ToList(); }
        public static List<Row> PreviewBulk(DateOnly d, string scope, string v, bool onlyEmpty) { using var s = new Sess(); return PrevBulk(s, d, scope, v, onlyEmpty); }
        static List<Row> PrevBulk(Sess s, DateOnly d, string scope, string v, bool onlyEmpty) { var h = Logs(s, d, d).GroupBy(l => l.L("eid")).ToDictionary(g => g.Key, g => g.Last().S("effect")); return InScope(s, scope, v).Where(e => !(onlyEmpty && h.GetValueOrDefault(e.L("id"), "") != "")).Select(e => new Row { ["id"] = e["id"], ["code"] = e["code"], ["name"] = e["name"], ["dept"] = e["form_emp"], ["factory"] = e["factory"], ["current"] = h.GetValueOrDefault(e.L("id"), "") is "" ? "— لا حركة —" : h[e.L("id")] }).ToList(); }
        public static int BulkEffect(DateOnly d, string effect, string scope, string v, bool onlyEmpty, string user)
        {
            if (scope != "all" && T(v) == "") throw new FinError("حدّد قيمة النطاق"); using var s = new Sess(true); int n = 0; foreach (var r in PrevBulk(s, d, scope, v, onlyEmpty)) { var l = LogOf(s, r.L("id"), d); if (l == null) AddLog(s, r.L("id"), d, effect, ShiftOn(s, r.L("id"), d) is { Length: > 0 } sh ? sh : S1, 0, user); else if (onlyEmpty) continue; else s.Exec("UPDATE employee_effects SET effect=@e,created_by=@u WHERE id=@i", ("e", effect), ("u", user), ("i", l.L("id"))); n++; }
            s.Commit(); Audit("تحريك جماعي", $"{effect} — {scope}:{(v == "" ? "الكل" : v)}", $"{d:dd/MM/yyyy} — {n} موظف", user); return n;
        }

        // ------------------------------------------------------------------ مواعيد البوابة والتأخير
        public static readonly (string Key, string Label)[] GateF = { ("entry_open", "الحضور يفتح من"), ("entry_close", "الحضور يقفل عند"), ("late_from", "يبدأ احتساب التأخير من"), ("exit_open", "الانصراف يفتح من"), ("exit_close", "الانصراف يقفل عند") };
        static readonly Dictionary<string, Dictionary<string, string>> GateDef = new() { [S1] = new() { ["entry_open"] = "07:00", ["late_from"] = "08:15", ["entry_close"] = "09:00", ["exit_open"] = "14:05", ["exit_close"] = "16:00" }, [S2] = new() { ["entry_open"] = "14:30", ["late_from"] = "15:30", ["entry_close"] = "16:00", ["exit_open"] = "22:10", ["exit_close"] = "23:00" }, [S3] = new() { ["entry_open"] = "22:00", ["late_from"] = "23:10", ["entry_close"] = "23:10", ["exit_open"] = "07:45", ["exit_close"] = "09:09" } };
        public static Dictionary<string, Dictionary<string, string>> Gate() { int i = 0; return Shifts.ToDictionary(sh => sh, sh => { i++; int k = i; return GateDef[sh].ToDictionary(x => x.Key, x => Setting($"gate_{k}_{x.Key}") is { Length: > 0 } v ? v : x.Value); }); }
        /// <summary>مراجعة المواعيد كلها قبل الحفظ.</summary>
        public static void CheckGate(Dictionary<string, Dictionary<string, string>> g)
        {
            foreach (var (k, r) in g) { int o = Min(r["entry_open"]), c = Min(r["entry_close"]), l = Min(r["late_from"]), xo = Min(r["exit_open"]), xc = Min(r["exit_close"]); int W(int a, int b) => (b - a + 1440) % 1440; if (o == c || xo == xc) throw new FinError($"{k}: يفتح ويقفل في نفس الوقت"); if (W(o, l) > W(o, c)) throw new FinError($"{k}: «بدء التأخير» لازم يبقى جوه نافذة الحضور"); if (W(o, c) > 720 || W(xo, xc) > 720) throw new FinError($"{k}: النافذة أطول من 12 ساعة — راجع صباحًا/مساءً"); }
        }
        public static void SetGate(string shift, string field, string v) => SetSetting($"gate_{Array.IndexOf(Shifts, shift) + 1}_{field}", Hm(v));
        public static int Grace() => int.TryParse(Setting("late_grace_min"), out int n) ? n : 15; public static void SetGrace(int n) => SetSetting("late_grace_min", n.ToString());
        /// <summary>7:00 AM / 7:00 م / 14:05 → HH:mm.</summary>
        public static string Hm(string t, bool req = true)
        { var x = Regex.Match(T(t).ToUpperInvariant(), @"^(\d{1,2}):(\d{2})\s*(AM|PM|ص|م)?$"); if (!x.Success) { if (!req && T(t) == "") return ""; throw new FinError($"الوقت «{t}» مش مظبوط — اكتبه زي 07:00"); } int h = int.Parse(x.Groups[1].Value), m = int.Parse(x.Groups[2].Value); string a = x.Groups[3].Value; if (a is "PM" or "م" && h < 12) h += 12; if (a is "AM" or "ص" && h == 12) h = 0; if (h > 23 || m > 59) throw new FinError($"الوقت «{t}» مش مظبوط"); return $"{h:00}:{m:00}"; }
        static int Min(string hm) { var p = hm.Split(':'); return p.Length >= 2 && int.TryParse(p[0], out int h) && int.TryParse(p[1], out int m) ? h * 60 + m : 0; }
        public static int LateFor(string shift, string logIn, Dictionary<string, Dictionary<string, string>>? g = null)
        { if (logIn == "" || !logIn.Contains(':')) return 0; g ??= Gate(); string sh = g.ContainsKey(shift) ? shift : S1; int i = Min(logIn), t = Min(g[sh]["late_from"]); if (sh == S3 && i < 360 && t > 720) i += 1440; return Math.Max(0, i - t); }
        public static int ComputeLateness(int y, int m)
        {
            var (a, b) = Cycle(y, m); var g = Gate(); using var s = new Sess(true); var ex = s.All("SELECT employee_id,date FROM employee_exits WHERE date>=@a AND date<=@b", r => (r.Lng(0), Date(r, 1)), ("a", a), ("b", b)).ToHashSet(); int n = 0;
            foreach (var l in Logs(s, a, b, " AND effect=@x AND log_in<>''", ("x", "حضور"))) { bool ig = ex.Contains((l.L("eid"), l.Dt("date"))); s.Exec("UPDATE employee_effects SET late_minutes=@l WHERE id=@i", ("l", (long)(ig ? 0 : LateFor(l.S("shift"), l.S("log_in"), g))), ("i", l.L("id"))); if (!ig) n++; } s.Commit(); Audit("احتساب تأخير", $"دورة {m}/{y}", $"{n} بصمة", Session.Name); return n;
        }
        public static int ResetLateness(int y, int m, string factory = "all")
        { var (a, b) = Cycle(y, m); int n; using (var s = new Sess(true)) { var l = Pair(s, Logs(s, a, b, " AND late_minutes>0"), factory); n = l.Count; foreach (var p in l) s.Exec("UPDATE employee_effects SET late_minutes=0 WHERE id=@i", ("i", p.L.L("id"))); s.Commit(); } Audit("تصفير تأخيرات", $"دورة {m}/{y}", $"{n} سجل{(factory is "" or "all" or AllF ? "" : " — " + factory)}", Session.Name); return n; }
        public static List<Row> Delays(int y, int m, string factory, string q) { var (a, b) = Cycle(y, m); using var s = new Sess(); return Pair(s, Logs(s, a, b, " AND late_minutes>0"), factory).Where(p => Hit(p.E, q)).Select(p => { p.L["dept"] = p.E["form_emp"]; return Join(p.L, p.E, "code", "name"); }).OrderByDescending(r => r.Dt("date")).ToList(); }
        public static Row LateStats(int y, int m, string factory)
        { var (a, b) = Cycle(y, m); using var s = new Sess(); var p = Pair(s, Logs(s, a, b), factory); long all = p.Select(x => x.E.L("id")).Distinct().Count(); var t = p.Where(x => x.L.L("late") > 0).GroupBy(x => x.E.L("id")).ToList(); long N(Func<int, bool> f) => t.Count(g => f(g.Count())); return new Row { ["total"] = all, ["late"] = (long)t.Count, ["clean"] = all - t.Count, ["b1"] = N(c => c == 1), ["b2"] = N(c => c == 2), ["b3"] = N(c => c == 3), ["b4"] = N(c => c >= 4), ["min"] = t.Sum(g => g.Sum(x => x.L.L("late"))), ["in15"] = N(c => c <= 5) }; }
        public static void SetDelay(long eid, DateOnly d, int minutes, string user) { if (minutes is < 0 or > 600) throw new FinError("الدقايق من 0 لـ 600"); using var s = new Sess(true); var l = LogOf(s, eid, d); if (l == null) AddLog(s, eid, d, "حضور", "", minutes, user); else s.Exec("UPDATE employee_effects SET late_minutes=@m,created_by=@u WHERE id=@i", ("m", (long)minutes), ("u", user), ("i", l.L("id"))); s.Commit(); }

        public static List<Row> GateAttendance(DateOnly d, string shift, string factory)
        {
            var g = Gate(); using var s = new Sess(); return Pair(s, Logs(s, d, d, " AND effect=@x", ("x", "حضور")), factory).Where(p => shift is "" or "all" || p.L.S("shift") == shift).Select(p =>
            {
                string sh = p.L.S("shift") != "" ? p.L.S("shift") : p.E.S("shift") != "" ? p.E.S("shift") : S1, li = p.L.S("log_in"); int tier = 0; if (li != "" && g.TryGetValue(sh, out var r)) { int m = LateFor(sh, li, g); if (m > 0) tier = m > 15 ? 2 : 1; }
                return new Row { ["id"] = p.E["id"], ["code"] = p.E["code"], ["name"] = p.E["name"], ["sub"] = p.E["sub_form_emp"], ["dept"] = p.E["form_emp"], ["factory"] = p.E["factory"], ["shift"] = sh, ["tier"] = (long)tier, ["status"] = tier == 0 ? "بدون تأخير" : $"تأخير رقم {tier}", ["log_in"] = li, ["out_time"] = p.L["out_time"] };
            }).OrderBy(r => r.S("dept"), StringComparer.Ordinal).ThenBy(r => r.S("code"), StringComparer.Ordinal).ToList();
        }
        public static List<Row> GateByDept(List<Row> rows) => rows.GroupBy(r => r.S("sub") != "" ? r.S("sub") : r.S("dept") != "" ? r.S("dept") : "—").Select(g => new Row { ["dept"] = g.Key, ["present"] = (long)g.Count(), ["late1"] = (long)g.Count(x => x.L("tier") == 1), ["late2"] = (long)g.Count(x => x.L("tier") == 2) }).OrderByDescending(r => r.L("present")).ToList();

        // ------------------------------------------------------------------ الحضور والكروت والمحطات
        public static (bool Ok, string Msg) GateOpen(string shift, string now)
        { if (!Gate().TryGetValue(shift, out var g)) return (true, ""); int n = Min(now); bool In(string a, string b) { int l = Min(g[a]), h = Min(g[b]); return l <= h ? l <= n && n <= h : n >= l || n <= h; } return In("entry_open", "entry_close") ? (true, "نافذة الحضور") : In("exit_open", "exit_close") ? (true, "نافذة الانصراف") : (false, $"البوابة مغلقة حاليًا خارج مواعيد {shift} (حضور {g["entry_open"]}–{g["entry_close"]})"); }
        static Row? ByCard(Sess s, string c) => c == "" ? null : Emps(s, "card_code=@c", ("c", c)).FirstOrDefault(); public static Row? EmpByCard(string c) { using var s = new Sess(); return ByCard(s, T(c)); }
        /// <summary>وردية الموظف في اليوم ده: من جدول الورديات اليومي، ولو مفيش يبقى ورديته الثابتة.</summary>
        static string ShiftOn(Sess s, long eid, DateOnly d, string def = "") { string x = s.One("SELECT shift FROM employee_shift_days WHERE employee_id=@e AND date=@d", ("e", eid), ("d", d)) as string ?? ""; return Shifts.Contains(x) ? x : def != "" ? def : s.One("SELECT shift FROM employees WHERE id=@e", ("e", eid)) as string ?? ""; }
        static bool Night(Dictionary<string, Dictionary<string, string>> g, string sh) => g.TryGetValue(sh, out var r) && Min(r["exit_close"]) < Min(r["entry_open"]);
        /// <summary>(النوع، يوم الشغل، الوردية) للضربة: خروج الصبح بتاع وردية إمبارح الليلية، وجوه نافذة الانصراف = انصراف حتى لو ناسي الحضور.</summary>
        static (string Kind, DateOnly Day, string Shift) Plan(Sess s, Row e, DateTime now)
        {
            long id = e.L("id"); var g = Gate(); var day = DateOnly.FromDateTime(now); var y = day.AddDays(-1); int m = now.Hour * 60 + now.Minute; string sh = ShiftOn(s, id, day, e.S("shift")), ys = ShiftOn(s, id, y, e.S("shift"));
            if (Night(g, ys) && m < Min(g[ys]["entry_open"])) { var p = LogOf(s, id, y); if (Night(g, sh) || p != null && p.S("effect") == "حضور" && p.S("log_in") != "" && p.S("out_time") == "") (day, sh) = (y, ys); }
            if (g.TryGetValue(sh, out var r)) { bool In(string a, string b) { int l = Min(r[a]), h = Min(r[b]); return l <= h ? l <= m && m <= h : m >= l || m <= h; } if (In("entry_open", "entry_close")) return ("حضور", day, sh); if (In("exit_open", "exit_close")) return ("انصراف", day, sh); }
            var x = LogOf(s, id, day); return (x != null && x.S("effect") == "حضور" && x.S("log_in") != "" ? "انصراف" : "حضور", day, sh);
        }
        public static string ShiftNow(Row e) { using var s = new Sess(); return Plan(s, e, DateTime.Now).Shift is { Length: > 0 } x ? x : S1; }
        /// <summary>ضربة كارت: بتسجّل الحضور (مع التأخير) أو وقت الانصراف على يوم الشغل بتاعها. kind فاضي = تلقائي. clash = اليوم متسجّل عليه غياب/إجازة.</summary>
        public static Row? Swipe(string card, string station, string kind = "", DateTime? at = null)
        {
            using var s = new Sess(true); card = T(card); var e = ByCard(s, card); DateTime now = at ?? DateTime.Now; if (e != null && e.S("status") is not ("" or "active")) throw new FinError($"{e.S("name")} ({e.S("code")}) {StLabel.GetValueOrDefault(e.S("status"), "موقوف")} — راجع شؤون العاملين");
            var (auto, day, sh) = e == null ? ("حضور", DateOnly.FromDateTime(now), "") : Plan(s, e, now); if (kind == "") kind = auto;
            s.Insert("card_swipes", ("card_code", card), ("employee_id", e?["id"]), ("station", station), ("shift", sh), ("kind", kind), ("swipe_at", now)); bool already = false; string hm = now.ToString("HH:mm"), clash = "";
            if (e != null)
            {
                var l = LogOf(s, e.L("id"), day); if (kind == "حضور") { if (l == null) AddLog(s, e.L("id"), day, "حضور", sh, LateFor(sh, hm), "", hm); else if (l.S("effect") != "حضور") clash = l.S("effect"); else if (l.S("log_in") == "") s.Exec("UPDATE employee_effects SET log_in=@t WHERE id=@i", ("t", hm), ("i", l.L("id"))); else already = true; }
                else if (l != null && l.S("effect") == "حضور") s.Exec("UPDATE employee_effects SET out_time=@t WHERE id=@i", ("t", hm), ("i", l.L("id")));
            }
            s.Commit(); if (e == null) return null; e["already"] = already; e["kind"] = kind; e["clash"] = clash; e["day"] = day; return e;
        }
        public static List<Row> RecentSwipes(int n = 60) { using var s = new Sess(); return Rs(s, "id:i card name code station kind at:t", "SELECT w.id,w.card_code,COALESCE(e.name,'— غير معروف —'),COALESCE(e.code,''),w.station,w.kind,w.swipe_at FROM card_swipes w LEFT JOIN employees e ON e.id=w.employee_id ORDER BY w.swipe_at DESC" + Top(n)); }
        public static List<Row> Stations() { using var s = new Sess(); return Rs(s, "id:i code name factory active:b", "SELECT id,code,name,factory,active FROM stations ORDER BY code"); }
        public static void SaveStation(string code, string name, string factory, long id = 0) { if (T(code) == "" || T(name) == "") throw new FinError("اكتب كود واسم المحطة"); using var s = new Sess(true); if (id == 0) id = Convert.ToInt64(s.One("SELECT id FROM stations WHERE code=@c", ("c", T(code))) ?? 0L); if (id == 0) s.Insert("stations", ("code", T(code)), ("name", T(name)), ("factory", T(factory)), ("active", true)); else s.Exec("UPDATE stations SET code=@c,name=@n,factory=@f WHERE id=@i", ("c", T(code)), ("n", T(name)), ("f", T(factory)), ("i", id)); s.Commit(); }
        public static string GenCard() => Random.Shared.NextInt64(0, 10_000_000_000).ToString("D10");
        public static void SetCard(long eid, string card)
        { card = T(card); using (var s = new Sess(true)) { if (card != "" && Emps(s, "card_code=@c AND id<>@i", ("c", card), ("i", eid)).FirstOrDefault() is { } x) throw new FinError($"كود الكارت ده متسجّل للموظف {x.S("name")} ({x.S("code")})"); s.Exec("UPDATE employees SET card_code=@c WHERE id=@i", ("c", card), ("i", eid)); card = NmOf(s, eid) + "|" + card; s.Commit(); } var p = card.Split('|'); Audit("تسجيل كارت", p[0], p[1], Session.Name); }
        public static List<Row> MissingCards(string q = "", bool active = true) { using var s = new Sess(); return Emps(s).Where(e => e.S("card_code") == "" && (!active || e.S("status") == "active") && Hit(e, q)).ToList(); }
        public static List<Row> CardMiss(DateOnly a, DateOnly b, string factory)
        {
            using var s = new Sess(); var g = Gate(); int now = DateTime.Now.Hour * 60 + DateTime.Now.Minute; DateOnly WorkDay(DateTime t, string sh) => Night(g, sh) && t.Hour * 60 + t.Minute < Min(g[sh]["entry_open"]) ? DateOnly.FromDateTime(t).AddDays(-1) : DateOnly.FromDateTime(t);
            var sw = s.All("SELECT employee_id,swipe_at,kind,shift FROM card_swipes WHERE swipe_at>=@a AND swipe_at<@b AND employee_id IS NOT NULL", r => (r.Lng(0), WorkDay(Stamp(r, 1)!.Value, r.Str(3)), r.Str(2)), ("a", a.ToDateTime(TimeOnly.MinValue)), ("b", b.AddDays(2).ToDateTime(TimeOnly.MinValue))).ToHashSet();
            bool Open(Row l) => l.Dt("date") is var d && (d >= Today || d == Today.AddDays(-1) && Night(g, l.S("shift")) && now <= Min(g[l.S("shift")]["exit_close"]));      // الليلية لسه ماخرجتش
            return Pair(s, Logs(s, a, b, " AND effect=@x", ("x", "حضور")), factory).Where(p => !Open(p.L)).Select(p => { var d = p.L.Dt("date")!.Value; bool me = !sw.Contains((p.E.L("id"), d, "حضور")), mx = !sw.Contains((p.E.L("id"), d, "انصراف")); return new Row { ["id"] = p.L["id"], ["code"] = p.E["code"], ["name"] = p.E["name"], ["factory"] = p.E.S("factory") == "" ? "—" : p.E["factory"], ["dept"] = p.E["form_emp"], ["date"] = d, ["me"] = me, ["mx"] = mx, ["penalty"] = .25 * ((me ? 1 : 0) + (mx ? 1 : 0)) }; }).Where(r => r.D("penalty") > 0).OrderBy(r => r.S("factory"), StringComparer.Ordinal).ThenBy(r => r.S("code"), StringComparer.Ordinal).ThenBy(r => r.Dt("date")).ToList();
        }
        public static List<Row> CardMissSum(List<Row> rows) => rows.GroupBy(r => r.S("code")).Select(g => { var r = g.First(); return new Row { ["code"] = r["code"], ["name"] = r["name"], ["factory"] = r["factory"], ["dept"] = r["dept"], ["days_entry"] = (long)g.Count(x => x.B("me")), ["days_exit"] = (long)g.Count(x => x.B("mx")), ["penalty_days"] = R(g.Sum(x => x.D("penalty"))) }; }).ToList();
        public static List<Row> Present(DateOnly d, string q = "", string factory = "all", bool live = false)
        { using var s = new Sess(); var lg = Logs(s, d, d, " AND effect=@x", ("x", "حضور")); if (live) { var g = Gate(); int now = DateTime.Now.Hour * 60 + DateTime.Now.Minute; lg.AddRange(Logs(s, d.AddDays(-1), d.AddDays(-1), " AND effect=@x AND log_in<>'' AND out_time=''", ("x", "حضور")).Where(l => Night(g, l.S("shift")) && now < Min(g[l.S("shift")]["entry_open"]))); }
          return Pair(s, lg, factory).Where(p => Hit(p.E, q)).Select(p => { p.L["dept"] = p.E.S("sub_form_emp") != "" ? p.E["sub_form_emp"] : p.E["form_emp"]; p.L["state"] = p.L.S("out_time") != "" ? "خرج" : "بالداخل"; Join(p.L, p.E, "code", "name", "factory"); if (p.L.S("factory") == "") p.L["factory"] = "—"; return p.L; }).OrderBy(r => r.S("factory"), StringComparer.Ordinal).ThenBy(r => r.S("code"), StringComparer.Ordinal).ToList(); }
        public static void Checkout(IEnumerable<long> ids, string t) { t = t == "" ? "" : Hm(t); var a = new List<string>(); using (var s = new Sess(true)) { foreach (long i in ids) { long e = Convert.ToInt64(s.One("SELECT employee_id FROM employee_effects WHERE id=@i", ("i", i)) ?? 0L); s.Exec("UPDATE employee_effects SET out_time=@t WHERE id=@i", ("t", t), ("i", i)); a.Add(NmOf(s, e)); } s.Commit(); } foreach (var x in a) Audit("تسجيل خروج", x, t, Session.Name); }

        // ------------------------------------------------------------------ إذن الخروج / التقرير الشامل
        public static List<Row> Exits(DateOnly? d = null) { using var s = new Sess(); return Rs(s, "id:i eid:i code name dept date:d reason kind out back", "SELECT x.id,x.employee_id,e.code,e.name,e.sub_form_emp,x.date,x.reason,x.kind,x.out_time,x.back_time FROM employee_exits x JOIN employees e ON e.id=x.employee_id" + (d == null ? "" : " WHERE x.date=@d") + " ORDER BY x.created_at DESC,x.id DESC" + Top(500), ("d", d)); }
        /// <summary>العودة بعد الخروج: قبله بالساعة مقبولة بس لو عدّت نص الليل (لحد 12 ساعة).</summary>
        static void BackOk(string o, string b) { if (o != "" && b != "" && (Min(b) - Min(o) + 1440) % 1440 > 720) throw new FinError($"وقت العودة {b} قبل وقت الخروج {o} — راجع الوقت"); }
        public static void SaveExit(long eid, string reason, string o, string b, string kind, DateOnly d, string user) { if (T(o) == "") throw new FinError("اكتب وقت الخروج"); o = Hm(o); b = Hm(b, false); BackOk(o, b); using var s = new Sess(true); if (s.One("SELECT id FROM employee_exits WHERE employee_id=@e AND date=@d AND (back_time='' OR back_time IS NULL)", ("e", eid), ("d", d)) != null) throw new FinError("الموظف ده متسجّل له خروج النهارده ولسه مرجعش — سجّل العودة الأول"); s.Insert("employee_exits", ("extra", ""), ("employee_id", eid), ("date", d), ("reason", T(reason)), ("out_time", o), ("back_time", b), ("kind", kind), ("by_user", user), ("created_at", DateTime.Now)); s.Commit(); }
        public static void MarkReturn(long id, string t) { t = Hm(t); using var s = new Sess(true); BackOk(s.One("SELECT out_time FROM employee_exits WHERE id=@i", ("i", id)) as string ?? "", t); s.Exec("UPDATE employee_exits SET back_time=@t WHERE id=@i", ("t", t), ("i", id)); s.Commit(); }
        public static (List<Row> Rows, List<Row> Groups, Row K) Comprehensive(DateOnly d, string factory, string kind, string dept)
        {
            using var s = new Sess(); bool In(Row e) => (factory is "" or "all" or AllF || e.S("factory") == factory) && (dept is "" or "all" || e.S("form_emp") == dept); var all = Emps(s, "1=1").Where(In).ToList(); var ids = all.Select(e => e.L("id")).ToHashSet(); long force = all.LongCount(e => e.S("status") == "active");
            var ex = s.All("SELECT employee_id,reason,kind FROM employee_exits WHERE date=@d ORDER BY id", r => (r.Lng(0), r.Str(1) != "" ? r.Str(1) : r.Str(2)), ("d", d)).Where(x => ids.Contains(x.Item1)).GroupBy(x => x.Item1).ToDictionary(g => g.Key, g => g.Last().Item2);
            var rows = Pair(s, Logs(s, d, d), factory).Where(p => (dept is "" or "all" || p.E.S("form_emp") == dept) && (kind is "" or "all" || p.L.S("effect") == kind)).Select(p => { p.L["dept"] = p.E["form_emp"]; p.L["sub"] = p.E["sub_form_emp"]; p.L["emp"] = p.E.L("id"); p.L["mission"] = ex.GetValueOrDefault(p.E.L("id"), "") is { Length: > 0 } m ? m : p.L.S("effect") == "مأمورية" ? "مأمورية" : ""; return Join(p.L, p.E, "code", "name", "factory"); }).OrderBy(r => r.S("code"), StringComparer.Ordinal).ToList();
            long N(params string[] k) => rows.Count(r => k.Contains(r.S("effect"))); var g = rows.GroupBy(r => r.S("dept") == "" ? "—" : r.S("dept")).OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => new Row { ["dept"] = x.Key, ["counts"] = Cnt(x), ["late"] = x.Sum(y => y.L("late")), ["total"] = (long)x.Count() }).ToList();
            return (rows, g, new Row { ["total"] = force, ["none"] = kind is "" or "all" ? Math.Max(0, force - rows.Select(r => r.L("emp")).Distinct().LongCount()) : 0L, ["present"] = N("حضور"), ["absent"] = N("غياب"), ["missions"] = rows.Where(r => r.S("effect") == "مأمورية").Select(r => r.L("emp")).Union(ex.Keys).LongCount(), ["leaves"] = N("يوم سنوي", "نصف يوم سنوي", "عارضة", "مرضى"), ["rests"] = N("راحة", "بدل راحة") });
        }

        // ------------------------------------------------------------------ الورديات
        const string DM = "id:i eid:i code name dept sub factory date:d shift modified_by modified_at:t"; const string DS = "SELECT d.id,d.employee_id,e.code,e.name,e.form_emp,e.sub_form_emp,e.factory,d.date,d.shift,d.modified_by,d.modified_at FROM employee_shift_days d JOIN employees e ON e.id=d.employee_id";
        static W ShiftW(DateOnly a, DateOnly b, string shift, string factory, string sub = "", string q = "") { var w = new W().From("d.date", a).To("d.date", b); if (shift is not ("" or "all")) w.And("d.shift=@s", ("s", shift)); if (factory is not ("" or "all" or AllF)) w.And("e.factory=@f", ("f", factory)); if (sub != "") w.And("e.sub_form_emp LIKE @b", ("b", $"%{sub}%")); return w.Like(q, "e.name", "e.code"); }
        public static List<Row> ShiftDays(DateOnly a, DateOnly b, string factory, string shift, string q, int top = 5000) { var w = ShiftW(a, b, shift, factory, "", q); using var s = new Sess(); var l = Rs(s, DM, DS + w.Sql + " ORDER BY d.date DESC,e.code" + Top(top), w.Ps); foreach (var r in l) r["day"] = DayName(r.Dt("date")!.Value); return l; }
        public static void UpdateShift(long id, string shift, string user) { using var s = new Sess(true); s.Exec("UPDATE employee_shift_days SET shift=@s,modified_by=@u,modified_at=@t WHERE id=@i", ("s", shift), ("u", user), ("t", DateTime.Now), ("i", id)); s.Commit(); }
        public static int ScopeCount(string scope, string v) { using var s = new Sess(); return scope == "codes" ? FindMany(v).Count : InScope(s, scope, v).Count; }
        public static (int N, int Emps) AssignShift(string scope, string v, DateOnly a, DateOnly b, string shift, string user)
        {
            if (b < a) (a, b) = (b, a); if (b.DayNumber - a.DayNumber > 366) throw new FinError("الفترة أكبر من سنة — راجع التواريخ"); if (scope != "all" && T(v) == "") throw new FinError("حدّد النطاق الأول"); using var s = new Sess(true); var ids = scope == "codes" ? FindMany(v) : InScope(s, scope, v).Select(e => e.L("id")).ToList(); if (ids.Count == 0) throw new FinError("مفيش موظفين في النطاق ده."); int n = 0;
            foreach (long e in ids) { for (var d = a; d <= b; d = d.AddDays(1)) { PutShift(s, e, d, shift, user, false); n++; } if (a <= Today && Today <= b) s.Exec("UPDATE employees SET shift=@s WHERE id=@i", ("s", shift), ("i", e)); } s.Commit(); Audit("تعيين وردية", shift, $"{ids.Count} موظف — من {a:dd/MM/yyyy} لـ {b:dd/MM/yyyy}", user); return (n, ids.Count);
        }
        static bool PutShift(Sess s, long eid, DateOnly d, string shift, string user, bool append)
        { var id = s.One("SELECT id FROM employee_shift_days WHERE employee_id=@e AND date=@d", ("e", eid), ("d", d)); if (id != null) { if (append) return false; s.Exec("UPDATE employee_shift_days SET shift=@s,modified_by=@u,modified_at=@t WHERE id=@i", ("s", shift), ("u", user), ("t", DateTime.Now), ("i", id)); } else s.Insert("employee_shift_days", ("employee_id", eid), ("date", d), ("shift", shift), ("modified_by", user), ("modified_at", DateTime.Now)); return true; }
        public static (long Total, long Month, string Latest) ShiftStats() { using var s = new Sess(); var a = new DateOnly(Today.Year, Today.Month, 1); return ((long)s.Num("SELECT COUNT(*) FROM employee_shift_days"), (long)s.Num("SELECT COUNT(*) FROM employee_shift_days WHERE date>=@a AND date<=@b", ("a", a), ("b", a.AddMonths(1).AddDays(-1))), s.All("SELECT MAX(date) FROM employee_shift_days", r => r.Str(0)).FirstOrDefault() is { Length: >= 10 } x ? x[..10] : "—"); }
        public static (List<Row> Rows, List<(string, long)> Counts, long Total) ShiftsMatching(DateOnly a, DateOnly b, string shift, string factory, string sub) { var w = ShiftW(a, b, shift, factory, sub); using var s = new Sess(); var c = s.All("SELECT d.shift,COUNT(*) FROM employee_shift_days d JOIN employees e ON e.id=d.employee_id" + w.Sql + " GROUP BY d.shift", r => (r.Str(0), r.Lng(1)), w.Ps); return (ShiftDays(a, b, factory, shift, "", 1000).Where(r => sub == "" || r.S("sub").Contains(sub)).ToList(), c, c.Sum(x => x.Item2)); }
        public static int DeleteShifts(DateOnly a, DateOnly b, string shift, string factory, string sub)
        { var w = ShiftW(a, b, shift, factory, sub); int n; using (var s = new Sess(true)) { var ids = s.All("SELECT d.id FROM employee_shift_days d JOIN employees e ON e.id=d.employee_id" + w.Sql, r => r.Lng(0), w.Ps); n = ids.Count; if (n > 0) { Trash.DeletedMany(s, "الشؤون الإدارية", "وردية موظف", $"{n} وردية موظف اتمسحوا مرة واحدة", "employee_shift_days", ids, Session.Name); foreach (long i in ids) s.Exec("DELETE FROM employee_shift_days WHERE id=@i", ("i", i)); } s.Commit(); } Audit("حذف ورديات", $"من {a:dd/MM/yyyy} إلى {b:dd/MM/yyyy}", $"{n} وردية — {(shift is "" or "all" ? "الكل" : shift)}", Session.Name); return n; }
        public static (List<Row> Rows, List<Row> Detail, long Nights, long Excluded, double Avg) ThirdShift(int y, int m, bool noFri, string factory, IEnumerable<DateOnly>? skip = null)
        {
            // أيام التكليف والعطلات: اليوم بيومين، فساعة التالتة الزيادة مابتتحسبش (قرار المستخدم 1-1-2027)
            var a = new DateOnly(y, m, 1); var off = PrDutyDays().Keys.Concat(skip ?? Array.Empty<DateOnly>()).ToHashSet(); using var s = new Sess(); long ex = 0; var l = Pair(s, Logs(s, a, a.AddMonths(1).AddDays(-1), " AND effect=@x AND shift=@s", ("x", "حضور"), ("s", S3)), factory).Where(p => { var dd = p.L.Dt("date")!.Value; bool f = noFri && dd.DayOfWeek == DayOfWeek.Friday || off.Contains(dd); if (f) ex++; return !f; }).OrderBy(p => p.E.S("code"), StringComparer.Ordinal).ThenBy(p => p.L.Dt("date")).ToList();
            var r = l.GroupBy(p => p.E.L("id")).Select(g => new Row { ["code"] = g.First().E["code"], ["name"] = g.First().E["name"], ["factory"] = g.First().E["factory"], ["first"] = g.First().L["date"], ["last"] = g.Last().L["date"], ["nights"] = (long)g.Count(), ["hours"] = (double)g.Count() }).OrderByDescending(x => x.L("nights")).ToList();
            var d = l.Select(p => new Row { ["code"] = p.E["code"], ["name"] = p.E["name"], ["factory"] = p.E["factory"], ["date"] = p.L["date"], ["day"] = DayName(p.L.Dt("date")!.Value) }).ToList(); return (r, d, l.Count, ex, r.Count > 0 ? R1((double)l.Count / r.Count) : 0);
        }
    }
}
