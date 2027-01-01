using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClosedXML.Excel;

namespace VeneziaErp.Data;

/// <summary>كشوف الصرف بره المرتب: الإضافي الشهري، التكليف، حافز الإنتاج، تميز 2/20/3 — من ملفات المستخدم (2027-01-01) بنفس معادلاتها.
/// الدورة واحدة: نسخة كاملة ← نسخة صرف ← بنك/شير البنك ← خزينة المصنع بكشف توقيع ← المحذوفين.</summary>
public static partial class Fin
{
    public static partial class Hd
    {
        public static readonly (string K, string Name)[] PrKinds = { ("ot", "الإضافي الشهري"), ("duty", "التكليف"), ("bonus", "الحافز الشهري"), ("calc", "حساب حافز الإنتاج"), ("t2", "تميز 2"), ("t20", "تميز يوم 20"), ("t3", "تميز 3") };
        public static string PrName(string kind) => PrKinds.First(x => x.K == kind).Name;
        /// <summary>أعمدة الحرمان من الحافز: المجموع كله (مش كل عمود لوحده) لو عدّى الحد يتحرم.</summary>
        public static readonly (string K, string L)[] PrDays = { ("d_abs", "أيام الغياب"), ("d_ann", "أيام السنوي"), ("d_nopay", "بدون أجر"), ("d_sick", "المرضى"), ("d_inj", "الإصابة"), ("d_clin", "العيادة") };
        const string PrLF = "id:i eid:i code name dept cat base:n days h1:n h2:n h3:n d_abs:n d_ann:n d_nopay:n d_sick:n d_inj:n d_clin:n amount:n tax_mode tax_val:n tax_f pay_method removed:b note";
        static readonly string PrLC = "id,employee_id," + string.Join(",", PrLF.Split(' ').Skip(2).Select(x => x.Split(':')[0]));

        // ------------------------------------------------------------------ الكشف ومعاملاته
        public static List<Row> PrRuns(string kind, int y, int? m = null) { using var s = new Sess(); return Rs(s, "id:i kind year:i month:i title params", "SELECT id,kind,year,month,title,params FROM pay_runs WHERE kind=@k AND year=@y" + (m == null ? "" : " AND month=@m") + " ORDER BY month,id", m == null ? new (string, object?)[] { ("k", kind), ("y", (long)y) } : new (string, object?)[] { ("k", kind), ("y", (long)y), ("m", (long)m) }); }
        public static Row PrRun(long id) { using var s = new Sess(); return Rs(s, "id:i kind year:i month:i title params", "SELECT id,kind,year,month,title,params FROM pay_runs WHERE id=@i", ("i", id)).FirstOrDefault() ?? throw new FinError("الكشف مش موجود"); }
        /// <summary>التكليف ممكن يبقى أكتر من واحد في الشهر (كل مناسبة لوحدها)، والباقي كشف واحد للشهر.</summary>
        public static long PrNew(string kind, int y, int m, string title, string user)
        {
            title = T(title); if (kind == "duty" && title == "") throw new FinError("اكتب اسم التكليف (زي: ذكرى انتصارات أكتوبر 8-10)"); var l = PrRuns(kind, y, m); if (kind == "duty" ? l.Any(r => r.S("title") == title) : l.Count > 0) { if (kind != "duty") return l[0].L("id"); throw new FinError("فيه تكليف بنفس الاسم في الشهر ده"); }
            using var s = new Sess(true); long id = s.Insert("pay_runs", ("kind", kind), ("year", (long)y), ("month", (long)m), ("title", Cut(title, 150)), ("params", kind == "calc" ? "" : JsonSerializer.Serialize(PrDefaults(kind), Ju)), ("created_by", user), ("created_at", DateTime.Now)); s.Commit(); Audit("كشف صرف جديد", PrName(kind), $"{title} {m}/{y}".Trim(), user); return id;
        }
        public static void PrDelete(long id, string user) { var r = PrRun(id); using (var s = new Sess(true)) { s.Exec("DELETE FROM pay_run_lines WHERE run_id=@i", ("i", id)); s.Exec("DELETE FROM pay_runs WHERE id=@i", ("i", id)); s.Commit(); } Audit("حذف كشف صرف", PrName(r.S("kind")), $"{r.S("title")} {r.S("month")}/{r.S("year")}".Trim(), user); }
        public static readonly (string K, string L, double D)[] PrCfgDef = { ("tax", "الضريبة العادية %", 10), ("ins", "تأمين العاملين % (0 = من غير تأمين)", 0), ("hours", "ساعات الشهر (القسمة)", 210), ("k_day", "معامل ساعة النهار", 1.35), ("k_night", "معامل ساعة الليل", 1.7), ("s1d", "وردية أولى — نهار", 7), ("s1n", "وردية أولى — ليل", 0), ("s2d", "وردية تانية — نهار", 4), ("s2n", "وردية تانية — ليل", 3), ("s3d", "وردية تالتة — نهار", 1), ("s3n", "وردية تالتة — ليل", 7), ("abs_pct", "خصم يوم الغياب من الحافز %", 10), ("limit", "أقصى مجموع أيام قبل الحرمان", 6) };
        /// <summary>معاملات كل نوع: الضريبة والتأمين للكل، والباقي اللي يخصه.</summary>
        public static (string K, string L, double D)[] PrCfgOf(string kind) => PrCfgDef.Where(x => x.K == "tax" || x.K == "ins" && kind is not ("bonus" or "ot") || kind is "ot" or "duty" && x.K == "hours" || kind == "ot" && (x.K.StartsWith("k_") || x.K is ['s', _, _]) || kind == "bonus" && x.K is "abs_pct" or "limit" && kind == "bonus").ToArray();
        static void PrChk(Dictionary<string, double> v) { foreach (var (k, x) in v) { if (k == "hours" && x <= 0) throw new FinError("ساعات الشهر لازم تبقى أكبر من صفر"); if (k is "tax" or "ins" or "abs_pct" && x is < 0 or > 100 && k is "tax" or "ins" or "abs_pct") throw new FinError("النسبة من 0 لـ 100"); } }
        public static Dictionary<string, double> PrDefaults(string kind) { var j = Js("pr_cfg_" + kind); return PrCfgOf(kind).ToDictionary(x => x.K, x => Jd(j, x.K, x.D)); }
        /// <summary>معاملات الكشوف الجديدة. الكشوف القديمة بتفضل بالنسب اللي اتصرفت بيها.</summary>
        public static void PrSetDefaults(string kind, Dictionary<string, double> v, string user) { PrChk(v); SetSetting("pr_cfg_" + kind, JsonSerializer.Serialize(v, Ju)); Audit("تعديل معاملات الحساب", PrName(kind), string.Join("، ", PrCfgOf(kind).Where(x => v.ContainsKey(x.K)).Select(x => $"{x.L}: {v[x.K]:0.####}")), user); }
        static JsonObject PrJ(Row run) { try { return run.S("params") == "" ? new() : JsonNode.Parse(run.S("params")) as JsonObject ?? new(); } catch (JsonException) { return new(); } }
        public static double PrP(Row run, string k) { var j = PrJ(run); double def = PrCfgDef.FirstOrDefault(x => x.K == k).D; return Jd(j, k, def); }
        public static void PrSetP(long id, Dictionary<string, double> v)
        {
            var run = PrRun(id); var j = PrJ(run); PrChk(v); foreach (var (k, x) in v) j[k] = x; if (run.S("kind") == "calc" && v.ContainsKey("qty")) j["tbl"] = JsonNode.Parse(JsonSerializer.Serialize(PrTbl(), Ju)); using var s = new Sess(true); s.Exec("UPDATE pay_runs SET params=@p WHERE id=@i", ("p", j.ToJsonString()), ("i", id)); s.Commit();
        }

