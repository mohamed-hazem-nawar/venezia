using System.Globalization;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;

namespace VeneziaErp.Data;

/// <summary>ملف ضريبة المرتبات الشهري لمنظومة الضرائب الموحدة (طلب المستخدم 1-1-2027): على الأجر التأميني بس وبنفس حسبة شيت «تجميع بيانات الضرائب» — مالوش علاقة بالمرتبات اللي في البرنامج.</summary>
public static partial class Fin
{
    public static class Ptx
    {
        public sealed class Ln { public long Id; /** مضاف بالإيد: الجلب من التسكين مابيلمسوش */ public bool Manual; public string Code = "", Name = "", Nid = "", Mobile = "", Job = "", Company = "", InsNo = "", InsDate = ""; public double Base, Allow, Incr, Share, Exempt; public double Gross => Base + Allow; public double Year => (Gross - Share - Exempt) * 12; public double Tax => YearTax(Year) / 12; public double Solid => (Gross + Incr) * 0.0005; /** المتوقع على المنظومة: الوعاء السنوي بينزل لأقرب 10 جنيه */ public double Portal => YearTax(Math.Floor(Math.Max(0, Year) / 10 + 1e-9) * 10) / 12; }
        public const double DefExempt = 1666.67, AllowPct = .30; public static bool Ed => Session.Has("settings", "reports");
        /// <summary>نفس معادلة الشيت (شرايح 2024 وما بعدها).</summary>
        public static double YearTax(double u) => u <= 40000 ? 0 : u <= 55000 ? (u - 40000) * .1 : u <= 70000 ? (u - 55000) * .15 + 1500 : u <= 200000 ? (u - 70000) * .2 + 3750 : u <= 400000 ? (u - 200000) * .225 + 29750 : u <= 1200000 ? (u - 400000) * .25 + 74750 + (u > 900000 ? 15250 : u > 800000 ? 10250 : u > 700000 ? 6750 : u > 600000 ? 4000 : 0) : (u - 1200000) * .275 + 300000;
        static readonly Lazy<string[][]> ColsL = new(() => { using var r = new StreamReader(typeof(Ptx).Assembly.GetManifestResourceStream("paytax_cols.json")!); return JsonSerializer.Deserialize<string[][]>(r.ReadToEnd())!; }); public static string[][] Cols => ColsL.Value;
        const string MP = "id:i code name nid mobile job company ins_no ins_date base:n allow:n incr:n share:n exempt:n manual:b", SL = "SELECT id,code,name,national_id,mobile,ins_job,company,ins_no,ins_date,base,allowances,increments,emp_share,exemption,manual FROM paytax_lines";
        static Ln Of(Row r) => new() { Id = r.L("id"), Code = r.S("code"), Name = r.S("name"), Nid = r.S("nid"), Mobile = r.S("mobile"), Job = r.S("job"), Company = r.S("company"), InsNo = r.S("ins_no"), InsDate = r.S("ins_date"), Base = r.D("base"), Allow = r.D("allow"), Incr = r.D("incr"), Share = r.D("share"), Exempt = r.D("exempt"), Manual = r.B("manual") };
        static List<Ln> Load(Sess s, int y, int m) => Rs(s, MP, SL + " WHERE year=@y AND month=@m ORDER BY id", ("y", (long)y), ("m", (long)m)).Select(Of).ToList();
        public static List<Ln> Lines(int y, int m) { using var s = new Sess(); return Load(s, y, m); }
        static (string, object?)[] Vals(int y, int m, Ln l, string user) => new (string, object?)[] { ("year", (long)y), ("month", (long)m), ("code", Cut(l.Code, 30)), ("name", Cut(l.Name, 200)), ("national_id", Cut(l.Nid, 20)), ("mobile", Cut(l.Mobile, 20)), ("ins_job", Cut(l.Job, 150)), ("company", Cut(l.Company, 150)), ("ins_no", Cut(l.InsNo, 20)), ("ins_date", Cut(l.InsDate, 10)), ("base", l.Base), ("allowances", l.Allow), ("increments", l.Incr), ("emp_share", l.Share), ("exemption", l.Exempt), ("manual", l.Manual), ("by_user", Cut(user, 60)), ("at", DateTime.Now) };
        static void Put(Sess s, int y, int m, Ln l, string user) { var v = Vals(y, m, l, user); if (l.Id == 0) s.Insert("paytax_lines", v); else s.Exec("UPDATE paytax_lines SET " + string.Join(",", v.Select(x => $"[{x.Item1}]=@{x.Item1}")) + " WHERE id=@id_", v.Append(("id_", l.Id)).ToArray()); }
        static void Chk() { if (!Ed) throw new FinError("مالكش صلاحية على ملف الضريبة"); } static string In(IEnumerable<long> l) => "(" + string.Join(",", l.DefaultIfEmpty(-1)) + ")";
        static string Digits(string t) { t = T(t); return t.EndsWith(".0") ? t[..^2] : t; } static string Mob(string t) { t = Digits(t).Replace(" ", "").Replace("-", ""); return t.Length == 10 && t[0] == '1' ? "0" + t : t; }
        public static void Save(int y, int m, Ln l, string user)
        {
            Chk(); l.Code = T(l.Code); l.Name = T(l.Name); l.Mobile = Mob(l.Mobile); if (l.Code == "" || l.Name == "") throw new FinError("الكود والاسم إجباري"); if (l.Base <= 0) throw new FinError("اكتب الأجر الأساسي التأميني"); using var s = new Sess(true);
            if (s.One("SELECT MIN(name) FROM paytax_lines WHERE year=@y AND month=@m AND code=@c AND id<>@i", ("y", (long)y), ("m", (long)m), ("c", l.Code), ("i", l.Id)) is string dup) throw new FinError($"الكود {l.Code} موجود في الشهر ده باسم: {dup}"); Put(s, y, m, l, user); s.Commit(); Audit("ملف ضريبة المرتبات: " + (l.Id == 0 ? "إضافة" : "تعديل"), $"{m}/{y} — {l.Code}", $"{l.Name} — تأميني {l.Base:N2}", user);
        }
        public static int Delete(IEnumerable<long> ids, string user) { Chk(); var l = ids.ToList(); if (l.Count == 0) return 0; using var s = new Sess(true); string c = string.Join("، ", s.All("SELECT code FROM paytax_lines WHERE id IN " + In(l), r => r.Str(0)).Take(20)); int n = s.Exec("DELETE FROM paytax_lines WHERE id IN " + In(l)); s.Commit(); Audit("ملف ضريبة المرتبات: شيل", $"{n} موظف", c, user); return n; }
        public static (double Share, double Exempt) Rates(int y, int m) => (Hd.InsRate(y, m).E, DefExempt);
        /// <summary>شهر جديد = نسخة من شهر قبله، وحصة العامل بنسبة التأمينات بتاعة الشهر الجديد.</summary>
        public static int CopyFrom(int y, int m, int y0, int m0, string user)
        {
            Chk(); using var s = new Sess(true); if (s.Num("SELECT COUNT(*) FROM paytax_lines WHERE year=@y AND month=@m", ("y", (long)y), ("m", (long)m)) > 0) throw new FinError("الشهر ده فيه بيانات — امسحها الأول لو عايز تنسخ من جديد"); var l = Load(s, y0, m0); if (l.Count == 0) throw new FinError($"شهر {m0}/{y0} فاضي"); double a = Hd.InsRate(y0, m0).E, b = Hd.InsRate(y, m).E;
            foreach (var x in l) { x.Id = 0; if (Math.Abs(a - b) > 1e-9) x.Share = x.Base * b; Put(s, y, m, x, user); } s.Commit(); Audit("ملف ضريبة المرتبات: نسخ شهر", $"{m0}/{y0} → {m}/{y}", $"{l.Count} موظف", user); return l.Count;
        }
        public static readonly string[] Head = { "الكود", "الاسم", "الرقم القومى", "رقم الموبيل", "الوظيفة بالتامينات", "اسم الجهة", "الرقم التامينى", "تاريخ الالتحاق بالتامينات محول", "الاجر الاساسى التامينى", "البدلات", "العلاوات", "حصة العامل", "اعفاء شخصى" };
        /// <summary>استيراد شيت «تجميع بيانات الضرائب» زي ما هو. الشهر بيبقى زي الشيت بالظبط: اللي مش في الملف بيتشال.</summary>
        public static ImpResult Import(string path, bool apply, int y, int m)
        {
            Chk(); var o = new ImpResult(); using var s = new Sess(true); var old = Load(s, y, m).GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.First()); var seen = new HashSet<string>(); double rate = Hd.InsRate(y, m).E; var todo = new List<Ln>(); var data = ReadRows(path, Head);
            if (data.Count > 0 && data.All(r => r.Pick("الاجر الاساسى التامينى", "الأجر الأساسي التأميني") == null) && data.Any(r => r.Pick("العلاوات", "العلاوة") != null))
            {   // ملف فيه الكود والعلاوات بس: بيحدّث العلاوات والباقي زي ما هو
                foreach (var r in data) { string c = Digits(r.T("الكود", "كود الموظف")); if (r.Pick("العلاوات", "العلاوة") is not { } v || c == "") continue; if (!old.TryGetValue(c, out var w)) { o.Errors.Add($"سطر {r.N}: الكود {c} مش في الشهر"); continue; } double x = ToNumber(v); if (x < 0) { o.Errors.Add($"سطر {r.N}: العلاوة بالسالب ({w.Name})"); continue; } o.Updated++; if (o.Preview.Count < 500) o.Preview.Add($"✎ {c} — {w.Name} — علاوات {x:N2}"); if (apply) s.Exec("UPDATE paytax_lines SET increments=@v WHERE id=@i", ("v", x), ("i", w.Id)); }
                if (apply) { s.Commit(); Audit("ملف ضريبة المرتبات: استيراد علاوات", $"{m}/{y}", $"{o.Updated} موظف", Session.Name); } return o;
            }
            foreach (var r in ReadRows(path, Head))
            {
                string c = Digits(r.T("الكود", "كود الموظف")), n = r.T("الاسم", "اسم الموظف"); if (c == "" && n == "") continue; if (c == "" || n == "") { o.Errors.Add($"سطر {r.N}: الكود أو الاسم فاضي ({c}{n})"); continue; } if (!seen.Add(c)) { o.Errors.Add($"سطر {r.N}: الكود {c} مكرر ({n})"); continue; } double bs = r.F("الاجر الاساسى التامينى", "الأجر الأساسي التأميني"); if (bs <= 0) { o.Errors.Add($"سطر {r.N}: الأجر التأميني فاضي ({n})"); continue; }
                double Or(double d, params string[] k) => r.Pick(k) is { } v ? ToNumber(v) : d; string dt = Digits(r.T("تاريخ الالتحاق بالتامينات محول")); if (dt == "" && r.Pick("تاريخ الالتحاق بالتامينات") is { } dv) dt = Dy(dv).ToString("yyyyMMdd");
                var l = new Ln { Code = c, Name = n, Nid = Digits(r.T("الرقم القومى", "الرقم القومي")), Mobile = Mob(r.T("رقم الموبيل", "الموبيل", "رقم التليفون")), Job = r.T("الوظيفة بالتامينات", "الوظيفة"), Company = r.T("اسم الجهة", "اسم الجهة/الفرع"), InsNo = Digits(r.T("الرقم التامينى", "الرقم التأمينى")), InsDate = dt, Base = bs, Allow = Or(bs * AllowPct, "البدلات"), Incr = Or(0, "العلاوات"), Share = Or(bs * rate, "حصة العامل"), Exempt = Or(DefExempt, "اعفاء شخصى") };
                if (old.TryGetValue(c, out var w)) { l.Id = w.Id; l.Manual = w.Manual; o.Updated++; } else o.New++; todo.Add(l); if (o.Preview.Count < 500) o.Preview.Add($"{(l.Id != 0 ? "✎" : "＋")} {c} — {n} — تأميني {bs:N2} — ضريبة {l.Tax:N2}");
            }
            var gone = todo.Count == 0 ? new() : old.Values.Where(x => !seen.Contains(x.Code)).ToList(); if (gone.Count > 0) o.Preview.Insert(0, $"🗑 هيتشال من الشهر {gone.Count} موظف مش في الملف: {string.Join("، ", gone.Take(10).Select(x => x.Name))}"); o.Preview.Insert(0, $"الإجمالي: {todo.Count:N0} موظف — ضريبة {todo.Sum(x => x.Tax):N2} — مساهمة تكافلية {todo.Sum(x => x.Solid):N2}");
            // التسكين بيتكمّل من الشيت: الخانات الفاضية بس (تاريخ ورقم ووظيفة التأمينات)
            int fill = 0; var em = Rs(s, "id:i code no job idt:d", "SELECT id,code,insurance_no,insurance_job,insurance_date FROM employees").GroupBy(r => r.S("code")).ToDictionary(g => g.Key, g => g.Last());
            foreach (var l in todo) { if (!em.TryGetValue(l.Code, out var e)) continue; var set = new List<(string, object?)>(); if (e.Dt("idt") == null && DateOnly.TryParseExact(l.InsDate, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dd)) set.Add(("insurance_date", dd)); if (T(e.S("no")) == "" && l.InsNo != "") set.Add(("insurance_no", l.InsNo)); if (T(e.S("job")) == "" && l.Job != "") set.Add(("insurance_job", Cut(l.Job, 160))); if (set.Count == 0) continue; fill++; if (apply) s.Exec("UPDATE employees SET " + string.Join(",", set.Select(x => $"{x.Item1}=@{x.Item1}")) + " WHERE id=@id", set.Append(("id", e.L("id"))).ToArray()); }
            if (fill > 0) o.Preview.Insert(1, $"📋 وهيكمّل في التسكين بيانات التأمينات الفاضية (التاريخ / الرقم / الوظيفة) لـ {fill:N0} موظف");
            if (apply) { foreach (var l in todo) Put(s, y, m, l, Session.Name); foreach (var ch in gone.Chunk(500)) s.Exec("DELETE FROM paytax_lines WHERE id IN " + In(ch.Select(x => x.Id))); s.Commit(); Audit("ملف ضريبة المرتبات: استيراد", $"{m}/{y}", $"{todo.Count} موظف", Session.Name); } return o;
        }
        // ------------------------------------------------------------------ الجلب من التسكين
        public sealed class FetchRes { public int New, Updated; public List<string> Gone = new(); public List<(string Code, string Name, string Why)> Skip = new(); public List<Ln> Lines = new(); }
        /// <summary>البيانات من دليل الموظفين، والأجر التأميني من مرتب الشهر (ولو مفيش: من إجمالي الدخل). من غير المعاش واللي مالوش مبلغ تأميني. المضاف بالإيد والعلاوات المكتوبة بيفضلوا.</summary>
        public static FetchRes Fetch(int y, int m, bool apply, string user)
        {
            Chk(); var o = new FetchRes(); using var s = new Sess(true); double rate = Hd.InsRate(y, m).E; var day = new DateOnly(y, m, 1); var cur = Load(s, y, m); var by = cur.GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.First());
            var prev = new Dictionary<string, Ln>(); foreach (var r in Rs(s, MP, SL + " WHERE year*100+month<@p ORDER BY year,month,id", ("p", (long)(y * 100 + m)))) prev[r.S("code")] = Of(r); string co = cur.Select(x => x.Company).Concat(prev.Values.Select(x => x.Company)).FirstOrDefault(x => x != "") ?? Setting("company_name_ar");
            var pay = s.All("SELECT employee_id,taminat FROM payroll_entries WHERE year=@y AND month=@m", r => (r.Lng(0), r.Dbl(1)), ("y", (long)y), ("m", (long)m)).GroupBy(x => x.Item1).ToDictionary(g => g.Key, g => g.Last().Item2); var inc = s.All("SELECT employee_id,value FROM employee_income_values WHERE field_key=@k", r => (r.Lng(0), r.Dbl(1)), ("k", "ins_base")).GroupBy(x => x.Item1).ToDictionary(g => g.Key, g => g.Last().Item2);
            var emps = Rs(s, "id:i code name nid ins_no ins_job mobile idt:d", "SELECT id,code,name,national_id,insurance_no,insurance_job,mobile,insurance_date FROM employees WHERE status<>@s ORDER BY code", ("s", "suspended_final")); var got = new HashSet<string>();
            foreach (var e in emps)
            {
                string c = e.S("code"); if (by.TryGetValue(c, out var was) && was.Manual) { got.Add(c); continue; } double b = pay.GetValueOrDefault(e.L("id")); if (b <= 0) b = inc.GetValueOrDefault(e.L("id")); if (b <= 0) { o.Skip.Add((c, e.S("name"), "مالوش مبلغ تأميني")); continue; } if (Hd.PensionOn(e.S("nid")) is { } pd && pd <= day) { o.Skip.Add((c, e.S("name"), $"معاش من {pd:dd/MM/yyyy}")); continue; }
                var p = was ?? prev.GetValueOrDefault(c); string Or(string v, string? z) => T(v) != "" ? T(v) : z ?? ""; bool own = p != null && Math.Abs(p.Base - b) < .005 && Math.Abs(p.Allow - p.Base * AllowPct) > .011;      // بدلات مكتوبة بالإيد (زي الحد الأقصى = صفر)
                var l = new Ln { Id = was?.Id ?? 0, Code = c, Name = T(e.S("name")), Nid = Digits(Or(e.S("nid"), p?.Nid)), Mobile = Mob(Or(e.S("mobile"), p?.Mobile)), Job = Or(e.S("ins_job"), p?.Job), InsNo = Digits(Or(e.S("ins_no"), p?.InsNo)), InsDate = e.Dt("idt") is { } id_ ? id_.ToString("yyyyMMdd") : p?.InsDate ?? "", Company = p?.Company is { Length: > 0 } pc ? pc : co, Base = b, Allow = own ? p!.Allow : b * AllowPct, Incr = was?.Incr ?? 0, Share = b * rate, Exempt = p?.Exempt is > 0 and var x ? x : DefExempt };
                if (got.Add(c)) { o.Lines.Add(l); if (was == null) o.New++; else o.Updated++; }
            }
            var gone = cur.Where(x => !x.Manual && !got.Contains(x.Code)).ToList(); o.Gone = gone.Select(x => $"{x.Code} — {x.Name}").ToList(); if (!apply) return o; if (o.Lines.Count == 0) throw new FinError("مفيش موظفين ليهم مبلغ تأميني في المرتب ولا في إجمالي الدخل");
            foreach (var l in o.Lines) Put(s, y, m, l, user); foreach (var ch in gone.Chunk(500)) s.Exec("DELETE FROM paytax_lines WHERE id IN " + In(ch.Select(x => x.Id))); s.Commit(); Audit("ملف ضريبة المرتبات: جلب من التسكين", $"{m}/{y}", $"{o.New} جديد، {o.Updated} اتحدّث، {gone.Count} اتشال", user); return o;
        }
        public static int SetIncr(IEnumerable<long> ids, double v, string user) { Chk(); if (v < 0) throw new FinError("العلاوة ماينفعش بالسالب"); var l = ids.ToList(); using var s = new Sess(true); int n = s.Exec("UPDATE paytax_lines SET increments=@v WHERE id IN " + In(l), ("v", v)); s.Commit(); Audit("ملف ضريبة المرتبات: علاوات", $"{n} موظف", $"{v:N2}", user); return n; }
        /// <summary>شيت «تجميع بيانات الضرائب» بنفس أعمدته ومعادلاته حية (الشامل، البدلات، حصة العامل، الوعاء، الضريبة، التكافلية).</summary>
        public static void ExportSheet(string path, int y, int m)
        {
            var l = Lines(y, m); if (l.Count == 0) throw new FinError("الشهر فاضي"); using var wb = new XLWorkbook(); var ws = wb.AddWorksheet(Hd.ArMonths[m]); ws.RightToLeft = true; double rate = Hd.InsRate(y, m).E; string rt = (rate * 100).ToString("0.###", CultureInfo.InvariantCulture); string[] h = { "العدد", "الكود", "الاسم", "الرقم القومى", "رقم الموبيل", "الوظيفة بالتامينات", "اسم الجهة", "الرقم التامينى", "تاريخ الالتحاق بالتامينات", "تاريخ الالتحاق بالتامينات محول", "عدد الرقم القومى", "عدد الرقم الموبيل", "عدد الاسماء", "الاجر الاساسى التامينى", "الاجر الشامل", "البدلات", "العلاوات", "حصة العامل", "اعفاء شخصى", "صافى الدخل", "وعاء الضريبة", "الضريبة السنوية", "الضريبة الشهرية", "مساهمة تكافلية" };
            for (int c = 0; c < h.Length; c++) { ws.Cell(1, c + 1).SetValue(h[c]); ws.Column(c + 1).Width = c is 2 or 5 ? 30 : 16; } Head(ws, h.Length, "#5B21B6");
            for (int i = 0; i < l.Count; i++)
            {
                var x = l[i]; int r = i + 2; void V(string k, string v) { var c = ws.Cell(k + r); c.Style.NumberFormat.Format = "@"; c.SetValue(v); } void Fx(string k, string f) => ws.Cell(k + r).FormulaA1 = f; Fx("A", $"SUBTOTAL(3,$B$2:B{r})"); V("B", x.Code); V("C", x.Name); V("D", x.Nid); V("E", x.Mobile); V("F", x.Job); V("G", x.Company); V("H", x.InsNo); if (DateTime.TryParseExact(x.InsDate, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) { ws.Cell("I" + r).SetValue(d); ws.Cell("I" + r).Style.NumberFormat.Format = "yyyy-mm-dd"; } V("J", x.InsDate); Fx("K", $"LEN(D{r})"); Fx("L", $"LEN(E{r})"); Fx("M", $"LEN(TRIM(C{r}))-LEN(SUBSTITUTE(C{r},\" \",\"\"))+1");
                ws.Cell("N" + r).SetValue(x.Base); Fx("O", $"N{r}+P{r}"); if (Math.Abs(x.Allow - x.Base * AllowPct) < .011) Fx("P", $"N{r}*30%"); else ws.Cell("P" + r).SetValue(x.Allow); ws.Cell("Q" + r).SetValue(x.Incr); if (Math.Abs(x.Share - x.Base * rate) < .011) Fx("R", $"N{r}*{rt}/100"); else ws.Cell("R" + r).SetValue(x.Share); ws.Cell("S" + r).SetValue(x.Exempt); Fx("T", $"(O{r}-R{r}-S{r})*12"); Fx("U", $"T{r}");
                Fx("V", $"IF(U{r}<=40000,0,IF(U{r}<=55000,(U{r}-40000)*10%,IF(U{r}<=70000,(U{r}-55000)*15%+1500,IF(U{r}<=200000,(U{r}-70000)*20%+3750,IF(U{r}<=400000,(U{r}-200000)*22.5%+29750,IF(U{r}<=1200000,(U{r}-400000)*25%+74750+IF(U{r}>900000,15250,IF(U{r}>800000,10250,IF(U{r}>700000,6750,IF(U{r}>600000,4000,0)))),(U{r}-1200000)*27.5%+300000))))))"); Fx("W", $"V{r}/12"); Fx("X", $"(O{r}+Q{r})*0.0005");
            }
            int e = l.Count + 2; foreach (var c in "NOPQRSTUVWX") { ws.Cell($"{c}{e}").FormulaA1 = $"SUM({c}2:{c}{e - 1})"; ws.Cell($"{c}{e}").Style.Font.Bold = true; } ws.Range($"N2:X{e}").Style.NumberFormat.Format = "#,##0.00"; wb.SaveAs(path); Audit("تصدير ملف ضريبة المرتبات", $"{m}/{y} — شيت بالمعادلات", $"{l.Count} موظف", Session.Name);
        }
        /// <summary>اللي المنظومة بترفضه أو محتاج مراجعة قبل الرفع: (الكود، الاسم، المشكلة).</summary>
        public static List<Row> Issues(List<Ln> l)
        {
            var o = new List<Row>(); var dn = l.GroupBy(x => x.Nid).Where(g => g.Key != "" && g.Count() > 1).Select(g => g.Key).ToHashSet(); var di = l.GroupBy(x => x.InsNo).Where(g => g.Key != "" && g.Count() > 1).Select(g => g.Key).ToHashSet();
            foreach (var x in l) { void A(string t) => o.Add(new Row { ["id"] = x.Id, ["code"] = x.Code, ["name"] = x.Name, ["err"] = t }); if (x.Nid.Length != 14 || !x.Nid.All(char.IsDigit)) A(x.Nid == "" ? "الرقم القومي فاضي" : $"الرقم القومي {x.Nid.Length} رقم — المفروض 14"); else if (dn.Contains(x.Nid)) A("الرقم القومي مكرر مع موظف تاني"); if (x.Mobile.Length != 11 || !x.Mobile.StartsWith("01")) A(x.Mobile == "" ? "الموبايل فاضي" : $"الموبايل «{x.Mobile}» مش 11 رقم يبدأ بـ01"); if (x.InsNo == "") A("الرقم التأميني فاضي"); else if (di.Contains(x.InsNo)) A("الرقم التأميني مكرر"); if (!DateOnly.TryParseExact(x.InsDate, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) A("تاريخ الالتحاق بالتأمينات مش مظبوط"); if (x.Job == "") A("الوظيفة بالتأمينات فاضية"); if (x.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 4) A("الاسم أقل من رباعي"); if (x.Base <= 0) A("الأجر التأميني صفر"); }
            return o;
        }
        /** الرقم التأميني من غير أصفار في الأول: زي الملف اللي المنظومة قبلته من المستخدم */ static Dictionary<string, object> Cells(Ln x) => new() { ["EI010"] = x.Code, ["EI015"] = x.Name, ["EI020"] = "01", ["EI025"] = x.Nid, ["EI030"] = x.Mobile, ["EI045"] = x.Job, ["EI055"] = x.Company, ["EI060"] = "01", ["EI130"] = "30", ["EI070"] = "01", ["EI075"] = x.InsNo.TrimStart('0'), ["EI080"] = x.InsDate, ["EI100"] = x.Gross, ["EI105"] = x.Allow, ["EI115"] = "02", ["DTE160"] = x.Gross, ["DTE180"] = x.Incr };
        static string Num(double v) => v.ToString("G10", CultureInfo.InvariantCulture); static string Q(string t) => t.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + t.Replace("\"", "\"\"") + "\"" : t;
        /// <summary>الـCSV اللي بيترفع على المنظومة: 95 خانة بأكوادها، UTF-8.</summary>
        public static string Csv(List<Ln> l) { var b = new StringBuilder(); b.Append(string.Join(",", Cols.Select(c => c[0]))).Append("\r\n"); foreach (var x in l) { var v = Cells(x); b.Append(string.Join(",", Cols.Select(c => v.TryGetValue(c[0], out var z) ? z is double d ? Num(d) : Q((string)z) : ""))).Append("\r\n"); } return b.ToString(); }
        public static void ExportCsv(string path, int y, int m) { var l = Lines(y, m); if (l.Count == 0) throw new FinError("الشهر فاضي"); File.WriteAllText(path, Csv(l), new UTF8Encoding(true)); Audit("تصدير ملف ضريبة المرتبات", $"{m}/{y} — CSV", $"{l.Count} موظف", Session.Name); }
        public static void ExportTemplate(string path, int y, int m)
        {
            var l = Lines(y, m); if (l.Count == 0) throw new FinError("الشهر فاضي"); using var wb = new XLWorkbook(); var ws = wb.AddWorksheet("نموذج القطاع الخاص"); ws.RightToLeft = true; for (int c = 0; c < Cols.Length; c++) { ws.Cell(1, c + 1).SetValue(Cols[c][1]); ws.Cell(2, c + 1).SetValue(Cols[c][0]); ws.Column(c + 1).Width = 16; } Head_(ws); var ix = Cols.Select((c, i) => (c[0], i)).ToDictionary(x => x.Item1, x => x.i + 1);
            for (int i = 0; i < l.Count; i++) foreach (var (k, v) in Cells(l[i])) { var x = ws.Cell(i + 3, ix[k]); if (v is double d) x.SetValue(d); else { x.Style.NumberFormat.Format = "@"; x.SetValue((string)v); } } ws.SheetView.FreezeRows(2); wb.SaveAs(path); Audit("تصدير ملف ضريبة المرتبات", $"{m}/{y} — نموذج القطاع الخاص", $"{l.Count} موظف", Session.Name);
        }
        static void Head_(IXLWorksheet ws) { var h = ws.Range(1, 1, 2, Cols.Length); h.Style.Font.Bold = true; h.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center; h.Style.Alignment.WrapText = true; h.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0"); }
        // المطالبتين اللي المنظومة بتطلّعهم بعد الرفع
        static string CK(int y, int m) => $"paytax_claim_{y}_{m}";
        public static (string TaxNo, double Tax, string SolNo, double Sol) Claim(int y, int m) { try { string v = Setting(CK(y, m)); if (v != "") { var j = JsonDocument.Parse(v).RootElement; return (j.GetProperty("tn").GetString() ?? "", j.GetProperty("t").GetDouble(), j.GetProperty("sn").GetString() ?? "", j.GetProperty("s").GetDouble()); } } catch (Exception e) when (e is JsonException or KeyNotFoundException) { } return ("", 0, "", 0); }
        public static void SetClaim(int y, int m, string tn, double t, string sn, double s, string user) { Chk(); SetSetting(CK(y, m), JsonSerializer.Serialize(new { tn = T(tn), t, sn = T(sn), s })); Audit("مطالبة ضريبة المرتبات", $"{m}/{y}", $"ضريبة {T(tn)}: {t:N2} — تكافلية {T(sn)}: {s:N2}", user); }
    }
}