        // ------------------------------------------------------------------ حافز الإنتاج: حساب النسبة (ملف «حافز جديد»)
        /// <summary>متوسط الإنتاج اليومي، والحافز عند فرز أول 65%. كل 5% زيادة في الفرز = PrStep.</summary>
        public static readonly (double Daily, double At65)[] PrTiers = { (28000, 108000), (31144.1, 132000), (33311.1, 156000), (35478.1, 192000), (37645.1, 252000), (39811.1, 312000), (41978.1, 372000), (44145.1, 432000) };
        public const double PrStep = 12000;
        /// <summary>جدول الحافز: أساس الفرز، وزيادة كل 5%، وشرايح الإنتاج. الحساب المحفوظ بيفضل بالجدول اللي اتعمل بيه.</summary>
        public sealed record Tbl_(double Base, double Step, double[] Daily, double[] At) { }
        static Tbl_ TblOf(JsonNode? j) { var d = new Tbl_(65, PrStep, PrTiers.Select(x => x.Daily).ToArray(), PrTiers.Select(x => x.At65).ToArray()); try { return j == null ? d : JsonSerializer.Deserialize<Tbl_>(j.ToJsonString(), Ju) is { Daily.Length: > 1, At.Length: > 1 } t && t.Daily.Length == t.At.Length ? t : d; } catch (JsonException) { return d; } }
        public static Tbl_ PrTbl() => TblOf(Js("pr_bonus_tbl"));
        public static void PrSetTbl(Tbl_ t, string user) { if (t.Base is <= 0 or >= 100 || t.Step < 0) throw new FinError("أساس الفرز من 1 لـ 99، والزيادة مش بالسالب"); for (int i = 0; i < t.Daily.Length; i++) if (t.Daily[i] <= 0 || t.At[i] < 0 || i > 0 && t.Daily[i] <= t.Daily[i - 1]) throw new FinError($"شريحة {i + 1}: المتوسط اليومي لازم يبقى أكبر من اللي قبله"); SetSetting("pr_bonus_tbl", JsonSerializer.Serialize(t, Ju)); Audit("تعديل جدول حافز الإنتاج", $"أساس {t.Base:0.##}% — زيادة {t.Step:0.##}", string.Join(" | ", t.Daily.Zip(t.At, (a, b) => $"{a:0.##}={b:0.##}")), user); }
        /// <summary>النسبة = (حافز الإنتاج + زيادة الفرز + وفر الجليز − خصم الفرز الرابع) ÷ إجمالي المرتبات.
        /// زيادة الفرز بتتحسب من الفرز الأول نفسه (الفرز − 65) — قرار المستخدم 1-1-2027، في الملف كانت ثابتة 1.85.</summary>
        /// <summary>الحساب بالجدول دايمًا (السطر من الكمية والعمود من الفرز + فرق الكمية بين السطرين)، والتناسب بس لو الكمية أقل من أول سطر — قرار المستخدم 1-1-2027.</summary>
        public static Row PrBonus(double qty, double sort, double glaze, double disc, double salaries, bool tiers = true, Tbl_? tbl = null)
        {
            if (sort > 0 && sort <= 1) sort *= 100; var T_ = tbl ?? PrTbl(); double up = sort - T_.Base, step = T_.Step * up / 5; var b = T_.Daily.Zip(T_.At, (q, a) => (Q: q * 30, At65: a)).ToArray(); double prod = 0, grade = 0, p2 = 0, g2 = 0; string msg = "";
            if (qty <= 0) msg = "اكتب كمية الإنتاج"; else if (up < 0) msg = $"الفرز الأول {sort:0.##}% أقل من {T_.Base:0.##}% — الجدول مفيهوش شريحة ليه، فزيادة الفرز صفر"; if (up < 0) step = 0;
            if (!tiers || qty < b[0].Q) { prod = qty * b[0].At65 / b[0].Q; grade = step / b[0].Q * qty; }
            else { int i = 0; while (i < b.Length - 2 && qty >= b[i + 1].Q) i++; double fr = (qty - b[i].Q) / (b[i + 1].Q - b[i].Q); prod = b[i].At65; grade = step; p2 = (b[i + 1].At65 - b[i].At65) * fr; g2 = T_.Step * (Math.Max(0, up) % 5) / 5 * fr; }
            double tot = qty <= 0 ? 0 : prod + grade + p2 + g2 + glaze - disc; return new Row { ["up"] = Math.Max(0, up), ["base_sort"] = T_.Base, ["prod"] = prod + p2, ["grade"] = grade + g2, ["glaze"] = glaze - disc, ["total"] = tot, ["pct"] = salaries > 0 ? tot / salaries * 100 : 0, ["msg"] = msg };
        }
        /// <summary>جدول الشرايح المحفوظ مع حساب الشهر (null = مفيش، خد الجدول الحالي).</summary>
        public static Tbl_? PrTblOf(Row run) => PrJ(run)["tbl"] is { } tb ? TblOf(tb) : null;
        public static Row PrBonus(Row run) => PrBonus(PrP(run, "qty"), PrP(run, "sort"), PrP(run, "glaze"), PrP(run, "disc"), PrP(run, "salaries"), true, PrJ(run)["tbl"] is { } tb ? TblOf(tb) : null);
        /// <summary>نسبة الحافز الشهري: المستخدم بيكتبها بنفسه في الشهر اللي يتحقق فيه الحافز (قراره 1-1-2027) — مفيش ربط أوتوماتيك بالحساب.</summary>
        public static double PrPct(Row run) => PrP(run, "pct_manual");
        /// <summary>حسابات حافز الإنتاج المتسجلة في السنة.</summary>
        public static List<Row> PrCalcs(int y) => PrRuns("calc", y).Select(r => { var b = PrBonus(r); foreach (var k in new[] { "qty", "sort", "salaries", "glaze_in", "disc" }) b[k] = PrP(r, k == "glaze_in" ? "glaze" : k); b["id"] = r["id"]; b["month"] = r["month"]; b["ml"] = ArMonths[(int)r.L("month")]; return b; }).ToList();

        // ------------------------------------------------------------------ معادلة الضريبة
        public static readonly string[] PrVars = { "القيمة", "الأساس", "الساعات", "الخصم" };
        /// <summary>معادلة بسيطة: + − × ÷ وأقواس و% وأكبر()/أقل() والكلمات القيمة/الأساس/الساعات/الخصم. زي: (القيمة − 300) × 10%</summary>
        public static double PrEval(string f, Func<string, double?> var)
        {
            string s = T(f).TrimStart('=').Replace("×", "*").Replace("÷", "/").Replace("−", "-").Replace("٪", "%").Replace("،", ","); foreach (var (a, i) in "٠١٢٣٤٥٦٧٨٩".Select((c, i) => (c, i))) s = s.Replace(a, (char)('0' + i)); s = s.Replace('٫', '.'); int p = 0; if (s == "") throw new FinError("اكتب المعادلة");
            void Sp() { while (p < s.Length && char.IsWhiteSpace(s[p])) p++; } bool Eat(char c) { Sp(); if (p < s.Length && s[p] == c) { p++; return true; } return false; } FinError Bad() => new($"المعادلة «{f}» مش مفهومة عند: {(p < s.Length ? s[p..] : "آخرها")}");
            double Sum() { double v = Mul(); while (true) { if (Eat('+')) v += Mul(); else if (Eat('-')) v -= Mul(); else return v; } }
            double Mul() { double v = Un(); while (true) { if (Eat('*')) v *= Un(); else if (Eat('/')) { double d = Un(); if (d == 0) return 0; v /= d; } else return v; } }
            double Un() { if (Eat('-')) return -Un(); double v = At(); while (Eat('%')) v /= 100; return v; }
            double At()
            {
                if (Eat('(')) { double v = Sum(); if (!Eat(')')) throw Bad(); return v; } Sp(); int b = p; while (p < s.Length && (char.IsAsciiDigit(s[p]) || s[p] == '.')) p++; if (p > b) return double.TryParse(s[b..p], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : throw Bad();
                while (p < s.Length && (char.IsLetter(s[p]) || s[p] == '_')) p++; if (p == b) throw Bad(); string w = Ph(s[b..p]); if (w is "اكبر" or "اقل" or "max" or "min") { if (!Eat('(')) throw Bad(); double v = Sum(); while (Eat(',')) { double x = Sum(); v = w is "اكبر" or "max" ? Math.Max(v, x) : Math.Min(v, x); } if (!Eat(')')) throw Bad(); return v; }
                return var(w) ?? throw new FinError($"«{s[b..p]}» مش معروفة في المعادلة — المتاح: {string.Join("، ", PrVars)}");
            }
            double o = Sum(); Sp(); if (p < s.Length) throw Bad(); return o;
        }
        static double? PrVar(Row r, string w) => w switch { "قيمه" => r.D("gross"), "اساس" or "شامل" or "شهري" or "اجر" => r.D("base"), "ساعات" => r.D("hours"), "خصم" => r.D("ded"), _ => null };

        // ------------------------------------------------------------------ الحساب
        static (double D, double N) PrDayHrs(Row r) { double d = 0, n = 0; foreach (var (_, a, b) in PrDayMap(r.S("days"))) { d += a; n += b; } return (d, n); }
        public static IEnumerable<(int Day, double D, double N)> PrDayMap(string json) { if (json == "") yield break; JsonObject? j = null; try { j = JsonNode.Parse(json) as JsonObject; } catch (JsonException) { } if (j != null) foreach (var (k, v) in j) if (int.TryParse(k, out int d) && v is JsonArray { Count: 2 } a) yield return (d, a[0]!.GetValue<double>(), a[1]!.GetValue<double>()); }
        /// <summary>تقسيم ساعات وردية الإضافي نهار/ليل (المستخدم 1-1-2027): الأولى 7، التانية 4 و3، التالتة 1 و7 — والوردتين بيتجمعوا (أولى+تانية 11 و3). الكتابة بالإيد دايماً متاحة.</summary>
        public static readonly string[] PrShifts = { "أولى", "تانية", "تالتة", "أولى + تانية", "تانية + تالتة", "أولى + تالتة" };
        public static (double D, double N) PrShift(Row run, string name) { double d = 0, n = 0; foreach (var x in name.Split('+')) { int i = x.Trim() switch { "أولى" => 1, "تانية" => 2, "تالتة" => 3, _ => 0 }; if (i > 0) { d += PrP(run, $"s{i}d"); n += PrP(run, $"s{i}n"); } } return (d, n); }
        /// <summary>ساعات يوم واحد لمجموعة موظفين — باقي أيامهم مابتتلمسش.</summary>
        public static int PrSetDay(long run, int day, IEnumerable<(long Line, double D, double N)> l, string user)
        {
            var r = PrRun(run); if (r.S("kind") != "ot") throw new FinError("ساعات الأيام للإضافي بس"); if (day < 1 || day > DateTime.DaysInMonth((int)r.L("year"), (int)r.L("month"))) throw new FinError($"يوم {day} مش في الشهر ده"); var v = l.ToList(); if (v.Any(x => x.D < 0 || x.N < 0 || x.D + x.N > 24)) throw new FinError("ساعات اليوم الواحد من 0 لـ 24"); using (var s = new Sess(true)) { foreach (var x in v) { string cur = s.One("SELECT days FROM pay_run_lines WHERE id=@i AND run_id=@r", ("i", x.Line), ("r", run)) as string ?? ""; s.Exec("UPDATE pay_run_lines SET days=@d WHERE id=@i AND run_id=@r", ("d", PrDayJson(PrDayMap(cur).Where(z => z.Day != day).Select(z => (z.Day, z.D, z.N)).Append((day, x.D, x.N)))), ("i", x.Line), ("r", run)); } s.Commit(); }
            Audit("ساعات إضافي ليوم", PrTitle(r), $"يوم {day} — {v.Count} موظف", user); return v.Count;
        }
        static string PrDayJson(IEnumerable<(int Day, double D, double N)> l) { var j = new JsonObject(); foreach (var (d, a, b) in l.Where(x => x.D != 0 || x.N != 0).OrderBy(x => x.Day)) j[d.ToString()] = new JsonArray(a, b); return j.Count == 0 ? "" : j.ToJsonString(); }
        static void PrCalc(Row r, Row run, double pct)
        {
            string k = run.S("kind"); double b = r.D("base"), g, ded = 0; r["hours"] = 0.0; r["total_days"] = 0.0; r["deprived"] = false;
            if (k == "ot") { var (d, n) = PrDayHrs(r); d += r.D("h3"); double h = d * PrP(run, "k_day") + n * PrP(run, "k_night"); r["day"] = d; r["night"] = n; r["hours"] = h; g = b * h / PrP(run, "hours"); }
            else if (k == "duty") { double h = r.D("h1") + r.D("h2") + r.D("h3"); r["hours"] = h; g = b * h / PrP(run, "hours"); }
            else if (k == "bonus") { g = b * pct / 100; ded = Math.Min(1, r.D("d_abs") * PrP(run, "abs_pct") / 100) * g; double t = PrDays.Sum(x => r.D(x.K)); r["total_days"] = t; r["deprived"] = t > PrP(run, "limit") + 1e-9; }
            else g = r.D("amount");
            r["gross"] = g; r["ded"] = ded; r["tax_err"] = ""; double tax = 0; switch (r.S("tax_mode")) { case "zero": break; case "man": tax = r.D("tax_val"); break; case "pct": tax = g * r.D("tax_val") / 100; break; case "f": try { tax = PrEval(r.S("tax_f"), w => PrVar(r, w)); } catch (FinError e) { r["tax_err"] = e.Message; } break; default: tax = g * PrP(run, "tax") / 100; break; }
            r["tax"] = tax; double ins = k is "bonus" or "ot" ? 0 : g * PrP(run, "ins") / 100; /* الحافز من غير تأمين: التأمين بيتخصم في المرتب */ r["ins"] = ins; double net = R(g - tax - ins - ded); r["net"] = r.B("deprived") ? 0.0 : net; r["tax_l"] = r.S("tax_mode") switch { "zero" => "معفي الشهر ده", "man" => "بالإيد", "pct" => $"{r.D("tax_val"):0.##}%", "f" => r.S("tax_err") != "" ? "⚠ معادلة غلط" : "معادلة", _ => $"{PrP(run, "tax"):0.##}%" }; r["st"] = r.B("deprived") ? "يتحرم" : net < 0 ? "سالب" : net == 0 ? "—" : "يتصرف";
        }
        /// <summary>حساب حيّ لسطر قبل ما يتحفظ (شاشة التعديل والضريبة).</summary>
        public static Row PrTry(Row line, Row run, Dictionary<string, object?> v) { var r = new Row(); foreach (var (k, x) in line) r[k] = x; foreach (var (k, x) in v) r[k] = x; PrCalc(r, run, run.S("kind") == "bonus" ? PrPct(run) : 0); return r; }
        public static string PrDaysText(IEnumerable<(int, double, double)> d) => PrDayJson(d);
        /// <summary>view: active / removed / all. الصافي والضريبة بيتحسبوا دايماً من المدخلات.</summary>
        public static List<Row> PrLines(long id, string q = "", string factory = "all", string view = "active")
        {
            var run = PrRun(id); double pct = run.S("kind") == "bonus" ? PrPct(run) : 0; using var s = new Sess(); var fac = Emps(s).ToDictionary(e => e.L("id"), e => e.S("factory")); var l = Rs(s, PrLF, $"SELECT {PrLC} FROM pay_run_lines WHERE run_id=@i", ("i", id)).Where(r => (view == "all" || r.B("removed") == (view == "removed")) && (factory is "" or "all" or AllF || fac.GetValueOrDefault(r.L("eid")) == factory) && Hit(r, q)).OrderBy(r => r.S("code"), StringComparer.Ordinal).ToList();
            foreach (var r in l) { r["factory"] = fac.GetValueOrDefault(r.L("eid"), ""); r["pay_method"] = IsTre(r.S("pay_method")) ? "مصنع" : "بنك"; PrCalc(r, run, pct); } return l;
        }

        // ------------------------------------------------------------------ التعديل
        static readonly HashSet<string> PrNum = new() { "base", "h1", "h2", "h3", "amount", "d_abs", "d_ann", "d_nopay", "d_sick", "d_inj", "d_clin" };
        public static void PrSet(IEnumerable<long> ids, Dictionary<string, object> v)
        {
            foreach (var (k, x) in v) if (PrNum.Contains(k)) { if (Convert.ToDouble(x) < 0) throw new FinError("مينفعش رقم بالسالب"); } else if (k is not ("note" or "pay_method" or "days")) throw new FinError("العمود ده محسوب — مش بيتعدّل"); if (v.Count == 0) return;
            using var s = new Sess(true); foreach (long i in ids) s.Exec("UPDATE pay_run_lines SET " + string.Join(",", v.Keys.Select(k => $"{k}=@{k}")) + " WHERE id=@id", v.Select(x => (x.Key, (object?)(x.Key == "pay_method" ? IsTre(x.Value.ToString()!) ? "مصنع" : "بنك" : x.Key == "note" ? Cut(x.Value.ToString()!, 200) : x.Value))).Append(("id", (object?)i)).ToArray()); s.Commit();
        }
        public static void PrSetDays(long line, IEnumerable<(int, double, double)> days) { var l = days.ToList(); if (l.Any(x => x.Item2 < 0 || x.Item3 < 0 || x.Item2 + x.Item3 > 24)) throw new FinError("ساعات اليوم الواحد من 0 لـ 24"); PrSet(new[] { line }, new() { ["days"] = PrDayJson(l) }); }
        /// <summary>الضريبة لسطور الكشف ده بس (الشهور التانية مابتتأثرش): "" = النسبة العادية، pct، man، f معادلة، zero.</summary>
        public static int PrTax(long run, IEnumerable<long> ids, string mode, double val, string f, string user)
        {
            if (mode is not ("" or "pct" or "man" or "f" or "zero")) throw new FinError("طريقة الضريبة مش معروفة"); if (mode is "pct" or "man" && val < 0 || mode == "pct" && val > 100) throw new FinError("قيمة الضريبة مش مظبوطة"); if (mode == "f") PrEval(f, w => PrVar(new Row { ["gross"] = 1000.0, ["base"] = 1000.0, ["hours"] = 10.0, ["ded"] = 0.0 }, w)); var l = ids.ToList();
            using (var s = new Sess(true)) { foreach (long i in l) s.Exec("UPDATE pay_run_lines SET tax_mode=@m,tax_val=@v,tax_f=@f WHERE id=@i", ("m", mode), ("v", mode is "pct" or "man" ? val : 0.0), ("f", mode == "f" ? Cut(T(f), 200) : ""), ("i", i)); s.Commit(); } var r = PrRun(run);
            Audit("تعديل ضريبة كشف صرف", $"{PrName(r.S("kind"))} {r.S("month")}/{r.S("year")}", $"{l.Count} موظف — {mode switch { "" => "النسبة العادية", "pct" => $"{val:0.##}%", "man" => $"{val:0.##} جنيه", "zero" => "معفي", _ => f }}", user); return l.Count;
        }
        public static void PrRemove(IEnumerable<long> ids, bool on) { using var s = new Sess(true); foreach (long i in ids) s.Exec("UPDATE pay_run_lines SET removed=@v WHERE id=@i", ("v", on), ("i", i)); s.Commit(); }
        static void PrIns(Sess s, long run, long eid, string code, string name, string dept, string method, Dictionary<string, object?> v) { var d = new Dictionary<string, object?> { ["run_id"] = run, ["employee_id"] = eid, ["code"] = code, ["name"] = Cut(name, 150), ["dept"] = Cut(dept, 150), ["cat"] = "", ["base"] = 0.0, ["days"] = "", ["h1"] = 0.0, ["h2"] = 0.0, ["h3"] = 0.0, ["d_abs"] = 0.0, ["d_ann"] = 0.0, ["d_nopay"] = 0.0, ["d_sick"] = 0.0, ["d_inj"] = 0.0, ["d_clin"] = 0.0, ["amount"] = 0.0, ["tax_mode"] = "", ["tax_val"] = 0.0, ["tax_f"] = "", ["pay_method"] = method, ["removed"] = false, ["note"] = "" }; foreach (var (k, x) in v) d[k] = x; s.Insert("pay_run_lines", d.Select(x => (x.Key, x.Value)).ToArray()); }
        static Dictionary<long, double> PrBase(Sess s, string kind) { string c = kind switch { "bonus" => "shahri", "t2" => "tamayoz2", "t20" => "tamayoz20", "t3" => "tamayoz3", _ => "shamel" }; return Rs(s, "e:i v:n", $"SELECT employee_id,{c} FROM employee_salaries").GroupBy(x => x.L("e")).ToDictionary(g => g.Key, g => g.Last().D("v")); }
        /// <summary>تجهيز الكشف: كل موظف على رأس العمل مش موجود فيه، بالأساس من «مرتبات واستحقاقات العاملين». التميز: اللي ليه مبلغ بس.</summary>
        public static int PrPrepare(long id)
        {
            var run = PrRun(id); string k = run.S("kind"); bool tz = k[0] == 't'; using var s = new Sess(true); s.Exec("UPDATE pay_run_lines SET employee_id=COALESCE((SELECT MAX(e.id) FROM employees e WHERE e.code=pay_run_lines.code),0) WHERE run_id=@i AND employee_id=0", ("i", id)); var have = Rs(s, "e:i", "SELECT employee_id FROM pay_run_lines WHERE run_id=@i", ("i", id)).Select(x => x.L("e")).ToHashSet(); var b = PrBase(s, k); int n = 0;
            foreach (var e in Emps(s, "status<>@s", ("s", "suspended_final"))) { long i = e.L("id"); if (have.Contains(i)) continue; double v = b.GetValueOrDefault(i); if (tz && v == 0) continue; PrIns(s, id, i, e.S("code"), e.S("name"), e.S("form_emp"), e.S("pay_method"), new() { [tz ? "amount" : "base"] = v }); n++; } s.Commit(); return n;
        }
        public static int PrAdd(long id, long eid) { var run = PrRun(id); bool tz = run.S("kind")[0] == 't'; using var s = new Sess(true); if (s.One("SELECT id FROM pay_run_lines WHERE run_id=@r AND employee_id=@e", ("r", id), ("e", eid)) != null) throw new FinError("الموظف ده موجود في الكشف"); var e = Emps(s, "id=@i", ("i", eid)).First(); PrIns(s, id, eid, e.S("code"), e.S("name"), e.S("form_emp"), e.S("pay_method"), new() { [tz ? "amount" : "base"] = PrBase(s, run.S("kind")).GetValueOrDefault(eid) }); s.Commit(); return 1; }
        /// <summary>ساعة التالتة ← عمود «ثالثات» في الإضافي: ساعة لكل ليلة حضور في الوردية الثالثة في شهر الكشف (1 → آخر الشهر)، زي تقرير الوردية الثالثة. اللي له ليالي ومش في الكشف بيتضاف.</summary>
        /// <summary>أيام التكليف المتسجلة (التاريخ ← المناسبة) من كل كشوف التكليف.</summary>
        public static Dictionary<DateOnly, string> PrDutyDays()
        {
            using var s = new Sess(); var o = new Dictionary<DateOnly, string>(); foreach (var r in Rs(s, "title params", "SELECT title,params FROM pay_runs WHERE kind=@k", ("k", "duty"))) if (PrSpan(r) is { } x) for (var d = x.A; d <= x.B; d = d.AddDays(1)) o[d] = r.S("title"); return o;
        }
        public static (DateOnly A, DateOnly B)? PrSpan(Row run) { var j = PrJ(run); return DateOnly.TryParse(j["d1"]?.ToString(), out var a) && DateOnly.TryParse(j["d2"]?.ToString(), out var b) ? (a, b) : null; }
        static void PrSpanChk(DateOnly a, DateOnly b) { if (b < a) throw new FinError("تاريخ «إلى» قبل تاريخ «من»"); if (b.DayNumber - a.DayNumber > 15) throw new FinError("التكليف أكتر من 16 يوم — راجع التواريخ"); }
        public static void PrSetSpan(long id, DateOnly a, DateOnly b, string user)
        {
            PrSpanChk(a, b); var run = PrRun(id); var j = PrJ(run); j["d1"] = a.ToString("yyyy-MM-dd"); j["d2"] = b.ToString("yyyy-MM-dd"); using (var s = new Sess(true)) { s.Exec("UPDATE pay_runs SET params=@p WHERE id=@i", ("p", j.ToJsonString()), ("i", id)); s.Commit(); } Audit("تاريخ التكليف", PrTitle(run), a == b ? $"{a:yyyy-MM-dd}" : $"{a:yyyy-MM-dd} → {b:yyyy-MM-dd}", user);
        }
        public static long PrNewDuty(int y, int m, string title, DateOnly a, DateOnly b, string user) { PrSpanChk(a, b); long id = PrNew("duty", y, m, title, user); PrSetSpan(id, a, b, user); return id; }
        /// <summary>أيام عطلات تانية مكتوبة بالإيد في الإضافي (أرقام أيام الشهر) — بتتحفظ مع الكشف.</summary>
        public static string PrSkipText(Row run) => PrJ(run)["skip"]?.ToString() ?? "";
        public static List<DateOnly> PrSkipDays(string t, int y, int m, bool strict = true)
        {
            int dn = DateTime.DaysInMonth(y, m); var o = new List<DateOnly>(); foreach (string x in string.Concat(t.Select(x => char.IsDigit(x) ? (char)('0' + (int)char.GetNumericValue(x)) : x)).Split(new[] { ',', '،', ' ', '-', '/', 'و', '.' }, StringSplitOptions.RemoveEmptyEntries)) if (int.TryParse(x, out int z) && z >= 1 && z <= dn) o.Add(new(y, m, z)); else if (strict) throw new FinError($"«{x}» مش يوم في الشهر"); return o;
        }
        public static (int N, double Hours, int Added, List<DateOnly> Off) PrThirds(long id, bool noFri, string user, string skip = "")
        {
            var run = PrRun(id); if (run.S("kind") != "ot") throw new FinError("الثالثات للإضافي بس"); int yy = (int)run.L("year"), mm = (int)run.L("month"); var sk = PrSkipDays(skip, yy, mm); var off = PrDutyDays().Keys.Where(x => x.Year == yy && x.Month == mm).Concat(sk).Distinct().OrderBy(x => x).ToList(); var t = ThirdShift(yy, mm, noFri, "all", sk).Rows.ToDictionary(r => r.S("code"), r => r.D("hours")); if (t.Count == 0) throw new FinError($"مفيش ولا ليلة حضور في الوردية الثالثة في {run.L("month")}/{run.L("year")} — سجّل الورديات والحضور الأول" + (off.Count > 0 ? " (أيام التكليف والعطلات مش محسوبة)" : "")); int add = 0;
            List<(long Id, string Code)> L() { using var s = new Sess(); return s.All("SELECT id,code FROM pay_run_lines WHERE run_id=@r", r => (r.Lng(0), r.Str(1)), ("r", id)); } var have = L().Select(x => x.Code).ToHashSet(); foreach (string c in t.Keys.Where(c => !have.Contains(c))) { PrAdd(id, Find(c)); add++; }
            int n = 0; using (var s = new Sess(true)) { foreach (var x in L()) { double h = t.GetValueOrDefault(x.Code); s.Exec("UPDATE pay_run_lines SET h3=@h WHERE id=@i", ("h", h), ("i", x.Id)); if (h > 0) n++; } var j = PrJ(run); j["skip"] = T(skip); j["fx_at"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm"); j["fx_by"] = user; s.Exec("UPDATE pay_runs SET params=@p WHERE id=@i", ("p", j.ToJsonString()), ("i", id)); s.Commit(); } Audit("سحب الثالثات للإضافي", PrTitle(run), $"{n} موظف — {t.Values.Sum():0.##} ساعة{(noFri ? " — من غير الجُمَع" : "")}{(off.Count > 0 ? " — من غير أيام: " + string.Join("، ", off.Select(x => x.Day)) : "")}", user); return (n, t.Values.Sum(), add, off);
        }
        /// <summary>«جلب المؤثرات» للحافز: صورة ثابتة من مؤثرات الدورة (21 لـ 20) وقت ما يدوس الزرار، ومابتتغيرش لوحدها — زي المرتب (قرار المستخدم 1-1-2027). days = ملف / يدوي: مصدر أيام السطر لو مش من المؤثرات.</summary>
        public const string PrFile_ = "ملف", PrHand = "يدوي";
        public static (string At, string By) PrFxInfo(Row run) { var j = PrJ(run); return (j["fx_at"]?.ToString() ?? "", j["fx_by"]?.ToString() ?? ""); }
        public static (int N, DateOnly A, DateOnly B) PrEffects(long id, string user, IEnumerable<long>? only = null, bool keepHand = true)
        {
            var run = PrRun(id); var (a, b) = Cycle((int)run.L("year"), (int)run.L("month")); var pick = only?.ToHashSet(); using var s = new Sess(true); var g = Logs(s, a, b).GroupBy(l => l.L("eid")).ToDictionary(x => x.Key, x => x.ToList()); int n = 0;
            foreach (var r in Rs(s, "id:i e:i days d_abs:n d_ann:n d_nopay:n d_sick:n d_inj:n d_clin:n", "SELECT id,employee_id,days,d_abs,d_ann,d_nopay,d_sick,d_inj,d_clin FROM pay_run_lines WHERE run_id=@i", ("i", id))) { if (r.L("e") == 0 || keepHand && r.S("days") == PrHand || pick != null && !pick.Contains(r.L("id"))) continue; var l = g.GetValueOrDefault(r.L("e")) ?? new(); double N(string k) => l.Count(x => x.S("effect") == k); double[] v = { N("غياب"), N("يوم سنوي") + .5 * N("نصف يوم سنوي"), N("بدون أجر") + .5 * N("نصف يوم بدون أجر"), N("مرضى"), N("إصابة"), N("عيادة") }; if (r.S("days") == "" && PrDays.Select(x => r.D(x.K)).SequenceEqual(v)) continue; s.Exec("UPDATE pay_run_lines SET days=@d,d_abs=@a,d_ann=@n,d_nopay=@p,d_sick=@s,d_inj=@j,d_clin=@c WHERE id=@i", ("d", ""), ("a", v[0]), ("n", v[1]), ("p", v[2]), ("s", v[3]), ("j", v[4]), ("c", v[5]), ("i", r.L("id"))); n++; } if (pick == null) { var j = PrJ(run); j["fx_at"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm"); j["fx_by"] = user; s.Exec("UPDATE pay_runs SET params=@p WHERE id=@i", ("p", j.ToJsonString()), ("i", id)); } s.Commit(); Audit("جلب المؤثرات للحافز", PrTitle(run), $"من {a:yyyy-MM-dd} لـ {b:yyyy-MM-dd} — اتغيّر {n} موظف", user); return (n, a, b);
        }

        // ------------------------------------------------------------------ الاستيراد من ملفات المستخدم
        static object? Cv(IXLCell c) { var v = c.CachedValue; return v.IsBlank || v.IsError ? null : v.IsNumber ? v.GetNumber() : v.IsDateTime ? v.GetDateTime() : v.ToString(CultureInfo.InvariantCulture).Trim(); }
        static bool Num_(string c) => c != "" && c.All(char.IsAsciiDigit);
        /// <summary>ملفات فيها مليون صف فاضي متنسّق (زي «تميز 2») كانت بتاخد 8 ثواني — الخلايا الفاضية بتتشال في الذاكرة قبل القراية، والملف نفسه مابيتلمسش.</summary>
        static Stream PrOpen(string path)
        {
            var ms = new MemoryStream(); using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) fs.CopyTo(ms); ms.Position = 0;
            try
            {
                using var z = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Read, true); if (!z.Entries.Any(e => e.FullName.StartsWith("xl/worksheets/") && e.Length > 4_000_000)) { ms.Position = 0; return ms; } var o = new MemoryStream();
                using (var w = new System.IO.Compression.ZipArchive(o, System.IO.Compression.ZipArchiveMode.Create, true)) foreach (var e in z.Entries) { var n = w.CreateEntry(e.FullName, System.IO.Compression.CompressionLevel.Fastest); using var d = n.Open(); using var r = e.Open(); if (e.FullName.StartsWith("xl/worksheets/") && e.Length > 4_000_000) { string x = new StreamReader(r).ReadToEnd(); x = System.Text.RegularExpressions.Regex.Replace(x, "<c [^>]*/>", ""); x = System.Text.RegularExpressions.Regex.Replace(x, "<row [^>]*(/>|></row>)", ""); d.Write(System.Text.Encoding.UTF8.GetBytes(x)); } else r.CopyTo(d); } o.Position = 0; return o;
            }
            catch (InvalidDataException) { throw new FinError("الملف مش إكسل سليم (xlsx / xlsm)"); }
        }
        public static ImpResult PrImport(string path, bool apply, long id, string user)
        {
            var run = PrRun(id); string k = run.S("kind"); var res = new ImpResult(); using var fs = PrOpen(path); using var wb = new XLWorkbook(fs);
            static int Cc(IXLWorksheet w) { for (int c = 1; c <= 12; c++) if (Ph(Tx(Cv(w.Cell(1, c)))) is "كود" or "كودالموظف") return c; return 0; }
            var main = new[] { "نسخةكاملة", "الاصل", "مجمع", "نسخةصرفكاملة" }.Select(n => wb.Worksheets.FirstOrDefault(w => Ph(w.Name) == Ph(n) && Cc(w) > 0)).FirstOrDefault(w => w != null) ?? wb.Worksheets.FirstOrDefault(w => Cc(w) > 0) ?? throw new FinError("مالقيتش شيت فيه عمود «كود»");
            int lc = Math.Min(main.LastColumnUsed(XLCellsUsedOptions.Contents)?.ColumnNumber() ?? 1, 130), lr = main.LastRowUsed(XLCellsUsedOptions.Contents)?.RowNumber() ?? 1, code = Cc(main); var H = Enumerable.Range(1, lc).ToDictionary(c => c, c => Tx(Cv(main.Cell(1, c)))); int Col(Func<string, bool> f) => H.Where(x => x.Value != "" && f(Ph(x.Value))).Select(x => x.Key).DefaultIfEmpty(0).Min(); int St(params string[] n) { foreach (var x in n) { int c = Col(h => h.StartsWith(x, StringComparison.Ordinal)); if (c > 0) return c; } return 0; }
            int cn = St("اسم"), cd = St("قسم"), ct = St("ضريبه"), cg = St("قيمه"), cb = k switch { "ot" => St("اجر", "شامل"), "duty" => St("شامل", "اجر"), "bonus" => St("شهري"), _ => St("مبلغ", "تميز", "اجمالي") }, c3 = k == "ot" ? St("ثالثات", "منهاثالثات") : 0; if (cb == 0) throw new FinError($"مالقيتش عمود {k switch { "ot" => "«الاجر»", "duty" => "«شامل»", "bonus" => "«شهرى»", _ => "«المبلغ»" }} في شيت «{main.Name.Trim()}» — اتأكد إن ده ملف {PrName(k)}");
            static int Dn(string h) { h = h.EndsWith(" ن") ? h[..^2] : h; return int.TryParse(h, out int d) && d is >= 1 and <= 31 ? d : 0; } var days = k == "ot" ? H.Where(x => Dn(x.Value) > 0 && (c3 == 0 || x.Key < c3)).Select(x => (Day: Dn(x.Value), C: x.Key)).ToList() : new(); if (k == "ot" && days.Count == 0) throw new FinError("مالقيتش أعمدة الأيام (1 لـ 31) في الملف");
            var sh = k == "duty" ? new[] { St("ورديهاولي"), St("ورديهثانيه", "ورديهتانيه"), St("ورديهثالثه", "ورديهتالته") } : null; var dc = k == "bonus" ? new[] { ("d_abs", St("ايامالغياب")), ("d_ann", St("ايامالسنوي")), ("d_nopay", St("بدوناجر")), ("d_sick", St("مرضي")), ("d_inj", St("اصابه")), ("d_clin", St("عياده")) } : Array.Empty<(string, int)>(); int cm = Col(h => h is "صرف" or "طريقهالصرف"); int cat = k == "bonus" ? St("نسبه", "تصنيف") : 0;
            // بنك/مصنع: من شيتات الملف، واللي مش فيها من لون خلية الكود (ملوّن = بنك)
            var meth = new Dictionary<string, string>(); foreach (var w in wb.Worksheets) { string n = Ph(w.Name); string m = n.StartsWith("شيرالبنك") || n.StartsWith("شيربنك") || n.StartsWith("بنك") ? "بنك" : n.StartsWith("خزينه") || n.StartsWith("خزنه") || n.StartsWith("كشفخزينه") ? "مصنع" : ""; if (m == "") continue; int c = Cc(w); if (c == 0) c = 1; int z = w.LastRowUsed(XLCellsUsedOptions.Contents)?.RowNumber() ?? 0; for (int r = 1; r <= z; r++) { string x = CodeOf(Cv(w.Cell(r, c))); if (Num_(x)) meth[x] = m; } }
            double tx = PrP(run, "tax"), pc = 0; var emp = new Dictionary<string, Row>(); using var s = new Sess(true); foreach (var e in Emps(s)) emp[e.S("code")] = e; var old = Rs(s, "id:i code", "SELECT id,code FROM pay_run_lines WHERE run_id=@i", ("i", id)).GroupBy(x => x.S("code")).ToDictionary(g => g.Key, g => g.First().L("id")); var seen = new HashSet<string>(); // «المحذوفين احتياطي» في ملفه = مايتصرفلهمش الشهر ده
            var gone = new HashSet<string>(); foreach (var w in wb.Worksheets.Where(w => Ph(w.Name).StartsWith("محذوفيناحتياطي") && Cc(w) > 0)) for (int r = 1; r <= (w.LastRowUsed(XLCellsUsedOptions.Contents)?.RowNumber() ?? 0); r++) { string x = CodeOf(Cv(w.Cell(r, Cc(w)))); if (Num_(x)) gone.Add(x); } var warn = new List<string>(); double D(int r, int c) => c == 0 ? 0 : Fl(Cv(main.Cell(r, c))); var rate = new List<double>();
            for (int r = 2; r <= lr; r++)
            {
                string c = CodeOf(Cv(main.Cell(r, code))); if (!Num_(c)) continue; if (!seen.Add(c)) { res.Errors.Add($"سطر {r}: كود {c} مكرر في الملف — اتاخد الأول بس"); continue; } var e = emp.GetValueOrDefault(c); string nm = e?.S("name") ?? Tx(Cv(main.Cell(r, Math.Max(1, cn)))), dp = e?.S("form_emp") ?? (cd > 0 ? Tx(Cv(main.Cell(r, cd))) : ""); if (e == null) warn.Add($"⚠ كود {c} — {nm}: مش في التسكين، هيتصرفله بالاسم اللي في الملف");
                var v = new Dictionary<string, object?>(); double b = D(r, cb), g; if (k == "ot") { var dl = days.Select(d => (d.Day, D(r, d.C), D(r, d.C + 1))).ToList(); double th = D(r, c3); v["days"] = PrDayJson(dl); v["h3"] = th; v["base"] = b; g = b * ((dl.Sum(x => x.Item2) + th) * PrP(run, "k_day") + dl.Sum(x => x.Item3) * PrP(run, "k_night")) / PrP(run, "hours"); }
                else if (k == "duty") { v["base"] = b; double h = 0; for (int i = 0; i < 3; i++) { double x = D(r, sh![i]); v[$"h{i + 1}"] = x; h += x; } g = b * h / PrP(run, "hours"); }
                else if (k == "bonus") { v["base"] = b; foreach (var (f, x) in dc) v[f] = D(r, x); v["days"] = PrFile_; string z = cat > 0 ? Tx(Cv(main.Cell(r, cat))) : ""; v["cat"] = z == "0" ? "" : Cut(z, 40); g = D(r, cg); if (b > 0 && g > 0) rate.Add(Math.Round(g / b * 100, 4)); }
                else { v["amount"] = b; g = b; }
                if (b < 0) { res.Errors.Add($"سطر {r}: كود {c} المبلغ بالسالب"); continue; } if (ct > 0) { double t = D(r, ct); (v["tax_mode"], v["tax_val"]) = g == 0 && t == 0 || Math.Abs(t - g * tx / 100) < .006 ? ("", 0.0) : t == 0 ? ("zero", 0.0) : ("man", Math.Round(t, 2)); v["tax_f"] = ""; if ((string)v["tax_mode"]! != "") warn.Add($"• {c} — {nm}: {(t == 0 ? "من غير ضريبة في الملف" : $"ضريبة {t:#,0.##} بدل {g * tx / 100:#,0.##}")}"); }
                string pm = cm > 0 && Tx(Cv(main.Cell(r, cm))) is { Length: > 0 } ms ? IsTre(ms) ? "مصنع" : "بنك" : meth.GetValueOrDefault(c) ?? (main.Cell(r, code).Style.Fill.PatternType != XLFillPatternValues.None ? "بنك" : e != null && e.S("pay_method") != "" ? e.S("pay_method") : "مصنع"); if (old.TryGetValue(c, out long li)) { v["pay_method"] = pm; s.Exec("UPDATE pay_run_lines SET " + string.Join(",", v.Keys.Select(x => $"{x}=@{x}")) + " WHERE id=@id", v.Select(x => (x.Key, x.Value)).Append(("id", (object?)li)).ToArray()); if (gone.Contains(c)) s.Exec("UPDATE pay_run_lines SET removed=@r WHERE id=@i", ("r", true), ("i", li)); res.Updated++; } else { if (gone.Contains(c)) { v["removed"] = true; warn.Add($"• {c} — {nm}: في «المحذوفين احتياطي»، هيروح للمحذوفين"); } PrIns(s, id, e?.L("id") ?? 0, c, nm, dp, pm, v); res.New++; }
                if (res.Preview.Count < 400) res.Preview.Add($"{(old.ContainsKey(c) ? "✎" : "＋")} {c} — {nm} — {g:#,0.##}");
            }
            foreach (var x in meth.Keys.Where(x => !seen.Contains(x)).OrderBy(x => x, StringComparer.Ordinal)) res.Errors.Add($"كود {x}{(emp.GetValueOrDefault(x) is { } z ? " — " + z.S("name") : "")}: موجود في شيت البنك أو الخزينة ومش في «{main.Name.Trim()}» — ماتضافش، ضيفه من «➕ إضافة موظف»");
            if (k == "bonus" && rate.Count > 0) { pc = rate.GroupBy(x => x).OrderByDescending(x => x.Count()).First().Key; res.Preview.Insert(0, $"النسبة في الملف: {pc:0.##}% — هتتسجل نسبة الحافز للشهر ده"); } res.Preview.InsertRange(0, warn); if (res.New + res.Updated == 0) throw new FinError("مفيش موظفين في الملف"); if (apply) { s.Commit(); } s.Dispose(); if (apply) { if (pc > 0) PrSetP(id, new() { ["pct_manual"] = pc }); Audit("استيراد كشف صرف", $"{PrName(k)} {run.S("month")}/{run.S("year")}", $"{res.New} جديد، {res.Updated} اتحدّث", user); } return res;
        }
        /// <summary>ملف «حافز جديد»: شيت الشهر (أو آخر شيت) ← الكمية والفرز والجليز وإجمالي المرتبات.</summary>
        public static ImpResult PrImportCalc(string path, bool apply, long id)
        {
            var run = PrRun(id); using var fs = PrOpen(path); using var wb = new XLWorkbook(fs); string mn = Ph(ArMonths[(int)run.L("month")]), yr = run.S("year"); var w = wb.Worksheets.FirstOrDefault(x => Ph(x.Name).Contains(mn) && x.Name.Contains(yr)) ?? throw new FinError($"مفيش شيت لشهر {ArMonths[(int)run.L("month")]} {yr} في الملف");
            (int R, int C)? Find(string t, int from = 1) { for (int r = from; r <= 45; r++) for (int c = 1; c <= 8; c++) if (Ph(Tx(Cv(w.Cell(r, c)))).Replace("=", "").Contains(t)) return (r, c); return null; } double Right((int R, int C)? p, int n = 1) { if (p is not { } x) return 0; for (int c = x.C + 1; c <= x.C + 4; c++) { var v = Cv(w.Cell(x.R, c)); if (Blank(v)) continue; if (v is double d) return d; var m = System.Text.RegularExpressions.Regex.Match(Tx(v), @"\d+(\.\d+)?"); if (m.Success) return double.Parse(m.Value, CultureInfo.InvariantCulture); } return 0; }
            double q = Right(Find("كميهالانتاجالتام")), so = Right(Find("فرزاول")), gl = Right(Find("وفراوالعجز")), di = Right(Find("قيمهالخصمفيالفرزالرابع")), sa = Right(Find("اجماليالمرتبات")); if (q <= 0) throw new FinError($"مالقيتش كمية الإنتاج التام في شيت «{w.Name.Trim()}»"); if (so <= 1) so *= 100;
            var b = PrBonus(q, so, gl, di, sa); var res = new ImpResult { Updated = 1 }; foreach (var (l, v) in new[] { ("الشيت", w.Name.Trim()), ("كمية الإنتاج", $"{q:#,0.##}"), ("فرز أول", $"{so:0.##}%"), ("وفر الجليز", $"{gl:#,0.##}"), ("خصم الفرز الرابع", $"{di:#,0.##}"), ("إجمالي المرتبات", $"{sa:#,0.##}"), ("النسبة المحسوبة", $"{b.D("pct"):0.00}%") }) res.Preview.Add($"{l}: {v}"); if (apply) PrSetP(id, new() { ["qty"] = q, ["sort"] = so, ["glaze"] = gl, ["disc"] = di, ["salaries"] = sa }); return res;
        }

        // ------------------------------------------------------------------ ملفات الصرف
        public static (string K, string L)[] PrCols(string kind, bool ins = true) => PrCols0(kind).SelectMany(c => ins && kind is not ("bonus" or "ot") && c.K == "tax" ? new[] { c, ("ins", "التأمين") } : new[] { c }).ToArray();
        static (string K, string L)[] PrCols0(string kind) => (kind switch { "ot" => new[] { ("day", "ساعات نهار"), ("night", "ساعات ليل"), ("h3", "منها ثالثات"), ("hours", "إجمالي الساعات بالمعامل"), ("base", "الأجر"), ("gross", "القيمة"), ("tax", "الضريبة"), ("net", "الصافي") }, "duty" => new[] { ("base", "الشامل"), ("h1", "وردية أولى"), ("h2", "وردية تانية"), ("h3", "وردية تالتة"), ("hours", "إجمالي الساعات"), ("gross", "القيمة"), ("tax", "الضريبة"), ("net", "الصافي") }, "bonus" => new[] { ("cat", "التصنيف"), ("base", "الشهري"), ("gross", "القيمة"), ("tax", "الضريبة"), ("ded", "خصم الغياب"), ("net", "الصافي") }.Concat(PrDays).Append(("total_days", "مجموع الأيام")).Append(("st", "الموقف")).ToArray(), _ => new[] { ("gross", "المبلغ"), ("tax", "الضريبة"), ("net", "الصافي") } });
        public static string PrTitle(Row run) => run.S("kind") == "duty" ? $"تكليف {run.S("title")} — {ArMonths[(int)run.L("month")]} {run.S("year")}" : $"{PrName(run.S("kind"))} — {ArMonths[(int)run.L("month")]} {run.S("year")}";
        /// <summary>معادلات إكسل حية في الشيت: الساعات والقيمة والضريبة والخصم والصافي والإجماليات (طلب المستخدم). بيرجّع حرف عمود الصافي.</summary>
        static string PrLive(IXLWorksheet w, List<Row> l, Row run, (string K, string L)[] cols, int first, bool ot)
        {
            string N(double v) => v.ToString("0.##########", CultureInfo.InvariantCulture); var at = cols.Select((c, i) => (c.K, A: w.Column(first + i).ColumnLetter())).ToDictionary(x => x.K, x => x.A); string k = run.S("kind"); string A(string x, int r) => at[x] + r;
            for (int i = 0; i < l.Count; i++)
            {
                int r = i + 2; var e = l[i]; void F(string c, string f) => w.Cell(at[c] + r).FormulaA1 = f;
                if (ot) { string O(int s) => string.Join("+", Enumerable.Range(0, 31).Select(d => w.Column(4 + d * 2 + s).ColumnLetter() + r)); F("day", $"{O(0)}+{A("h3", r)}"); F("night", O(1)); F("hours", $"{A("day", r)}*{N(PrP(run, "k_day"))}+{A("night", r)}*{N(PrP(run, "k_night"))}"); } else if (k == "duty") F("hours", $"{A("h1", r)}+{A("h2", r)}+{A("h3", r)}");
                if (k is "ot" or "duty") F("gross", $"{A("base", r)}*{A("hours", r)}/{N(PrP(run, "hours"))}"); else if (k == "bonus") { F("gross", $"{A("base", r)}*{N(PrPct(run))}/100"); F("ded", $"MIN(1,{A("d_abs", r)}*{N(PrP(run, "abs_pct"))}/100)*{A("gross", r)}"); F("total_days", $"SUM({A(PrDays[0].K, r)}:{A(PrDays[^1].K, r)})"); F("st", $"IF({A("total_days", r)}>{N(PrP(run, "limit"))},\"يتحرم\",\"\")"); }
                string g = A("gross", r); if (e.S("tax_err") == "") switch (e.S("tax_mode")) { case "zero": case "man": break; case "pct": F("tax", $"{g}*{N(e.D("tax_val"))}/100"); break; case "f": F("tax", PrXl(e.S("tax_f"), v => v switch { "قيمه" => g, "ساعات" => at.ContainsKey("hours") ? A("hours", r) : "0", "خصم" => at.ContainsKey("ded") ? A("ded", r) : "0", _ => at.ContainsKey("base") ? A("base", r) : "0" })); break; default: F("tax", $"{g}*{N(PrP(run, "tax"))}/100"); break; }
                if (at.ContainsKey("ins")) F("ins", $"{g}*{N(PrP(run, "ins"))}/100"); string n = $"ROUND({g}-{A("tax", r)}{(at.ContainsKey("ins") ? "-" + A("ins", r) : "")}{(k == "bonus" ? "-" + A("ded", r) : "")},2)"; F("net", k == "bonus" ? $"IF({A("total_days", r)}>{N(PrP(run, "limit"))},0,{n})" : n);
            }
            int z = l.Count + 2; if (l.Count > 0) { w.Cell(z, 2).SetValue("الإجمالي"); foreach (var (c, a) in at) if (c is not ("cat" or "st")) w.Cell(a + z).FormulaA1 = $"SUM({a}2:{a}{z - 1})"; w.Row(z).Style.Font.Bold = true; } foreach (var (c, a) in at) if (c is not ("cat" or "st")) w.Column(a).Style.NumberFormat.Format = c is "base" or "gross" or "ins" or "tax" or "net" or "ded" ? "#,##0.00" : "0.##"; return at["net"];
        }
        /// <summary>معادلة الضريبة العربي ← معادلة إكسل.</summary>
        static string PrXl(string f, Func<string, string> at) { string s = T(f).TrimStart('=').Replace("×", "*").Replace("÷", "/").Replace("−", "-").Replace("٪", "%").Replace("،", ",").Replace('٫', '.'); foreach (var (a, i) in "٠١٢٣٤٥٦٧٨٩".Select((c, i) => (c, i))) s = s.Replace(a, (char)('0' + i)); return System.Text.RegularExpressions.Regex.Replace(s, @"[\p{L}_]+", m => Ph(m.Value) switch { "اكبر" or "max" => "MAX", "اقل" or "min" => "MIN", var w => at(w) }); }
        /// <summary>full = كل الشيتات / bank = شير البنك / tre = كشف خزينة المصنع بالتوقيع.</summary>
        public static string PrFile(long id, string what, string factory, string path)
        {
            var run = PrRun(id); string k = run.S("kind"); var all = PrLines(id, "", factory); var pay = all.Where(r => r.D("net") > 0).ToList(); var bk = pay.Where(r => r.S("pay_method") == "بنك").ToList(); var tr = pay.Except(bk).ToList(); var cols = PrCols(k, k is not ("bonus" or "ot") && PrP(run, "ins") > 0); using var wb = new XLWorkbook(); string t = "كشف خزينة المصنع — " + PrTitle(run);
            if (what == "bank") { if (bk.Count == 0) throw new FinError("مفيش حد بيتصرفله بنك في الكشف ده"); AddSheet(wb, Share("شير البنك", bk), XLColor.FromHtml("#1F6F43")); } else if (what == "tre") { if (tr.Count == 0) throw new FinError("مفيش حد بيتصرفله من خزينة المصنع في الكشف ده"); TreSheet(wb, "كشف خزينة المصنع", t, tr); }
            else
            {
                if (all.Count == 0) throw new FinError("الكشف فاضي"); bool ot = k == "ot"; var dh = ot ? Enumerable.Range(1, 31).SelectMany(d => new[] { $"{d} ن", $"{d} ل" }).ToArray() : Array.Empty<string>();
                Sheet S(string n, List<Row> l) => new(n, new[] { "كود", "الاسم", "القسم" }.Concat(dh).Concat(cols.Select(c => c.L)).Append("الصرف").ToArray(), l.Select(r => { var o = new List<object?> { r.S("code"), r.S("name"), r.S("dept") }; if (ot) { var m = PrDayMap(r.S("days")).ToDictionary(x => x.Day); for (int d = 1; d <= 31; d++) { var x = m.GetValueOrDefault(d); o.Add(x.D == 0 ? null : x.D); o.Add(x.N == 0 ? null : x.N); } } foreach (var c in cols) o.Add(r.GetValueOrDefault(c.K) is double v ? v : r.S(c.K)); o.Add(r.S("pay_method")); return o.ToArray(); }).ToList());
                string nc = ""; IXLWorksheet Live(string n, List<Row> l) { var w = AddSheet(wb, S(n, l)); w.PageSetup.PageOrientation = XLPageOrientation.Landscape; nc = PrLive(w, l, run, cols, 4 + dh.Length, ot); return w; }
                Live("نسخة كاملة", all); Live("نسخة صرف كاملة", pay); Live("بنك", bk); var sb = AddSheet(wb, Share("شير البنك", bk), XLColor.FromHtml("#1F6F43")); for (int i = 0; i < bk.Count; i++) sb.Cell(i + 2, 2).FormulaA1 = $"'بنك'!{nc}{i + 2}"; Live("خزينة المصنع", tr); TreSheet(wb, "كشف خزينة المصنع", t, tr); var ts = wb.Worksheet("كشف خزينة المصنع"); for (int i = 0; i < tr.Count; i++) ts.Cell(i + 5, 5).FormulaA1 = $"'خزينة المصنع'!{nc}{i + 2}"; if (tr.Count > 0) ts.Cell(tr.Count + 5, 5).FormulaA1 = $"SUM(E5:E{tr.Count + 4})"; var rm = PrLines(id, "", factory, "removed"); Live("المحذوفين", rm);
            }
            wb.SaveAs(path, new SaveOptions { EvaluateFormulasBeforeSaving = true }); return $"{PrTitle(run)}: بنك {bk.Count} موظف بـ {M(bk.Sum(r => r.D("net")))} — خزينة {tr.Count} موظف بـ {M(tr.Sum(r => r.D("net")))}";
        }
    }
}
