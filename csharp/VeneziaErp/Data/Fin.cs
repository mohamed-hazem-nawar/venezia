using System.Data.Common;
using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace VeneziaErp.Data;

/// <summary>صف بيانات بأسماء أعمدة — نظير dict اللي بترجّعه دوال finance.py.</summary>
public sealed class Row : Dictionary<string, object?>
{
    public string S(string k) => TryGetValue(k, out var v) && v != null ? (v is DateOnly d ? d.ToString("dd/MM/yyyy") : Convert.ToString(v, CultureInfo.InvariantCulture) ?? "") : "";
    public double D(string k) => TryGetValue(k, out var v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : 0;
    public long L(string k) => TryGetValue(k, out var v) && v != null ? Convert.ToInt64(v, CultureInfo.InvariantCulture) : 0;
    public bool B(string k) => TryGetValue(k, out var v) && v is bool b && b;
    public DateOnly? Dt(string k) => TryGetValue(k, out var v) ? v as DateOnly? : null;
}

/// <summary>رسالة غلط للمستخدم — نظير ValueError.</summary>
public static partial class Fin { /// <summary>نص تاريخ متخزّن (سنة-شهر-يوم) ← يوم/شهر/سنة للعرض.</summary>
    public static string Dm(string? s) => System.Text.RegularExpressions.Regex.Replace(s ?? "", @"\b(\d{4})[-/](\d{2})[-/](\d{2})\b", "$3/$2/$1"); }
public class FinError : Exception { public FinError(string m) : base(m) { } }

/// <summary>
/// منطق المالية — نقل finance.py + collections.py + suppliers.py + form41.py سطر بسطر (نفس المعادلات والترقيم والحالات).
/// كل القيم والنصوص بتتبعت parameters عشان تشتغل صح على SQLite وعلى SQL Server.
/// </summary>
public static partial class Fin
{
    // ------------------------------------------------------------------ أدوات
    /// <summary>round(x, 2) بتاعة بايثون بالظبط (على القيمة الثنائية الحقيقية، والنص للزوجي).</summary>
    public static double R(double x)
    {
        if (x * 8 == Math.Floor(x * 8) && Math.Abs(x) < 1e14) return Math.Round(x, 2, MidpointRounding.ToEven);
        return double.Parse(x.ToString("F2", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }
    /// <summary>services.r2 — Decimal ROUND_HALF_UP.</summary>
    public static double R2(double x) => (double)Math.Round(decimal.Parse(x.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture), 2, MidpointRounding.AwayFromZero);
    static double R3(double x) => double.Parse(x.ToString("F3", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    static string T(string? s) => (s ?? "").Trim();
    static string Cut(string s, int n) => s.Length <= n ? s : s[..n];
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);
    public static string M(double v) => v.ToString("N2", CultureInfo.InvariantCulture);

    static object P(object? v) => v switch
    {
        null => DBNull.Value,
        DateOnly d => Db.IsMssql ? d.ToDateTime(TimeOnly.MinValue) : d.ToString("yyyy-MM-dd"),
        DateTime t => Db.IsMssql ? t : t.ToString("yyyy-MM-dd HH:mm:ss.ffffff"),
        bool b => b ? 1 : 0,
        _ => v
    };

    /// <summary>جلسة قاعدة (اتصال + حركة) — كل أمر بياخد الـ transaction صراحة (SqlClient بيشترط كده).</summary>
    public sealed class Sess : IDisposable
    {
        readonly DbConnection _c = Db.Open(); DbTransaction? _t;
        public Sess(bool write = false) { if (write) _t = _c.BeginTransaction(); }
        DbCommand Cmd(string sql, (string, object?)[] ps)
        {
            var cmd = _c.CreateCommand(); cmd.CommandText = sql; cmd.Transaction = _t;
            foreach (var (k, v) in ps) { var p = cmd.CreateParameter(); p.ParameterName = "@" + k; p.Value = P(v); cmd.Parameters.Add(p); }
            return cmd;
        }
        public List<TR> All<TR>(string sql, Func<DbDataReader, TR> map, params (string, object?)[] ps)
        { using var cmd = Cmd(sql, ps); using var r = cmd.ExecuteReader(); var o = new List<TR>(); while (r.Read()) o.Add(map(r)); return o; }
        public object? One(string sql, params (string, object?)[] ps) { using var cmd = Cmd(sql, ps); var v = cmd.ExecuteScalar(); return v is DBNull ? null : v; }
        public double Num(string sql, params (string, object?)[] ps) => Convert.ToDouble(One(sql, ps) ?? 0.0, CultureInfo.InvariantCulture);
        public int Exec(string sql, params (string, object?)[] ps) { using var cmd = Cmd(sql, ps); return cmd.ExecuteNonQuery(); }
        /// <summary>إدخال صف كامل بكل أعمدته (جداول SQL Server أعمدتها NOT NULL) ويرجّع الـ id.</summary>
        public long Insert(string table, params (string, object?)[] v)
        {
            Inserted?.Invoke(table, v.Select(x => x.Item1).ToArray());
            return Convert.ToInt64(One($"INSERT INTO {table}({string.Join(",", v.Select(x => $"[{x.Item1}]"))}) VALUES({string.Join(",", v.Select(x => "@" + x.Item1))});" + Db.LastIdSql(), v));
        }
        public void Commit() { _t?.Commit(); _t?.Dispose(); _t = null; }
        public void Dispose() { _t?.Dispose(); _c.Dispose(); }
    }
    internal static Action<string, string[]>? Inserted;   // للاختبار: نتأكد إن كل عمود NOT NULL بيتبعت

    /// <summary>تكملة آخر الاستعلام بحد أقصى للصفوف — TOP في SQL Server وLIMIT في SQLite.</summary>
    static string Top(int n) => Db.IsMssql ? $" OFFSET 0 ROWS FETCH NEXT {n} ROWS ONLY" : $" LIMIT {n}";
    static DateOnly? Date(DbDataReader r, int i) => r.IsDBNull(i) ? null : DateOnly.TryParse(r.Str(i).Split(' ', 'T')[0], CultureInfo.InvariantCulture, out var d) ? d : null;
    static DateTime? Stamp(DbDataReader r, int i) => r.IsDBNull(i) ? null : r.GetValue(i) is DateTime t ? t : DateTime.TryParse(r.Str(i), CultureInfo.InvariantCulture, out var d) ? d : null;

    public static string Setting(string key, string def = "") { using var s = new Sess(); return s.One("SELECT value FROM settings WHERE [key]=@k", ("k", key)) is string v ? v : def; }
    /// <summary>دقايق الخمول قبل الخروج الأوتوماتيك (زي البايثون: فاضي/غلط = 60، صفر = مقفول).</summary>
    public static string IdleKey => $"idle_user_{Session.Current?.Id}";
    /// <summary>اختيار المستخدم نفسه من «الملف الشخصي» الأول، ولو مااختارش يبقى إعداد البرنامج. 0 = مايقفلش (للمدير بس).</summary>
    public static int IdleMinutes() { try { if (Session.Current is { } u) { if (int.TryParse(Setting(IdleKey), out var m) && (m > 0 || u.IsAdmin)) return m; if (u.IsAdmin) return 0; } } catch { } return IdleDefault(); }
    public static void SetMyIdle(string v) { if (Session.Current is not { } u) return; if (v != "" && (!int.TryParse(v, out var m) || m < 0 || m > 720)) throw new FinError("اختار مدة من القايمة"); if (v == "0" && !u.IsAdmin) throw new FinError("«مايقفلش» للمدير بس"); SetSetting(IdleKey, v); Audit("مدة القفل التلقائي", u.Username, v == "" ? "زي إعداد البرنامج" : v == "0" ? "مايقفلش" : v + " دقيقة", u.Username); }
    public static int IdleDefault() { try { var v = Setting("idle_logout_min", "120"); return v == "" ? 120 : int.TryParse(v, out var m) ? m : 120; } catch { return 120; } }
    public static void SetSetting(string key, string value) { using var s = new Sess(true); PutSetting(s, key, value); s.Commit(); }
    static void PutSetting(Sess s, string key, string value)
    { if (s.Exec("UPDATE settings SET value=@v WHERE [key]=@k", ("v", value), ("k", key)) == 0) s.Exec("INSERT INTO settings([key],value) VALUES(@k,@v)", ("k", key), ("v", value)); }
    static string Pref(Sess s, string key, string def) => s.One("SELECT value FROM settings WHERE [key]=@k", ("k", key)) is string v && v.Trim().Length > 0 ? v.Trim() : def;

    // ---- اتنين فاتحين نفس السجل: التاني مايحفظش فوق تعديل الأول من غير ما يعرف (طلب المستخدم 1-1-2027)
    static readonly Dictionary<string, (string Lines, string Fk, string Name)> SeenT = new() { ["permits"] = ("permit_lines", "permit_id", "number"), ["invoices"] = ("invoice_lines", "invoice_id", "number"), ["employees"] = ("", "", "code"), ["customers"] = ("", "", "name"), ["items"] = ("", "", "code") };
    /// <summary>بصمة السجل وسطوره وقت ما الفورم اتفتح.</summary>
    public static string Seen(string table, long id) { if (id == 0) return ""; using var s = new Sess(); return Stamp(s, table, id); }
    static string Stamp(Sess s, string table, long id)
    {
        var t = SeenT[table]; string R_(System.Data.Common.DbDataReader r) { var b = new System.Text.StringBuilder(); for (int i = 0; i < r.FieldCount; i++) b.Append(r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)).Append('\u001f'); return b.ToString(); }
        string x = string.Join("\n", s.All($"SELECT * FROM {table}{(Db.IsMssql ? " WITH (UPDLOCK, HOLDLOCK)" : "")} WHERE id=@i", R_, ("i", id))); if (t.Lines != "") x += "\n" + string.Join("\n", s.All($"SELECT * FROM {t.Lines} WHERE {t.Fk}=@i ORDER BY id", R_, ("i", id)));
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(x)));
    }
    /// <summary>جوه حركة الحفظ نفسها (السجل مقفول): لو اتغيّر بعد ما اتفتح، الحفظ بيقف والمستخدم بيعرف مين وإمتى.</summary>
    static void Same(Sess s, string table, long id, string? seen)
    {
        if (id == 0 || string.IsNullOrEmpty(seen) || Stamp(s, table, id) == seen) return; string nm = s.One($"SELECT {SeenT[table].Name} FROM {table} WHERE id=@i", ("i", id)) as string ?? ""; if (nm == "") throw new FinError("السجل ده اتمسح من جهاز تاني بعد ما فتحته.");
        var w = s.All("SELECT username,at FROM audit_log WHERE target=@t OR target LIKE @a ORDER BY id DESC" + Top(1), r => $"{r.Str(0)} الساعة {Stamp(r, 1):HH:mm}", ("t", nm), ("a", nm + " %")).FirstOrDefault();
        throw new FinError($"⚠ «{nm}» اتعدّل من جهاز تاني بعد ما فتحته{(w != null ? $" (آخر حركة: {w})" : "")}، فماتحفظش عشان تعديله مايضيعش. اقفل وافتحه تاني تشوف آخر تعديل، واكتب تعديلك عليه.");
    }

    /// <summary>db.next_number — عدّاد في settings مع قفل صفّه على SQL Server، وبيعدّي الأرقام المستخدمة.</summary>
    static string Next(Sess s, string table, string prefix, string key)
    {
        string hint = Db.IsMssql ? " WITH (UPDLOCK, HOLDLOCK)" : "";
        int n = int.TryParse(s.One($"SELECT value FROM settings{hint} WHERE [key]=@k", ("k", key)) as string, out var x) ? x : 1;
        while (s.One($"SELECT id FROM {table} WHERE number=@n", ("n", $"{prefix}-{n}")) != null) n++;
        PutSetting(s, key, (n + 1).ToString()); return $"{prefix}-{n}";
    }

    /// <summary>سجل باسورد تعديل الصنف / باسورد المعاينة والتصدير — بيتقرا من زرار «السجل» في الإعدادات.</summary>
    public static void PwLog(string key, string detail, string result, string target = "") => Audit(Adm.PwNames[key], target, detail, Session.Name, result);
    public static void Audit(string action, string target = "", string detail = "", string user = "", string result = "تم")
    {
        try
        {
            using var s = new Sess(true);
            s.Insert("audit_log", ("at", DateTime.Now), ("username", Cut(user, 60)), ("action", Cut(action, 80)), ("target", Cut(target, 200)), ("details", Cut(detail, 600)), ("result", result), ("computer", Environment.MachineName), ("ip", LocalIp()));
            s.Commit();
        }
        catch { /* السجل عمره ما يوقف الشغل — زي audit.log */ }
    }
    static string? _ip;
    static string LocalIp()
    {
        if (_ip != null) return _ip;
        try { using var k = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork, System.Net.Sockets.SocketType.Dgram, 0); k.Connect("10.255.255.255", 1); return _ip = (k.LocalEndPoint as System.Net.IPEndPoint)?.Address.ToString() ?? ""; }
        catch { return _ip = ""; }
    }

    /// <summary>شروط WHERE متجمّعة.</summary>
    sealed class W
    {
        readonly List<string> _w = new(); readonly List<(string, object?)> _p = new();
        public W And(string cond, params (string, object?)[] ps) { _w.Add(cond); _p.AddRange(ps); return this; }
        public W From(string col, DateOnly? d) => d == null ? this : And($"{col}>=@d1", ("d1", d));
        public W To(string col, DateOnly? d) => d == null ? this : And($"{col}<=@d2", ("d2", d));
/// <summary>بحث: أ/إ/آ = ا، ى = ي، ة = ه، والأرقام العربي = الإنجليزي (نفس FilterTable.Fold).</summary>
        int _lk;
        public W Like(string? q, params string[] cols)
        {
            string f = FilterTable.Fold(q), k = _lk == 0 ? "" : "_" + _lk; if (f == "") return this; _lk++; if (f.IndexOfAny(new[] { 'ا', 'ي', 'ه' }) < 0) return And("(" + string.Join(" OR ", cols.Select(c => $"{c} LIKE @q{k}")) + ")", ("q" + k, $"%{f}%"));
            var m = new[] { ("أ", "ا"), ("إ", "ا"), ("آ", "ا"), ("ى", "ي"), ("ة", "ه") }; var ps = m.SelectMany((x, i) => new[] { ($"qf{i}{k}", (object?)x.Item1), ($"qt{i}{k}", (object?)x.Item2) }).Append(("q" + k, $"%{f}%")).ToArray();
            string N(string c) { for (int i = 0; i < m.Length; i++) c = $"REPLACE({c},@qf{i}{k},@qt{i}{k})"; return c; } return And("(" + string.Join(" OR ", cols.Select(c => $"{N(c)} LIKE @q{k}")) + ")", ps);
        }
        public string Sql => _w.Count == 0 ? "" : " WHERE " + string.Join(" AND ", _w);
        public (string, object?)[] Ps => _p.ToArray();
    }

    // ------------------------------------------------------------------ التحصيل (collections.py)
    public static readonly string[] Methods = { "نقدي", "شيك", "تحويل بنكي", "إيداع بنكي" };
    public static readonly string[] ExpenseCats = { "كهرباء ومياه", "إيجار", "نقل وشحن", "صيانة", "مرتبات", "مصاريف إدارية", "عمولات", "ضرائب ورسوم", "دعاية وتسويق", "مشتريات نثرية", "بنزين وانتقالات", "أخرى" };

    public static string AddPayment(long customerId, double amount, string user = "", DateOnly? date = null, string method = "نقدي", string? reff = "", string? bank = "", DateOnly? due = null, string? notes = "")
    {
        amount = R(amount);
        if (amount <= 0) throw new FinError("اكتب المبلغ");
        if (!Methods.Contains(method)) throw new FinError("طريقة الدفع مش معروفة");
        if (method == "شيك" && T(reff) == "") throw new FinError("اكتب رقم الشيك");
        using var s = new Sess(true);
        if (s.One("SELECT kind FROM customers WHERE id=@i", ("i", customerId)) is not string kind) throw new FinError("اختار العميل"); string cn = s.One("SELECT name FROM customers WHERE id=@i", ("i", customerId)) as string ?? "";
        string num = Next(s, "payments", "RC", "rc_next");
        InsPayment(s, num, date ?? Today, customerId, amount, kind == "export" ? "USD" : "EGP", method, T(reff), T(bank), "", due, T(notes), user, method == "شيك" ? "تحت التحصيل" : "");
        s.Commit(); Audit("تحصيل من عميل", num, $"{cn} — {M(amount)} {(kind == "export" ? "$" : "ج.م")} — {method}", user); return num;
    }
    static long InsPayment(Sess s, string num, DateOnly date, long cid, double amount, string cur, string method, string reff, string bank, string account, DateOnly? due, string notes, string user, string state) =>
        s.Insert("payments", ("extra", ""), ("number", num), ("date", date), ("customer_id", cid), ("amount", amount), ("currency", cur), ("method", method), ("ref", reff), ("bank", bank), ("account", account),
            ("due_date", due), ("notes", notes), ("status", "مسجل"), ("cancel_reason", ""), ("check_state", state), ("created_by", user), ("created_at", DateTime.Now));

    static string Why(string reason, string user) => Cut($"{reason.Trim()} — {user} {DateTime.Now:dd/MM/yyyy HH:mm}", 200);
    public static string CancelPayment(long id, string reason, string user = "")
    {
        if (T(reason) == "") throw new FinError("اكتب سبب الإلغاء");
        using var s = new Sess(true);
        if ((s.One("SELECT status FROM payments WHERE id=@i", ("i", id)) as string ?? "ملغي") == "ملغي") throw new FinError("الإيصال ملغي بالفعل");
        var tp = s.All("SELECT p.number,c.name,p.amount,p.method,p.status FROM payments p JOIN customers c ON c.id=p.customer_id WHERE p.id=@i", r => (t: $"{r.Str(0)} — {r.Str(1)} — {M(r.Dbl(2))} {r.Str(3)}", st: r.Str(4)), ("i", id))[0]; Trash.Hidden(s, Trash.Cancel, Trash.FinSec, "إيصال تحصيل", tp.t, "payments", id, "status", tp.st, reason, user);
        s.Exec("UPDATE payments SET status=@st, cancel_reason=@r WHERE id=@i", ("st", "ملغي"), ("r", Why(reason, user)), ("i", id));
        var n = (string)s.One("SELECT number FROM payments WHERE id=@i", ("i", id))!; s.Commit(); Audit("إلغاء إيصال", n, T(reason), user); return n;
    }
    /// <summary>تليفون اتكتب في الإيصال وملف العميل فاضي: بيتحفظ في ملفه (المكتوب قبل كده مابيتغيّرش).</summary>
    public static void CustomerPhone(long id, string phone) { if (T(phone) == "" || T(phone).Any(char.IsLetter)) return; using var s = new Sess(true); s.Exec("UPDATE customers SET phone=@p WHERE id=@i AND COALESCE(phone,'')=''", ("p", T(phone)), ("i", id)); s.Commit(); }
    public static Row? PaymentByNumber(string number)
    {
        using var s = new Sess();
        return s.All(@"SELECT p.id,p.number,p.date,c.name,p.customer_id,p.amount,p.currency,p.method,p.ref,p.bank,p.due_date,p.notes,p.status,p.cancel_reason,p.created_by,c.phone
                       FROM payments p JOIN customers c ON c.id=p.customer_id WHERE p.number=@n", r => new Row { ["id"] = r.Lng(0), ["number"] = r.Str(1), ["date"] = Date(r, 2), ["customer"] = r.Str(3), ["customer_id"] = r.Lng(4), ["amount"] = r.Dbl(5), ["currency"] = r.Str(6),
            ["method"] = r.Str(7), ["ref"] = r.Str(8), ["bank"] = r.Str(9), ["due"] = Date(r, 10), ["notes"] = r.Str(11), ["status"] = r.Str(12), ["cancel"] = r.Str(13), ["by"] = r.Str(14), ["phone"] = r.Str(15) }, ("n", number)).FirstOrDefault();
    }

    // ------------------------------------------------------------------ الشيكات
    public static List<Row> Checks(string state = "", DateOnly? d1 = null, DateOnly? d2 = null, string q = "")
    {
        var w = new W().And("p.method=@m", ("m", "شيك")).From("p.due_date", d1).To("p.due_date", d2).Like(q, "p.ref", "c.name", "p.bank");
        using var s = new Sess();
        var rows = s.All("SELECT p.id,p.number,c.name,p.customer_id,p.amount,p.currency,p.ref,p.bank,p.due_date,p.date,p.check_state,p.status,p.notes FROM payments p JOIN customers c ON c.id=p.customer_id" + w.Sql + " ORDER BY p.due_date,p.id", r =>
        {
            string cs = r.Str(10) != "" ? r.Str(10) : r.Str(11) == "ملغي" ? "مرتد" : "تحت التحصيل"; var due = Date(r, 8);
            return new Row { ["id"] = r.Lng(0), ["number"] = r.Str(1), ["customer"] = r.Str(2), ["customer_id"] = r.Lng(3), ["amount"] = r.Dbl(4), ["currency"] = r.Str(5), ["ref"] = r.Str(6), ["bank"] = r.Str(7), ["due"] = due, ["date"] = Date(r, 9),
                ["state"] = cs, ["days"] = due == null ? null : due.Value.DayNumber - Today.DayNumber, ["notes"] = r.Str(12) };
        }, w.Ps);
        string want = state switch { "due" => "تحت التحصيل", "cashed" => "محصّل", "bounced" => "مرتد", _ => "" };
        return want == "" ? rows : rows.Where(r => r.S("state") == want).ToList();
    }
    public static void SetCheck(long id, string state, string user = "", string reason = "")
    {
        string num;
        using (var s = new Sess())
        {
            var p = s.All("SELECT method,status,number FROM payments WHERE id=@i", r => (m: r.Str(0), st: r.Str(1), n: r.Str(2)), ("i", id)).FirstOrDefault();
            if (p.m != "شيك") throw new FinError("مش شيك");
            if (p.st == "ملغي") throw new FinError("الشيك ملغي");
            num = p.n;
        }
        if (state == "مرتد") CancelPayment(id, T(reason) == "" ? "شيك مرتد" : reason, user);
        using (var s = new Sess(true)) { s.Exec("UPDATE payments SET check_state=@c WHERE id=@i", ("c", state), ("i", id)); s.Commit(); }
        Audit($"شيك {state}", num, state == "مرتد" ? reason : "", user);
    }
    public static (double DueAmount, int Overdue, int Soon) ChecksStats()
    {
        const string W0 = " FROM payments WHERE method=@m AND status=@s AND (check_state='' OR check_state=@c)"; var b = new (string, object?)[] { ("m", "شيك"), ("s", "مسجل"), ("c", "تحت التحصيل") };
        using var s = new Sess();
        return (s.Num("SELECT COALESCE(SUM(amount),0)" + W0, b), (int)s.Num("SELECT COUNT(*)" + W0 + " AND due_date<@t", b.Append(("t", Today)).ToArray()), (int)s.Num("SELECT COUNT(*)" + W0 + " AND due_date BETWEEN @t AND @e", b.Append(("t", Today)).Append(("e", Today.AddDays(7))).ToArray()));
    }

    // ------------------------------------------------------------------ البنوك
    public static string AddBankDeposit(string? bank, double amount, string user = "", DateOnly? date = null, string? accountNo = "", string? reff = "", string? notes = "", string direction = "إيداع")
    {
        amount = R(amount); bank = T(bank);
        if (amount <= 0) throw new FinError("اكتب المبلغ");
        if (bank == "") throw new FinError("اكتب اسم البنك");
        if (direction is not ("إيداع" or "سحب")) throw new FinError("النوع");
        string cm = AddCash(direction == "إيداع" ? "منصرف" : "وارد", amount, $"{direction} بنكي — {bank}", user, date, reff, $"بنك {bank}"), num;
        using (var s = new Sess(true))
        {
            num = Next(s, "bank_moves", "BK", "bk_next");
            s.Insert("bank_moves", ("number", num), ("date", date ?? Today), ("bank", bank), ("direction", direction), ("amount", amount), ("account_no", T(accountNo)), ("ref", T(reff)), ("cash_move_number", cm), ("notes", T(notes)), ("created_by", user), ("created_at", DateTime.Now));
            s.Commit();
        }
        Audit($"{direction} بنكي", num, $"{bank} — {M(amount)}", user); return num;
    }
    /// <summary>تكلفة وربحية الأصناف (للعرض فقط): لكل صنف نشط التكلفة/السعر/هامش الربح والرصيد وقيمته بالتكلفة والبيع والربح. نقل item_cost_profit من البايثون.</summary>
    public static List<Row> ItemCostProfit(string q = "")
    {
        var w = new W().And("i.active=1"); w.Like(q, "i.code", "i.name");
        using var s = new Sess();
        var rows = Rs(s, "code name size sorting cost:n price:n qty:n",
            "SELECT i.code,i.name,i.size,i.sorting,i.cost,i.price,COALESCE(m.q,0) AS qty FROM items i LEFT JOIN (SELECT item_id,SUM(qty) q FROM stock_moves GROUP BY item_id) m ON m.item_id=i.id" + w.Sql + " ORDER BY i.code", w.Ps);
        foreach (var r in rows)
        {
            double cost = Math.Round(r.D("cost"), 2), price = Math.Round(r.D("price"), 2), qty = Math.Round(r.D("qty"), 2);
            bool known = cost > 0; r["known"] = known;      // من غير تكلفة مفيش ربح يتحسب — كانت بتطلع 100%
            double profit = known ? Math.Round(price - cost, 2) : 0, margin = known && price != 0 ? Math.Round(profit / price * 100, 2) : 0;
            r["cost"] = cost; r["price"] = price; r["qty"] = qty; r["profit"] = profit; r["margin"] = margin;
            r["stock_cost"] = Math.Round(qty * cost, 2); r["stock_sale"] = Math.Round(qty * price, 2); r["stock_profit"] = Math.Round(qty * profit, 2);
        }
        return rows;
    }
    public static List<Row> BankMoves(string q = "")
    {
        var w = new W().Like(q, "bank", "ref", "number"); using var s = new Sess();
        return s.All("SELECT id,number,date,bank,direction,amount,account_no,ref,cash_move_number,notes,created_by FROM bank_moves" + w.Sql + " ORDER BY id DESC" + Top(3000), r => new Row { ["id"] = r.Lng(0), ["number"] = r.Str(1), ["date"] = Date(r, 2), ["bank"] = r.Str(3),
            ["direction"] = r.Str(4), ["amount"] = R(r.Dbl(5)), ["account_no"] = r.Str(6), ["ref"] = r.Str(7), ["cash"] = r.Str(8), ["notes"] = r.Str(9), ["by"] = r.Str(10) }, w.Ps);
    }
    public static List<(string Bank, double Balance)> BankBalances()
    {
        using var s = new Sess();
        return s.All("SELECT bank, COALESCE(SUM(CASE WHEN direction=@e THEN amount ELSE -amount END),0) FROM bank_moves GROUP BY bank ORDER BY bank", r => (r.Str(0), R(r.Dbl(1))), ("e", "إيداع")).Where(x => x.Item1 != "").ToList();
    }

    // ------------------------------------------------------------------ التوجيه المحاسبي
    public sealed record Route(string Main, string Sub, double Amount, double Discount = 0, double? Net = null, string Notes = "", string Est = "");
    public static void SaveRouting(string docType, long docId, IEnumerable<Route>? lines)
    {
        using var s = new Sess(true); var prev = s.All("SELECT doc_id,main_account,sub_account,amount,discount,net,notes,est_notes FROM routing_lines WHERE doc_type=@t AND doc_id=@i ORDER BY sort,id", ReadRoute, ("t", docType), ("i", docId)); s.Exec("DELETE FROM routing_lines WHERE doc_type=@t AND doc_id=@i", ("t", docType), ("i", docId)); int i = 0;
        foreach (var l in lines ?? Array.Empty<Route>())
        {
            double a = R(l.Amount), d = R(l.Discount), n = l.Net is double x ? R(x) : R(a - d); int k = i++;
            if (T(l.Main) == "" && T(l.Sub) == "" && a == 0) continue;
            string nt = T(l.Notes), es = T(l.Est); if (nt == "" && es == "" && prev.FirstOrDefault(p => R(p.Amount) == a && R(p.Discount) == d) is { } h) { prev.Remove(h); nt = h.Notes; es = h.Est; }   // شاشة التوجيه مفيهاش بيان — المكتوب في السند يفضل
            s.Insert("routing_lines", ("doc_type", docType), ("doc_id", docId), ("main_account", T(l.Main)), ("sub_account", T(l.Sub)), ("amount", a), ("discount", d), ("net", n), ("notes", nt), ("est_notes", es), ("sort", k));
        }
        s.Commit();
    }
    static Route ReadRoute(DbDataReader r) => new(r.Str(1), r.Str(2), r.Dbl(3), r.Dbl(4), r.Dbl(5), r.Str(6), r.Str(7));
    public static List<Route> RoutingFor(string docType, long docId)
    { using var s = new Sess(); return s.All("SELECT doc_id,main_account,sub_account,amount,discount,net,notes,est_notes FROM routing_lines WHERE doc_type=@t AND doc_id=@i ORDER BY sort,id", ReadRoute, ("t", docType), ("i", docId)); }
    /// <summary>كل توجيهات نوع مستند مرة واحدة (بدل استعلام لكل سند).</summary>
    public static Dictionary<long, List<Route>> RoutingAll(string docType)
    { using var s = new Sess(); return s.All("SELECT doc_id,main_account,sub_account,amount,discount,net,notes,est_notes FROM routing_lines WHERE doc_type=@t ORDER BY sort,id", r => (r.Lng(0), ReadRoute(r)), ("t", docType)).GroupBy(x => x.Item1).ToDictionary(g => g.Key, g => g.Select(x => x.Item2).ToList()); }

    // ------------------------------------------------------------------ سندات الصرف
    public static string AddExpense(string? category, double amount, string user = "", DateOnly? date = null, string method = "نقدي", string? reff = "", string? notes = "", string? account = "", List<Route>? routing = null)
    {
        amount = R(amount); category = T(category);
        if (amount <= 0) throw new FinError("اكتب المبلغ");
        if (category == "") throw new FinError("اختار بند المصروف");
        string num; long id;
        using (var s = new Sess(true))
        {
            num = Next(s, "expenses", Pref(s, "ex_prefix", "EX"), "ex_next"); id = InsExpense(s, num, date ?? Today, category, amount, method, T(account), T(reff), T(notes), user); s.Commit();
        }
        if (routing is { Count: > 0 }) SaveRouting("expense", id, routing);
        Audit("صرف نقدية", num, $"{category} — {M(amount)} — توجيه: {(string.IsNullOrEmpty(account) ? "—" : account)}", user); return num;
    }
    static long InsExpense(Sess s, string num, DateOnly date, string cat, double amount, string method, string account, string reff, string notes, string user) =>
        s.Insert("expenses", ("extra", ""), ("number", num), ("date", date), ("category", cat), ("amount", amount), ("method", method), ("account", account), ("ref", reff), ("notes", notes), ("status", "مسجل"), ("cancel_reason", ""), ("created_by", user), ("created_at", DateTime.Now),
            ("approved", false), ("approved_by", ""), ("approved_at", null), ("print_count", 0), ("deleted", false), ("deleted_by", ""), ("deleted_at", null), ("delete_reason", ""), ("edit_unlocked", false), ("edit_unlocked_by", ""));

    static (string Num, string Status, bool Deleted, bool Found) Exp(Sess s, long id)
    { var x = s.All("SELECT number,status,deleted FROM expenses WHERE id=@i", r => (r.Str(0), r.Str(1), r.Lng(2) != 0, true), ("i", id)); return x.Count > 0 ? x[0] : ("", "", false, false); }
    public static string ApproveExpense(long id, string user = "", bool approve = true)
    {
        string num;
        using (var s = new Sess(true))
        {
            var e = Exp(s, id); if (!e.Found || e.Status != "مسجل") throw new FinError("السند مش موجود أو ملغي");
            s.Exec("UPDATE expenses SET approved=@a, approved_by=@b, approved_at=@t WHERE id=@i", ("a", approve), ("b", approve ? user : ""), ("t", approve ? DateTime.Now : null), ("i", id)); s.Commit(); num = e.Num;
        }
        Audit(approve ? "اعتماد سند صرف" : "إلغاء اعتماد صرف", num, "", user); return num;
    }
    public static int MarkPrinted(long id)
    {
        int n; string num;
        using (var s = new Sess(true)) { var e = Exp(s, id); if (!e.Found) return 0; s.Exec("UPDATE expenses SET print_count=print_count+1 WHERE id=@i", ("i", id)); n = (int)s.Num("SELECT print_count FROM expenses WHERE id=@i", ("i", id)); num = e.Num; s.Commit(); }
        Audit("طباعة سند صرف", num, $"الطبعة رقم {n}"); return n;
    }
    public static string SoftDeleteExpense(long id, string? reason, string user = "")
    {
        if (T(reason) == "") throw new FinError("اكتب سبب الحذف"); string num;
        using (var s = new Sess(true))
        {
            var e = Exp(s, id); if (!e.Found) throw new FinError("السند مش موجود"); if (e.Deleted) throw new FinError("محذوف بالفعل");
            Trash.Hidden(s, Trash.Cancel, Trash.FinSec, "سند صرف", s.All("SELECT number,notes,category,amount FROM expenses WHERE id=@i", r => $"{r.Str(0)} — {(r.Str(1) != "" ? r.Str(1) : r.Str(2))} — {M(r.Dbl(3))}", ("i", id))[0], "expenses", id, "deleted", false, reason!, user);
            s.Exec("UPDATE expenses SET deleted=1, deleted_by=@b, deleted_at=@t, delete_reason=@r WHERE id=@i", ("b", user), ("t", DateTime.Now), ("r", Cut(T(reason), 200)), ("i", id)); s.Commit(); num = e.Num;
        }
        Audit("حذف سند صرف (soft)", num, T(reason), user); return num;
    }
    public static string RestoreExpense(long id, string user = "")
    {
        string num;
        using (var s = new Sess(true))
        {
            var e = Exp(s, id); if (!e.Found || !e.Deleted) throw new FinError("السند مش محذوف");
            s.Exec("UPDATE expenses SET deleted=0, deleted_by='', deleted_at=NULL, delete_reason='' WHERE id=@i", ("i", id)); Trash.Close(s, "expenses", id); s.Commit(); num = e.Num;
        }
        Audit("استرجاع سند صرف", num, "", user); return num;
    }
    public static List<Row> Expenses(DateOnly? d1 = null, DateOnly? d2 = null, string q = "", bool includeDeleted = false)
    {
        var w = new W().From("date", d1).To("date", d2); if (!includeDeleted) w.And("deleted=0"); w.Like(q, "number", "category", "notes", "ref");
        using var s = new Sess();
        return s.All("SELECT id,number,date,category,amount,method,ref,account,notes,status,cancel_reason,created_by,approved,approved_by,print_count,deleted,edit_unlocked,deleted_by,delete_reason FROM expenses" + w.Sql + " ORDER BY date DESC,id DESC" + Top(5000), r => new Row {
            ["id"] = r.Lng(0), ["number"] = r.Str(1), ["date"] = Date(r, 2), ["category"] = r.Str(3), ["amount"] = r.Dbl(4), ["method"] = r.Str(5), ["ref"] = r.Str(6), ["account"] = r.Str(7), ["notes"] = r.Str(8), ["status"] = r.Str(9), ["cancel"] = r.Str(10), ["by"] = r.Str(11),
            ["approved"] = r.Lng(12) != 0, ["approved_by"] = r.Str(13), ["print_count"] = r.Lng(14), ["deleted"] = r.Lng(15) != 0, ["edit_unlocked"] = r.Lng(16) != 0, ["deleted_by"] = r.Str(17), ["delete_reason"] = r.Str(18) }, w.Ps);
    }

    // ------------------------------------------------------------------ الخزنة
    public static string AddCash(string direction, double amount, string? reason, string user = "", DateOnly? date = null, string? reff = "", string? account = "", List<Route>? routing = null, Dictionary<string, string>? extra = null)
    {
        amount = R(amount); reason = Cut(T(reason), 120);
        if (amount <= 0) throw new FinError("اكتب المبلغ");
        if (direction is not ("وارد" or "منصرف")) throw new FinError("النوع");
        if (reason == "") throw new FinError("اكتب السبب");
        string num; long id;
        using (var s = new Sess(true))
        {
            num = direction == "وارد" ? Next(s, "cash_moves", Pref(s, "ci_prefix", "CM"), "ci_next") : Next(s, "cash_moves", "CM", "cm_next");
            id = s.Insert("cash_moves", ("extra", extra == null || extra.Values.All(v => T(v) == "") ? "" : System.Text.Json.JsonSerializer.Serialize(extra.Where(x => T(x.Value) != "").ToDictionary(x => x.Key, x => T(x.Value)))), ("number", num), ("date", date ?? Today), ("direction", direction), ("amount", amount), ("reason", reason), ("account", T(account)), ("ref", Cut(T(reff), 60)), ("status", "مسجل"), ("created_by", user), ("created_at", DateTime.Now)); s.Commit();
        }
        if (routing is { Count: > 0 }) SaveRouting(direction == "وارد" ? "cashin" : "cashout", id, routing);
        Audit($"خزنة {direction}", num, $"{M(amount)} — {reason}", user); return num;
    }
    public static double CashBalance(DateOnly? until = null)
    {
        string u = until == null ? "" : " AND date<=@u"; var B = (params (string, object?)[] p) => until == null ? p : p.Append(("u", until)).ToArray();
        using var s = new Sess();
        double pin = s.Num("SELECT COALESCE(SUM(amount),0) FROM payments WHERE status=@s AND method=@m AND currency='EGP'" + u, B(("s", "مسجل"), ("m", "نقدي"))),
            exp = s.Num("SELECT COALESCE(SUM(amount),0) FROM expenses WHERE status=@s AND method=@m AND approved=1" + u, B(("s", "مسجل"), ("m", "نقدي"))),
            cin = s.Num("SELECT COALESCE(SUM(amount),0) FROM cash_moves WHERE status=@s AND direction=@d" + u, B(("s", "مسجل"), ("d", "وارد"))),
            cout = s.Num("SELECT COALESCE(SUM(amount),0) FROM cash_moves WHERE status=@s AND direction=@d" + u, B(("s", "مسجل"), ("d", "منصرف"))),
            sup = s.Num("SELECT COALESCE(SUM(amount),0) FROM supplier_payments WHERE status=@s AND method=@m" + u, B(("s", "مسجل"), ("m", "نقدي")));   // دفعات الموردين النقدي بتخصم من الخزنة
        // #211: قيود اليومية اللي بتلمس الخزنة النقدية تتحسب في الكاش الفعلي (مدين = وارد، دائن = منصرف) عشان الدفتر يطابق الخزينة
        double jcash = s.Num("SELECT COALESCE(SUM(l.debit-l.credit),0) FROM journal_lines l JOIN journal_entries e ON e.id=l.entry_id WHERE e.status=@s AND l.account=@a" + (until == null ? "" : " AND e.date<=@u"), B(("s", "مسجل"), ("a", AcCash)));
        return R(pin + cin + jcash - exp - cout - sup);
    }
    public static List<Row> CashLedger(DateOnly d1, DateOnly d2)
    {
        var rows = new List<Row>(); Row X(DateOnly? d, string n, string desc, double i, double o) => new() { ["date"] = d, ["ref"] = n, ["desc"] = desc, ["vin"] = i, ["vout"] = o };
        using (var s = new Sess())
        {
            rows.AddRange(s.All("SELECT y.date,y.number,u.name,y.amount FROM supplier_payments y JOIN suppliers u ON u.id=y.supplier_id WHERE y.status=@s AND y.method=@m AND y.date>=@a AND y.date<=@b", r => X(Date(r, 0), r.Str(1), $"دفعة لمورد — {r.Str(2)}", 0, r.Dbl(3)), ("s", "مسجل"), ("m", "نقدي"), ("a", d1), ("b", d2)));
            rows.AddRange(s.All("SELECT p.date,p.number,c.name,p.amount FROM payments p JOIN customers c ON c.id=p.customer_id WHERE p.status=@s AND p.method=@m AND p.currency='EGP' AND p.date>=@a AND p.date<=@b", r => X(Date(r, 0), r.Str(1), $"تحصيل نقدي — {r.Str(2)}", r.Dbl(3), 0), ("s", "مسجل"), ("m", "نقدي"), ("a", d1), ("b", d2)));
            rows.AddRange(s.All("SELECT date,number,category,notes,amount FROM expenses WHERE status=@s AND method=@m AND approved=1 AND date>=@a AND date<=@b", r => X(Date(r, 0), r.Str(1), $"مصروف — {r.Str(2)}" + (r.Str(3) != "" ? $" ({r.Str(3)})" : ""), 0, r.Dbl(4)), ("s", "مسجل"), ("m", "نقدي"), ("a", d1), ("b", d2)));
            rows.AddRange(s.All("SELECT date,number,reason,direction,amount FROM cash_moves WHERE status=@s AND date>=@a AND date<=@b", r => X(Date(r, 0), r.Str(1), r.Str(2), r.Str(3) == "وارد" ? r.Dbl(4) : 0, r.Str(3) == "منصرف" ? r.Dbl(4) : 0), ("s", "مسجل"), ("a", d1), ("b", d2)));
            // #211: قيود اليومية على حساب الخزنة النقدية تظهر في يومية حركة الخزينة (مدين = وارد، دائن = منصرف)
            rows.AddRange(s.All("SELECT e.date,e.number,e.description,l.debit,l.credit FROM journal_lines l JOIN journal_entries e ON e.id=l.entry_id WHERE e.status=@s AND l.account=@ac AND e.date>=@a AND e.date<=@b", r => X(Date(r, 0), r.Str(1), r.Str(2) == "" ? "قيد يومية" : r.Str(2), r.Dbl(3), r.Dbl(4)), ("s", "مسجل"), ("ac", AcCash), ("a", d1), ("b", d2)));
        }
        rows = rows.OrderBy(r => r.Dt("date")).ThenBy(r => r.S("ref"), StringComparer.Ordinal).ToList();
        double bal = CashBalance(d1.AddDays(-1)); var o = new List<Row> { X(d1, "", "رصيد أول المدة", 0, 0) }; o[0]["bal"] = bal;
        foreach (var r in rows) { bal += r.D("vin") - r.D("vout"); r["bal"] = R(bal); o.Add(r); }
        return o;
    }
    static List<Row> PayRows(string[] methods, DateOnly? d1, DateOnly? d2, string q)
    {
        var w = new W().And("p.status=@s", ("s", "مسجل")).And("p.method IN (" + string.Join(",", methods.Select((_, i) => "@m" + i)) + ")", methods.Select((m, i) => ("m" + i, (object?)m)).ToArray()).From("p.date", d1).To("p.date", d2).Like(q, "p.number", "p.ref", "c.name");
        using var s = new Sess();
        return s.All("SELECT p.id,p.number,p.date,c.name,p.amount,p.method,p.ref,p.bank,p.notes,p.created_by FROM payments p JOIN customers c ON c.id=p.customer_id" + w.Sql + " ORDER BY p.date DESC,p.id DESC" + Top(5000), r => new Row { ["id"] = r.Lng(0), ["number"] = r.Str(1), ["date"] = Date(r, 2), ["party"] = r.Str(3),
            ["amount"] = r.Dbl(4), ["method"] = r.Str(5), ["ref"] = r.Str(6), ["bank"] = r.Str(7), ["notes"] = r.Str(8), ["by"] = r.Str(9) }, w.Ps);
    }
    public static List<Row> CashReceipts(DateOnly? d1 = null, DateOnly? d2 = null, string q = "")
    {
        var rows = PayRows(new[] { "نقدي" }, d1, d2, q); foreach (var r in rows) r["source"] = "تحصيل عميل";
        var w = new W().And("status=@s", ("s", "مسجل")).And("direction=@d", ("d", "وارد")).From("date", d1).To("date", d2).Like(q, "number", "reason", "ref");
        using var s = new Sess();
        rows.AddRange(s.All("SELECT id,number,date,reason,amount,ref,extra,created_by,account FROM cash_moves" + w.Sql + " ORDER BY date DESC,id DESC", r => new Row { ["id"] = "C" + r.Lng(0), ["number"] = r.Str(1), ["date"] = Date(r, 2), ["party"] = r.Str(3), ["amount"] = r.Dbl(4), ["method"] = "كاش", ["ref"] = r.Str(5), ["source"] = "إضافة كاش", ["notes"] = "", ["x"] = r.Str(6), ["by"] = r.Str(7), ["account"] = r.Str(8), ["cid"] = r.Lng(0) }, w.Ps));
        return rows.OrderByDescending(r => r.Dt("date")).ToList();
    }
    public static List<Row> BankReceipts(DateOnly? d1 = null, DateOnly? d2 = null, string q = "") => PayRows(new[] { "تحويل بنكي", "إيداع بنكي" }, d1, d2, q);
    public static List<Row> CreditCashReceipts(DateOnly? d1 = null, DateOnly? d2 = null, string q = "") => PayRows(new[] { "نقدي" }, d1, d2, q);

    // ------------------------------------------------------------------ مسحوبات العملاء وحساب المبيعات
    public static List<Row> CustomerInvoiceItems(DateOnly? d1 = null, DateOnly? d2 = null, string q = "", bool onlyCredit = true)
    {
        var w = new W().And("i.kind='sale'").And("i.status<>@x", ("x", "ملغاة")); if (onlyCredit) w.And("i.payment=@p", ("p", "آجل")); w.From("i.date", d1).To("i.date", d2).Like(q, "c.name", "l.code", "l.description", "i.number");
        using var s = new Sess();
        return s.All("SELECT i.number,i.date,c.name,c.tax_id,l.code,l.description,l.size,l.sorting,l.boxes,l.qty,l.unit_price,l.net,l.vat,l.total FROM invoices i JOIN invoice_lines l ON l.invoice_id=i.id JOIN customers c ON c.id=i.customer_id" + w.Sql + " ORDER BY i.date DESC,i.number,l.line_no" + Top(10000), r => new Row {
            ["number"] = r.Str(0), ["date"] = Date(r, 1), ["customer"] = r.Str(2) + (r.Str(3) != "" ? $" — {r.Str(3)}" : ""), ["code"] = r.Str(4), ["name"] = r.Str(5), ["size"] = r.Str(6), ["sorting"] = r.Str(7), ["boxes"] = R(r.Dbl(8)), ["qty"] = R(r.Dbl(9)), ["price"] = R(r.Dbl(10)),
            ["net"] = R(r.Dbl(11)), ["vat"] = R(r.Dbl(12)), ["total"] = R(r.Dbl(13)), ["source"] = "النظام الحديث" }, w.Ps);
    }
    static List<Row> FinalInvoices(W w)
    {
        using var s = new Sess();
        return s.All(@"SELECT i.id,i.number,i.date,c.name,i.subtotal,i.discount,i.vat,i.total,i.payment,(SELECT COALESCE(SUM(l.boxes),0) FROM invoice_lines l WHERE l.invoice_id=i.id),(SELECT COALESCE(SUM(l.qty),0) FROM invoice_lines l WHERE l.invoice_id=i.id)
            FROM invoices i JOIN customers c ON c.id=i.customer_id" + w.Sql + " ORDER BY i.date DESC,i.id DESC" + Top(5000), r => new Row { ["id"] = r.Lng(0), ["number"] = r.Str(1), ["date"] = Date(r, 2), ["customer"] = r.Str(3), ["boxes"] = R(r.Dbl(9)), ["meters"] = R(r.Dbl(10)),
            ["before_tax"] = R(r.Dbl(4) - r.Dbl(5)), ["vat"] = R(r.Dbl(6)), ["net"] = R(r.Dbl(7)), ["credit"] = R(r.Dbl(7)), ["payment"] = r.Str(8) }, w.Ps);
    }
    static W FinalSale() => new W().And("i.status=@s", ("s", "نهائية")).And("i.kind='sale'");
    public static List<Row> CustomerWithdrawals(DateOnly? d1 = null, DateOnly? d2 = null, string q = "", bool onlyCredit = true)
    { var w = FinalSale(); if (onlyCredit) w.And("i.payment=@p", ("p", "آجل")); return FinalInvoices(w.From("i.date", d1).To("i.date", d2).Like(q.Trim(), "i.number", "c.name", "c.tax_id")); }
    public static List<Row> SalesAccountLedger(DateOnly? d1 = null, DateOnly? d2 = null, string q = "")
    {
        var rows = FinalInvoices(FinalSale().From("i.date", d1).To("i.date", d2).Like(q, "i.number", "c.name")); using var s = new Sess(); var month = MonthRates(s);
        var usd = s.All("SELECT id,currency,rate FROM invoices WHERE currency<>'EGP'", r => (id: r.Lng(0), c: r.Str(1), v: r.Dbl(2))).ToDictionary(x => x.id);      // الدولار بيتحوّل للجنيه
        foreach (var r in rows) if (usd.TryGetValue(r.L("id"), out var u)) { double fx = InvoiceFx(u.c, u.v, r.Dt("date") ?? Today, month); r["credit"] = R(r.D("credit") * fx); r["net"] = r["credit"]; r["vat"] = R(r.D("vat") * fx); if (fx != 1) r["before_tax"] = R(r.D("credit") - r.D("vat")); } return rows;
    }

    // ------------------------------------------------------------------ محرّك القيود والأستاذ وميزان المراجعة
    public const string AcCash = "الخزنة النقدية", AcCust = "حساب العملاء", AcSales = "حساب المبيعات", AcVat = "ضريبة القيمة المضافة المستحقة", AcBank = "البنك", AcChecks = "شيكات تحت التحصيل", AcReturns = "مرتجعات المبيعات", AcSupp = "حساب موردين",
        AcClear = "توريدات تحت التسوية", AcWht = "خصم أ.ت.ص مستحق للضرائب", AcFx = "فروق عملة", AcCashUsd = "خزنة الدولار", AcOpen = "أرصدة أول المدة (حقوق ملكية)", AcCount = "فروق جرد المخازن", AcTransfer = "تحويلات بين المخازن", AcPending = "مصروفات بانتظار التوجيه";
    public static readonly (string Kind, string Stock, string Used)[] StockAccounts = { ("raw", "مخزون المواد الخام", "مصروفات مواد خام منصرفة"), ("spare", "مخزون قطع الغيار", "مصروفات قطع غيار منصرفة"), ("carton", "مخزون الكرتون", "مصروفات كرتون منصرف"),
        ("packaging", "مخزون التعبئة والتغليف", "مصروفات تعبئة وتغليف منصرفة"), ("oils", "مخزون الزيوت والشحومات", "مصروفات زيوت وشحومات منصرفة") };
    static readonly Dictionary<string, string> PurchaseExpense = new() { ["صيانة"] = "مصروفات صيانة وإصلاح", ["كتابة وطباعة"] = "مصروفات كتابة وطباعة", ["خدمات"] = "مصروفات خدمات" };

    /// <summary>سعر الدولار المتسجل للشهر (current_rate): آخر سعر يدوي للشهر، وإلا آخر سعر قبله، وإلا 50.</summary>
    static Func<DateOnly, double> MonthRates(Sess s)
    {
        var all = s.All("SELECT id,date,rate FROM exchange_rates WHERE currency='USD' AND source<>'API'", r => (id: r.Lng(0), d: Date(r, 1) ?? Today, v: r.Dbl(2))); var seen = new Dictionary<int, double>();
        return d =>
        {
            int k = d.Year * 100 + d.Month; if (seen.TryGetValue(k, out var v)) return v; var first = new DateOnly(d.Year, d.Month, 1); var nxt = first.AddMonths(1);
            var m = all.Where(x => x.d >= first && x.d < nxt).OrderByDescending(x => x.id).ToList(); if (m.Count == 0) m = all.Where(x => x.d < nxt).OrderByDescending(x => x.d).ThenByDescending(x => x.id).ToList(); return seen[k] = m.Count == 0 ? 50 : m[0].v == 0 ? 1 : m[0].v;
        };
    }
    static double InvoiceFx(string cur, double rate, DateOnly d, Func<DateOnly, double> month) => cur is "" or "EGP" ? 1 : rate != 0 && rate != 1 ? rate : month(d);

    /// <summary>قيود مخازن الخامات/قطع الغيار/الكرتون/التعبئة/الزيوت بالمتوسط المرجح: المخزون أصل، ومايبقاش مصروف غير لما يتصرف.</summary>
    static List<(DateOnly? D, string Doc, string Deb, string Cre, double V, string Desc, string Sub)> StockPostings(Sess s)
    {
        var o = new List<(DateOnly?, string, string, string, double, string, string)>(); string kinds = string.Join(",", StockAccounts.Select(a => $"'{a.Kind}'"));
        foreach (var w in s.All($"SELECT id,kind FROM warehouses WHERE kind IN ({kinds}) ORDER BY id", r => (id: r.Lng(0), k: r.Str(1))))
        {
            var (_, stock, used) = StockAccounts.First(a => a.Kind == w.k); long item = -1; double bal = 0, avg = 0;
            foreach (var m in s.All("SELECT m.item_id,m.date,m.id,m.qty,m.unit_cost,m.kind,m.ref_no,m.notes,i.name FROM stock_moves m JOIN items i ON i.id=m.item_id WHERE m.warehouse_id=@w ORDER BY m.item_id,m.date,m.id", r => (it: r.Lng(0), d: Date(r, 1), id: r.Lng(2), q: r.IsDBNull(3) ? 0 : r.Dbl(3), c: r.IsDBNull(4) ? 0 : r.Dbl(4), k: r.Str(5), rf: r.Str(6), nt: r.Str(7), n: r.Str(8)), ("w", w.id)))
            {
                if (m.it != item) { item = m.it; bal = avg = 0; } double v;
                if (m.q > 0) { (bal, avg, double p) = Cost.Step(bal, avg, m.q, m.c); v = R(m.q * p); } else { bal += m.q; v = R(-m.q * avg); }
                if (v == 0) continue; bool isIn = m.q > 0; string other = m.k.Contains("أول المدة") || m.k.Contains("افتتاحي") ? AcOpen : m.k.Contains("تسوية") || m.k.Contains("جرد") ? AcCount : m.k.Contains("تحويل") ? AcTransfer : m.k.Contains("مشتريات") ? AcClear : m.k.Contains("مرتجع") ? (isIn ? used : AcClear) : isIn ? AcClear : used;
                o.Add((m.d, m.rf != "" ? m.rf : $"حركة {m.id}", isIn ? stock : other, isIn ? other : stock, v, $"{(m.k != "" ? m.k : isIn ? "وارد" : "صرف")} — {m.n}", other == used ? m.nt : ""));
            }
        }
        return o;
    }
    /// <summary>اسم حساب البنك في الأستاذ: نفس الاسم لنفس البنك في كل الحركات (إيداع/سحب/تحويل/شيك محصّل).</summary>
    public static string BankAccount(string? bank) { string b = (bank ?? "").Trim(); return b == "" ? AcBank : b.Contains("بنك") ? b : "بنك " + b; }
    /// <summary>يوزّع مبلغ المستند على حسابات بنوده (كان كله بيترحّل على أول بند). بند من غير حساب = «بانتظار التوجيه»، وأي فرق عن الإجمالي على أول حساب.</summary>
    public static List<(string A, string S, double V)> SplitRouting(List<Route> l, double total, string fallback, string sub = "")
    {
        total = R(total); if (!l.Any(r => r.Main != "")) return new() { l.Count > 0 ? (AcPending, "", total) : (fallback, sub, total) };
        var o = new List<(string A, string S, double V)>(); void Put(string a, string b, double v) { int i = o.FindIndex(x => x.A == a && x.S == b); if (i < 0) o.Add((a, b, R(v))); else o[i] = (a, b, R(o[i].V + v)); }
        foreach (var r in l) if (r.Main != "") Put(r.Main, r.Sub, r.Net ?? r.Amount - r.Discount); else Put(AcPending, "", r.Net ?? r.Amount - r.Discount);
        double d = R(total - o.Sum(x => x.V)); if (d != 0) { int i = o.FindIndex(x => x.A != AcPending); if (i < 0) Put(fallback, sub, d); else o[i] = (o[i].A, o[i].S, R(o[i].V + d)); }
        return o.Where(x => x.V != 0).ToList();
    }
    /// <summary>أول يوم عليه حركة مالية — بداية «كل التواريخ».</summary>
    public static DateOnly FirstDate()
    { using var s = new Sess(); var l = new List<DateOnly> { Today }; foreach (var t in new[] { "invoices", "payments", "expenses", "cash_moves", "bank_moves", "supplier_payments", "journal_entries" }) foreach (var d in s.All($"SELECT MIN(date) FROM {t}", r => Date(r, 0))) if (d is { } x) l.Add(x); return l.Min(); }
    static List<Row> LedgerEntries(DateOnly? d1 = null, DateOnly? d2 = null)
    {
        var E = new List<Row>();
        void Add(DateOnly? date, string doc, string acc, double deb, double cre, string desc, string sub = "")
        { if (deb == 0 && cre == 0) return; E.Add(new Row { ["date"] = date, ["doc"] = doc, ["account"] = acc == "" ? "حسابات متنوعة" : acc, ["sub"] = sub, ["debit"] = R(deb), ["credit"] = R(cre), ["desc"] = desc }); }
        W Per(W w, string col = "date") => w.From(col, d1).To(col, d2);
        static string Or(params string[] v) => v.FirstOrDefault(x => x != "") ?? "";
        var inR = RoutingAll("cashin"); var outR = RoutingAll("cashout"); var exR = RoutingAll("expense"); var none = new List<Route>();
        using var s = new Sess();
        // 0) العملاء بالدولار: بالترتيب من الأول. اللي بيقفل رصيد قديم بيتقفل بسعره القديم، والباقي بسعر اليوم، والفرق فروق عملة
        var month = MonthRates(s); var book = new Dictionary<long, (double Usd, double Egp)>(); bool Inside(DateOnly? d) => (d1 == null || d >= d1) && (d2 == null || d <= d2);
        void FxPost(DateOnly d, string doc, long cid, string cust, double usd, double r, (string A, double Deb, double Cre, string Sub)[] other, string desc)
        {
            double val = R(usd * r); var b = book.GetValueOrDefault(cid); double part = b.Usd * usd < 0 ? Math.Min(Math.Abs(usd), Math.Abs(b.Usd)) : 0; int sign = usd > 0 ? 1 : -1; double egp = R(sign * (part != 0 ? part * (b.Egp / b.Usd) : 0) + sign * (Math.Abs(usd) - part) * r); book[cid] = (R(b.Usd + usd), R(b.Egp + egp));
            if (!Inside(d)) return; foreach (var x in other) Add(d, doc, x.A, x.Deb, x.Cre, desc, x.Sub); Add(d, doc, AcCust, Math.Max(egp, 0), Math.Max(-egp, 0), desc, cust); double diff = R(val - egp); Add(d, doc, AcFx, Math.Max(diff, 0), Math.Max(-diff, 0), $"فرق سعر الدولار — {cust}", cust);
        }
        var usdEv = s.All("SELECT i.date,i.id,i.number,c.name,i.customer_id,i.total,i.vat,i.kind,i.currency,i.rate FROM invoices i LEFT JOIN customers c ON c.id=i.customer_id WHERE i.status=@s AND i.currency<>'EGP' AND i.kind IN ('sale','return')", r => (d: Date(r, 0) ?? Today, t: 0, id: r.Lng(1), n: r.Str(2), c: r.Str(3), cid: r.Lng(4), a: r.Dbl(5), v: r.Dbl(6), k: r.Str(7), cur: r.Str(8), rate: r.Dbl(9), bank: ""), ("s", "نهائية"))
            .Concat(s.All("SELECT p.date,p.id,p.number,c.name,p.customer_id,p.amount,p.method,p.check_state,p.bank FROM payments p LEFT JOIN customers c ON c.id=p.customer_id WHERE p.status=@s AND p.currency<>'EGP'", r => (d: Date(r, 0) ?? Today, t: 1, id: r.Lng(1), n: r.Str(2), c: r.Str(3), cid: r.Lng(4), a: r.Dbl(5), v: 0.0, k: r.Str(6), cur: r.Str(7), rate: 0.0, bank: r.Str(8)), ("s", "مسجل")));
        foreach (var x in usdEv.OrderBy(e => e.d).ThenBy(e => e.t).ThenBy(e => e.id))
        {
            string G(double r) => r.ToString("G6", CultureInfo.InvariantCulture);
            if (x.t == 0)
            {
                double r = InvoiceFx(x.cur, x.rate, x.d, month), tot = R(R(x.a) * r), vt = R(R(x.v) * r), bf = R(tot - vt); bool sale = x.k == "sale"; (double, double) C(double v) => sale ? (0, v) : (v, 0);
                FxPost(x.d, x.n, x.cid, x.c, (sale ? 1 : -1) * R(x.a), r, new[] { (sale ? AcSales : AcReturns, C(bf).Item1, C(bf).Item2, sale ? "مبيعات" : "مرتجعات"), (AcVat, C(vt).Item1, C(vt).Item2, "ض.ق.م") }, $"{(sale ? "فاتورة تصدير" : "مرتجع تصدير")} {M(R(x.a))}$ × {G(r)} — {x.c}");
            }
            else { double r = month(x.d), v = R(x.a * r); string acc = x.k == "نقدي" ? AcCashUsd : x.k == "شيك" && x.cur != "محصّل" ? AcChecks : BankAccount(x.bank); FxPost(x.d, x.n, x.cid, x.c, -x.a, r, new[] { (acc, v, 0.0, "") }, $"تحصيل {M(x.a)}$ × {G(r)} — {x.c}"); }
        }
        // 1) الفواتير النهائية
        var w1 = Per(FinalSale().And("i.currency='EGP'"), "i.date");
        foreach (var x in s.All("SELECT i.date,i.number,c.name,i.subtotal,i.discount,i.vat,i.total FROM invoices i LEFT JOIN customers c ON c.id=i.customer_id" + w1.Sql, r => (d: Date(r, 0), n: r.Str(1), c: r.Str(2), b: R(r.Dbl(3) - r.Dbl(4)), v: R(r.Dbl(5)), t: R(r.Dbl(6))), w1.Ps))
        { Add(x.d, x.n, AcCust, x.t, 0, $"فاتورة مبيعات — {x.c}", x.c); Add(x.d, x.n, AcSales, 0, x.b, $"مبيعات — {x.c}", "مبيعات"); Add(x.d, x.n, AcVat, 0, x.v, "ض.ق.م مستحقة", "ض.ق.م"); }
        // 1ب) المرتجعات النهائية: عكس الفاتورة
        var w1b = Per(new W().And("i.status=@s", ("s", "نهائية")).And("i.kind='return'").And("i.currency='EGP'"), "i.date");
        foreach (var x in s.All("SELECT i.date,i.number,c.name,i.subtotal,i.discount,i.vat,i.total FROM invoices i LEFT JOIN customers c ON c.id=i.customer_id" + w1b.Sql, r => (d: Date(r, 0), n: r.Str(1), c: r.Str(2), b: R(r.Dbl(3) - r.Dbl(4)), v: R(r.Dbl(5)), t: R(r.Dbl(6))), w1b.Ps))
        { Add(x.d, x.n, AcReturns, x.b, 0, $"مرتجع مبيعات — {x.c}", "مرتجعات"); Add(x.d, x.n, AcVat, x.v, 0, "ض.ق.م مرتجع", "ض.ق.م"); Add(x.d, x.n, AcCust, 0, x.t, $"مرتجع من {x.c}", x.c); }
        // 2) التحصيل النقدي
        var w2 = Per(new W().And("p.status=@s", ("s", "مسجل")).And("p.method=@m", ("m", "نقدي")).And("p.currency='EGP'"), "p.date");
        foreach (var x in s.All("SELECT p.date,p.number,c.name,p.amount FROM payments p LEFT JOIN customers c ON c.id=p.customer_id" + w2.Sql, r => (d: Date(r, 0), n: r.Str(1), c: r.Str(2), a: r.Dbl(3)), w2.Ps))
        { Add(x.d, x.n, AcCash, x.a, 0, $"تحصيل نقدي — {x.c}"); Add(x.d, x.n, AcCust, 0, x.a, $"تحصيل من {x.c}", x.c); }
        // 2ب) التحويلات والإيداعات البنكية: مدين البنك / دائن حساب العملاء
        var w2b = Per(new W().And("p.status=@s", ("s", "مسجل")).And("p.method IN (@m1,@m2)", ("m1", "تحويل بنكي"), ("m2", "إيداع بنكي")).And("p.currency='EGP'"), "p.date");
        foreach (var x in s.All("SELECT p.date,p.number,c.name,p.amount,p.method,p.bank FROM payments p LEFT JOIN customers c ON c.id=p.customer_id" + w2b.Sql, r => (d: Date(r, 0), n: r.Str(1), c: r.Str(2), a: r.Dbl(3), m: r.Str(4), b: r.Str(5)), w2b.Ps))
        { Add(x.d, x.n, BankAccount(x.b), x.a, 0, $"{x.m} — {x.c}"); Add(x.d, x.n, AcCust, 0, x.a, $"{x.m} من {x.c}", x.c); }
        // 2ج) الشيكات: يوم الاستلام مدين «شيكات تحت التحصيل» / دائن العميل، ويوم التحصيل مدين البنك / دائن «شيكات تحت التحصيل» (اليوم من سجل الحركات، وإلا الاستحقاق أو الاستلام)
        var cashed = new Dictionary<string, DateOnly?>(); foreach (var x in s.All("SELECT target,at FROM audit_log WHERE action=@a ORDER BY id", r => (n: r.Str(0), d: Date(r, 1)), ("a", "شيك محصّل"))) cashed[x.n] = x.d;
        foreach (var x in s.All("SELECT p.date,p.number,c.name,p.amount,p.ref,p.bank,p.check_state,p.due_date FROM payments p LEFT JOIN customers c ON c.id=p.customer_id WHERE p.status=@s AND p.method=@m AND p.currency='EGP' ORDER BY p.id", r => (d: Date(r, 0), n: r.Str(1), c: r.Str(2), a: r.Dbl(3), no: r.Str(4) == "" ? r.Str(1) : r.Str(4), b: r.Str(5), st: r.Str(6), due: Date(r, 7)), ("s", "مسجل"), ("m", "شيك")))
        {
            if (Inside(x.d)) { Add(x.d, x.n, AcChecks, x.a, 0, $"شيك {x.no} — {x.c}", x.c); Add(x.d, x.n, AcCust, 0, x.a, $"شيك {x.no} من {x.c}", x.c); }
            if (x.st != "محصّل") continue; var day = cashed.TryGetValue(x.n, out var cd) && cd != null ? cd : x.due > x.d ? x.due : x.d;
            if (Inside(day)) { Add(day, x.n, BankAccount(x.b), x.a, 0, $"تحصيل شيك {x.no} — {x.c}"); Add(day, x.n, AcChecks, 0, x.a, $"تحصيل شيك {x.no} — {x.c}", x.c); }
        }
        // 3) الخزنة اليدوية — ماعدا اللي وراها إيداع/سحب بنكي (بتتقيّد مرة واحدة من البنوك في 5)
        var linked = s.All("SELECT cash_move_number FROM bank_moves", r => r.Str(0)).Where(n => n != "").ToHashSet();
        var w3 = Per(new W().And("status=@s", ("s", "مسجل")));
        foreach (var x in s.All("SELECT id,date,number,direction,amount,reason,account FROM cash_moves" + w3.Sql, r => (id: r.Lng(0), d: Date(r, 1), n: r.Str(2), dir: r.Str(3), a: r.Dbl(4), why: r.Str(5), acc: r.Str(6)), w3.Ps))
        {
            if (linked.Contains(x.n)) continue; bool isIn = x.dir == "وارد"; var rt = (isIn ? inR : outR).GetValueOrDefault(x.id, none); var sp = SplitRouting(rt, x.a, Or(x.acc, "حسابات متنوعة"));
            if (isIn) { Add(x.d, x.n, AcCash, x.a, 0, x.why); foreach (var (a, b, v) in sp) Add(x.d, x.n, a, 0, v, x.why, b); } else { foreach (var (a, b, v) in sp) Add(x.d, x.n, a, v, 0, x.why, b); Add(x.d, x.n, AcCash, 0, x.a, x.why); }
        }
        // 4) المصروفات المعتمدة
        var w4 = Per(new W().And("status=@s", ("s", "مسجل")).And("approved=1"));
        foreach (var x in s.All("SELECT id,date,number,category,amount,method,account FROM expenses" + w4.Sql, r => (id: r.Lng(0), d: Date(r, 1), n: r.Str(2), cat: r.Str(3), a: r.Dbl(4), m: r.Str(5), acc: r.Str(6)), w4.Ps))
        {
            var rt = exR.GetValueOrDefault(x.id, none); foreach (var (a, b, v) in SplitRouting(rt, x.a, Or(x.acc, x.cat, "مصروفات"), x.cat)) Add(x.d, x.n, a, v, 0, $"مصروف — {x.cat}", Or(b, x.cat));
            Add(x.d, x.n, x.m == "نقدي" ? AcCash : AcBank, 0, x.a, $"صرف — {x.cat}");
        }
        // 5) البنوك
        var w5 = Per(new W());
        foreach (var x in s.All("SELECT date,number,bank,direction,amount FROM bank_moves" + w5.Sql, r => (d: Date(r, 0), n: r.Str(1), b: BankAccount(r.Str(2)), dir: r.Str(3), a: r.Dbl(4)), w5.Ps))
            if (x.dir == "إيداع") { Add(x.d, x.n, x.b, x.a, 0, $"إيداع — {x.b}"); Add(x.d, x.n, AcCash, 0, x.a, $"إيداع بنكي — {x.b}"); } else { Add(x.d, x.n, AcCash, x.a, 0, $"سحب بنكي — {x.b}"); Add(x.d, x.n, x.b, 0, x.a, $"سحب — {x.b}"); }
        // 5ب) دفعات الموردين: مدين حساب الموردين / دائن الخزنة أو البنك
        var w5b = Per(new W().And("y.status=@s", ("s", "مسجل")), "y.date");
        foreach (var x in s.All("SELECT y.date,y.number,u.name,y.amount,y.method FROM supplier_payments y LEFT JOIN suppliers u ON u.id=y.supplier_id" + w5b.Sql, r => (d: Date(r, 0), n: r.Str(1), c: r.Str(2), a: r.Dbl(3), m: r.Str(4)), w5b.Ps))
        { Add(x.d, x.n, AcSupp, x.a, 0, $"دفعة لمورد ({x.m}) — {x.c}", x.c); Add(x.d, x.n, x.m == "نقدي" ? AcCash : AcBank, 0, x.a, $"دفعة لمورد — {x.c}"); }
        // 5ج) أرصدة الموردين الافتتاحية + فواتير المشتريات (الصنف المخزني يستنى دخوله المخزن، والباقي مصروف على طول)
        foreach (var x in s.All("SELECT created_at,opening,name FROM suppliers WHERE opening<>0 ORDER BY id", r => (d: Date(r, 0) ?? Today, o: r.Dbl(1), n: r.Str(2))))
            if (Inside(x.d)) { Add(x.d, "", AcOpen, Math.Max(x.o, 0), Math.Max(-x.o, 0), $"رصيد أول المدة — {x.n}", x.n); Add(x.d, "", AcSupp, Math.Max(-x.o, 0), Math.Max(x.o, 0), $"رصيد أول المدة — {x.n}", x.n); }
        var w5c = Per(new W().And("p.status=@s", ("s", "مسجلة")), "p.date");
        foreach (var x in s.All("SELECT p.date,p.number,u.name,p.kind,p.before_tax,p.vat,p.wht,p.total,(SELECT COALESCE(SUM(l.total),0) FROM purchase_lines l WHERE l.purchase_id=p.id AND l.code='') FROM purchases p LEFT JOIN suppliers u ON u.id=p.supplier_id" + w5c.Sql + " ORDER BY p.id", r => (d: Date(r, 0), n: r.Str(1), c: r.Str(2), k: r.Str(3), b: r.Dbl(4), v: r.Dbl(5), w: r.Dbl(6), t: r.Dbl(7), g: R(r.Dbl(8))), w5c.Ps))
        {
            string desc = $"مشتريات {x.k} — {x.c}"; bool ex = PurchaseExpense.TryGetValue(x.k, out var ea); double exp = ex ? x.b : x.g; Add(x.d, x.n, ex ? ea! : $"مصروفات مشتريات {x.k} بدون صنف", exp, 0, desc, x.c); Add(x.d, x.n, AcClear, R(x.b - exp), 0, desc, x.c);
            Add(x.d, x.n, AcVat, x.v, 0, "ض.ق.م مشتريات", "ض.ق.م"); Add(x.d, x.n, AcWht, 0, x.w, $"خصم أ.ت.ص — {x.c}", x.c); Add(x.d, x.n, AcSupp, 0, x.t, desc, x.c);
        }
        // 5د) المخازن: الإضافة تزوّد المخزون، والصرف يحوّله لمصروف بالمتوسط المرجح
        foreach (var x in StockPostings(s)) if (Inside(x.D)) { Add(x.D, x.Doc, x.Deb, x.V, 0, x.Desc, x.Sub); Add(x.D, x.Doc, x.Cre, 0, x.V, x.Desc, x.Sub); }
        // 6) قيود اليومية
        var w6 = Per(new W().And("e.status=@s", ("s", "مسجل")), "e.date");
        foreach (var x in s.All("SELECT e.date,e.number,l.account,l.debit,l.credit,e.description,l.sub FROM journal_lines l JOIN journal_entries e ON e.id=l.entry_id" + w6.Sql, r => (d: Date(r, 0), n: r.Str(1), a: r.Str(2), deb: r.Dbl(3), cre: r.Dbl(4), t: r.Str(5) == "" ? "قيد يومية" : r.Str(5), sub: r.Str(6)), w6.Ps)) Add(x.d, x.n, x.a, x.deb, x.cre, x.t, x.sub);
        return E;
    }
    /// <summary>
    /// أسماء حسابات الأستاذ. ملاحظة مهمة: بايثون هنا بيقرا مفتاح name من account_options وهو بيرجّع label، فبيطلع الخمس حسابات الثابتة بس.
    /// منقول زي ما هو عشان النسخ الثلاثة تفضل متطابقة — لو اتصلّح في finance.py يتصلّح هنا.
    /// </summary>
    public static List<string> LedgerAccountNames() => new[] { AcCash, AcCust, AcSales, AcReturns, AcVat, AcBank, AcChecks, AcSupp, AcClear, AcWht, AcFx }.Concat(StockAccounts.SelectMany(a => new[] { a.Stock, a.Used })).Concat(MainAccounts()).Concat(LedgerEntries().Select(e => e.S("account")).Where(a => a != "").Distinct().OrderBy(a => a, StringComparer.Ordinal)).Distinct().ToList();
    static List<string> MainAccounts() { using var s = new Sess(); return s.All("SELECT name FROM account_nodes WHERE parent_id IS NULL ORDER BY sort,id", r => r.Str(0)); }
    public static List<Row> GeneralLedger(string? account, DateOnly? d1 = null, DateOnly? d2 = null)
    {
        string acc = T(account); double opening = 0;
        if (d1 is DateOnly a) foreach (var e in LedgerEntries(null, a.AddDays(-1))) if (e.S("account") == acc) opening += e.D("debit") - e.D("credit");
        var rows = LedgerEntries(d1, d2).Where(e => e.S("account") == acc).OrderBy(r => r.Dt("date")).ThenBy(r => r.S("doc"), StringComparer.Ordinal).ToList(); double bal = R(opening);
        var o = new List<Row> { new() { ["date"] = d1 ?? (rows.Count > 0 ? rows[0].Dt("date") : Today), ["doc"] = "", ["sub"] = "", ["desc"] = "رصيد أول المدة", ["debit"] = 0.0, ["credit"] = 0.0, ["bal"] = bal } };
        foreach (var r in rows) { bal = R(bal + r.D("debit") - r.D("credit")); r["bal"] = bal; o.Add(r); }
        return o;
    }
    public static (List<Row> Rows, Row Totals) TrialBalance(DateOnly? d1 = null, DateOnly? d2 = null)
    {
        var rows = LedgerEntries(d1, d2).GroupBy(e => e.S("account")).Select(g => { double d = g.Sum(x => x.D("debit")), c = g.Sum(x => x.D("credit")), n = R(d - c); return new Row { ["account"] = g.Key, ["debit"] = R(d), ["credit"] = R(c), ["bal_debit"] = n > 0 ? n : 0.0, ["bal_credit"] = n < 0 ? -n : 0.0 }; })
            .OrderBy(r => r.S("account"), StringComparer.Ordinal).ToList();
        var t = new Row(); foreach (var k in new[] { "debit", "credit", "bal_debit", "bal_credit" }) t[k] = R(rows.Sum(r => r.D(k))); return (rows, t);
    }

    public sealed record JLine(string Account, string Sub, double Debit, double Credit, string Notes);
    public static string AddJournalEntry(string? description, IEnumerable<JLine> lines, string user = "", DateOnly? date = null)
    {
        var clean = lines.Select(l => new JLine(T(l.Account), T(l.Sub), R(l.Debit), R(l.Credit), T(l.Notes))).Where(l => l.Account != "" && (l.Debit > 0 || l.Credit > 0)).ToList();
        if (clean.Count < 2) throw new FinError("القيد لازم يكون فيه سطرين على الأقل (مدين ودائن)");
        double td = R(clean.Sum(l => l.Debit)), tc = R(clean.Sum(l => l.Credit));
        if (Math.Abs(td - tc) > 0.01) throw new FinError($"القيد مش متوازن: إجمالي المدين {M(td)} ≠ إجمالي الدائن {M(tc)}");
        string num;
        using (var s = new Sess(true))
        {
            num = Next(s, "journal_entries", "JE", "je_next"); long id = s.Insert("journal_entries", ("number", num), ("date", date ?? Today), ("description", T(description)), ("status", "مسجل"), ("cancel_reason", ""), ("created_by", user), ("created_at", DateTime.Now)); int i = 0;
            foreach (var l in clean) s.Insert("journal_lines", ("entry_id", id), ("account", l.Account), ("sub", l.Sub), ("debit", l.Debit), ("credit", l.Credit), ("notes", l.Notes), ("sort", i++)); s.Commit();
        }
        Audit("قيد يومية", num, $"{M(td)} — {T(description)}", user); return num;
    }
    public static List<Row> JournalList(DateOnly? d1 = null, DateOnly? d2 = null, string q = "")
    {
        var w = new W().And("status=@s", ("s", "مسجل")).From("date", d1).To("date", d2).Like(q, "number", "description"); using var s = new Sess();
        return s.All("SELECT e.id,e.number,e.date,e.description,e.created_by,(SELECT COALESCE(SUM(debit),0) FROM journal_lines l WHERE l.entry_id=e.id) FROM journal_entries e" + w.Sql + " ORDER BY e.date DESC,e.id DESC" + Top(3000), r => new Row { ["id"] = r.Lng(0), ["number"] = r.Str(1), ["date"] = Date(r, 2), ["description"] = r.Str(3), ["user"] = r.Str(4), ["total"] = R(r.Dbl(5)) }, w.Ps);
    }

    public sealed record JEntry(long Id, string Number, DateOnly Date, string Description, string Status, double Total, string User, List<Row> Lines);
    public static JEntry? JournalEntry(long id)
    {
        using var s = new Sess();
        var hs = s.All("SELECT id,number,date,description,status,created_by FROM journal_entries WHERE id=@i",
            r => new Row { ["id"] = r.Lng(0), ["number"] = r.Str(1), ["date"] = Date(r, 2), ["description"] = r.Str(3), ["status"] = r.Str(4), ["user"] = r.Str(5) }, ("i", id));
        if (hs.Count == 0) return null;
        var h = hs[0];
        var lines = s.All("SELECT account,sub,debit,credit,notes FROM journal_lines WHERE entry_id=@i ORDER BY sort,id",
            r => new Row { ["account"] = r.Str(0), ["sub"] = r.Str(1), ["debit"] = R(r.Dbl(2)), ["credit"] = R(r.Dbl(3)), ["notes"] = r.Str(4) }, ("i", id));
        double td = R(lines.Sum(l => (double)l["debit"]!));
        return new JEntry((long)h["id"]!, (string)h["number"]!, (DateOnly)h["date"]!, (string)h["description"]!, (string)h["status"]!, td, (string)h["user"]!, lines);
    }

    public static string ReverseJournalEntry(long id, string user = "", DateOnly? date = null)
    {
        var e = JournalEntry(id) ?? throw new FinError("القيد مش موجود");
        if (e.Status != "مسجل") throw new FinError("القيد ملغي أو معكوس بالفعل");
        var rev = e.Lines.Select(l => new JLine((string)l["account"]!, (string)l["sub"]!, (double)l["credit"]!, (double)l["debit"]!, (string)l["notes"]!)).ToList();
        string desc = $"قيد عكسي للقيد {e.Number}" + (e.Description != "" ? $" — {e.Description}" : "");
        return AddJournalEntry(desc, rev, user, date ?? Today);
    }

    // ------------------------------------------------------------------ تصنيف الحسابات والقوائم المالية
    public static readonly string[] AccClasses = { "أصل", "خصم", "حقوق ملكية", "إيراد", "مصروف" };
    static Dictionary<string, string> ClassOverrides() { try { var v = Setting("account_classes"); return v == "" ? new() : JsonSerializer.Deserialize<Dictionary<string, string>>(v) ?? new(); } catch { return new(); } }
    public static void SetAccountClass(string name, string cls)
    {
        var ov = ClassOverrides(); name = T(name); if (cls != "") ov[name] = cls; else ov.Remove(name);
        SetSetting("account_classes", JsonSerializer.Serialize(ov, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }
    public static string AccountClass(string name, Dictionary<string, string>? ov = null)
    {
        string n = T(name); ov ??= ClassOverrides(); if (ov.TryGetValue(n, out var c)) return c; bool Has(params string[] w) => w.Any(n.Contains);
        if (n is AcCash or AcBank or AcCust or AcChecks) return "أصل"; if (n is AcClear or AcTransfer) return "أصل"; if (n is AcSales or AcReturns) return "إيراد"; if (n == AcVat) return "خصم"; if (n is AcCount or AcFx) return "مصروف"; if (n == AcOpen) return "حقوق ملكية";
        if (n is "المرتبات" or "م إدارية وعمومية" or "إدارة عموم" or "وسائل نقل وانتقال" or "صيانة وإصلاحات") return "مصروف"; if (n is "مباني وإنشاءات" or "مبالغ تحت التسوية") return "أصل";      // حسابات الشجرة الجاهزة كانت «غير مصنّف» فبتوقع من قايمة الدخل
        if (ExpenseCats.Contains(n) || Has("مصروف", "مصاريف")) return "مصروف";
        if (Has("إيراد", "ايراد", "مبيعات")) return "إيراد";
        if (Has("مورد", "دائنون", "قرض", "التزام", "ضريبة", "ض.ق.م", "أ.ت.ص")) return "خصم";
        if (Has("رأس المال", "رأس مال", "ملكية", "محتجز", "أرباح مرحّلة")) return "حقوق ملكية";
        if (Has("عميل", "عملاء", "مدين", "مخزون", "خزنة", "خزينة", "بنك", "صندوق", "عهدة", "أصول", "أصل")) return "أصل";
        return "غير مصنّف";
    }
    public sealed record Line(string Account, double Amount);
    public sealed record Income(List<Line> Revenues, List<Line> Expenses, double TotalRevenue, double TotalExpense, double NetProfit, List<string> Unclassified);
    public sealed record Sheet(List<Line> Assets, List<Line> Liabilities, List<Line> Equity, double NetProfit, double TotalAssets, double TotalLiabilities, double TotalEquity, double TotalLiabEquity, bool Balanced, List<string> Unclassified);
    static (Dictionary<string, List<Line>> By, List<string> Un) Classify(DateOnly? d1, DateOnly? d2)
    {
        var ov = ClassOverrides(); var by = AccClasses.ToDictionary(c => c, _ => new List<Line>()); var un = new List<string>();
        foreach (var r in TrialBalance(d1, d2).Rows)
        {
            string a = r.S("account"), c = AccountClass(a, ov); double n = R(r.D("debit") - r.D("credit"));
            if (by.TryGetValue(c, out var l)) l.Add(new(a, c is "أصل" or "مصروف" ? n : R(-n))); else if (c == "غير مصنّف" && Math.Abs(n) > .001) un.Add(a);
        }
        return (by, un);
    }
    public static Income IncomeStatement(DateOnly? d1 = null, DateOnly? d2 = null)
    { var (b, un) = Classify(d1, d2); double tr = R(b["إيراد"].Sum(x => x.Amount)), te = R(b["مصروف"].Sum(x => x.Amount)); return new(b["إيراد"], b["مصروف"], tr, te, R(tr - te), un); }
    public static Sheet BalanceSheet(DateOnly? d1 = null, DateOnly? d2 = null)
    {
        var (b, un) = Classify(d1, d2); double np = IncomeStatement(d1, d2).NetProfit, ta = R(b["أصل"].Sum(x => x.Amount)), tl = R(b["خصم"].Sum(x => x.Amount)), te = R(b["حقوق ملكية"].Sum(x => x.Amount) + np);
        return new(b["أصل"], b["خصم"], b["حقوق ملكية"], np, ta, tl, te, R(tl + te), Math.Abs(ta - (tl + te)) < .01, un);
    }
    public static List<(string Account, string Class, bool Custom)> AccountsWithClass()
    { var ov = ClassOverrides(); return TrialBalance().Rows.Select(r => r.S("account")).Union(LedgerAccountNames()).OrderBy(x => x, StringComparer.Ordinal).Select(n => (n, AccountClass(n, ov), ov.ContainsKey(n))).ToList(); }

    // ------------------------------------------------------------------ الأصول الثابتة
    public static readonly string[] AssetCats = { "مباني وإنشاءات", "آلات ومعدات", "أثاث وتجهيزات", "سيارات ووسائل نقل", "أجهزة حاسب", "عدد وأدوات", "أخرى" };
    public static string AddAsset(string? name, double cost, int life, DateOnly? purchase = null, double salvage = 0, string category = "", string user = "", string? notes = "")
    {
        cost = R(cost); name = T(name);
        if (name == "") throw new FinError("اكتب اسم الأصل"); if (cost <= 0) throw new FinError("اكتب تكلفة الأصل"); if (life <= 0) throw new FinError("اكتب العمر الإنتاجي بالسنين");
        string num;
        using (var s = new Sess(true)) { num = Next(s, "fixed_assets", "FA", "fa_next"); s.Insert("fixed_assets", ("number", num), ("name", name), ("category", category), ("cost", cost), ("salvage", R(salvage)), ("life_years", life), ("purchase_date", purchase ?? Today), ("method", "قسط ثابت"), ("status", "مسجل"), ("notes", T(notes)), ("created_by", user), ("created_at", DateTime.Now)); s.Commit(); }
        Audit("أصل ثابت", num, $"{M(cost)} — {name}", user); return num;
    }
    public static (double Monthly, double Accumulated, double Book) Depreciation(double cost, double salvage, int life, DateOnly bought, DateOnly? until = null)
    {
        var u = until ?? Today; double dep = Math.Max(0.0, R(cost - salvage)), mo = life != 0 ? R(dep / (life * 12)) : 0; int n = Math.Min(life * 12, Math.Max(0, (u.Year - bought.Year) * 12 + u.Month - bought.Month));
        double acc = Math.Min(dep, R(mo * n)); return (mo, acc, R(cost - acc));
    }
    public static List<Row> Assets(DateOnly? until = null, string q = "")
    {
        var w = new W().And("status=@s", ("s", "مسجل")).Like(q, "number", "name"); using var s = new Sess();
        return s.All("SELECT id,number,name,category,cost,salvage,life_years,purchase_date,notes FROM fixed_assets" + w.Sql + " ORDER BY purchase_date DESC,id DESC" + Top(5000), r =>
        { var d = Depreciation(r.Dbl(4), r.Dbl(5), r.Int(6), Date(r, 7) ?? Today, until); return new Row { ["id"] = r.Lng(0), ["number"] = r.Str(1), ["name"] = r.Str(2), ["category"] = r.Str(3), ["cost"] = R(r.Dbl(4)), ["salvage"] = R(r.Dbl(5)), ["life_years"] = r.Lng(6), ["purchase_date"] = Date(r, 7), ["monthly"] = d.Monthly, ["accumulated"] = d.Accumulated, ["book"] = d.Book, ["notes"] = r.Str(8) }; }, w.Ps);
    }
    public static string DisposeAsset(long id, string? reason, string user = "")
    {
        string num;
        using (var s = new Sess(true))
        {
            var a = s.All("SELECT number,status,notes FROM fixed_assets WHERE id=@i", r => (n: r.Str(0), st: r.Str(1), t: r.Str(2)), ("i", id)).FirstOrDefault(); if (a.st != "مسجل") throw new FinError("الأصل مش موجود أو مستبعد بالفعل");
            Trash.Hidden(s, Trash.Cancel, Trash.FinSec, "أصل ثابت", $"{a.n} — {s.One("SELECT name FROM fixed_assets WHERE id=@i", ("i", id))}", "fixed_assets", id, "status", "مسجل", reason ?? "", user);
            s.Exec("UPDATE fixed_assets SET status=@s, notes=@n WHERE id=@i", ("s", "مستبعد"), ("n", (a.t + " | استبعاد: " + (reason ?? "")).Trim(' ', '|')), ("i", id)); s.Commit(); num = a.n;
        }
        Audit("استبعاد أصل", num, reason ?? "", user); return num;
    }

    // ------------------------------------------------------------------ الرقابة والتدقيق
    static readonly string[] FinActions = { "صرف نقدية", "إلغاء سند صرف", "خزنة وارد", "خزنة منصرف", "إيداع بنكي", "سحب بنكي", "شيك مرتد", "شيك محصّل", "شيك تحت التحصيل", "اعتماد سند", "إلغاء اعتماد", "تحصيل من عميل", "إلغاء إيصال", "دفعة لمورد", "إلغاء دفعة" };
    public static List<Row> AuditRows(DateOnly? d1 = null, DateOnly? d2 = null, string action = "", string q = "", int limit = 1500)
    {
        var w = new W().And("(" + string.Join(" OR ", FinActions.Select((_, i) => $"action LIKE @f{i}")) + ")", FinActions.Select((a, i) => ("f" + i, (object?)(a + "%"))).ToArray());
        if (d1 is DateOnly a1) w.And("at>=@a1", ("a1", a1.ToDateTime(TimeOnly.MinValue))); if (d2 is DateOnly a2) w.And("at<@a2", ("a2", a2.AddDays(1).ToDateTime(TimeOnly.MinValue)));
        if (action != "") w.And("action=@act", ("act", action)); w.Like(q, "target", "details", "username"); using var s = new Sess();
        return s.All("SELECT id,at,username,action,target,details,computer FROM audit_log" + w.Sql + " ORDER BY at DESC" + Top(limit), r => new Row { ["id"] = r.Lng(0), ["at"] = Stamp(r, 1)?.ToString("dd/MM/yyyy HH:mm") ?? "", ["user"] = r.Str(2), ["action"] = r.Str(3), ["target"] = r.Str(4), ["details"] = r.Str(5), ["computer"] = r.Str(6) }, w.Ps);
    }
    public static List<string> AuditActions() { using var s = new Sess(); return s.All("SELECT DISTINCT action FROM audit_log", r => r.Str(0)).Where(a => a != "" && FinActions.Any(f => a.StartsWith(f, StringComparison.Ordinal))).OrderBy(a => a, StringComparer.Ordinal).ToList(); }
    public static (int Total, int Create, int Cancel) AuditStats(DateOnly? d1 = null, DateOnly? d2 = null)
    { var r = AuditRows(d1, d2, limit: 100000); return (r.Count, r.Count(x => x.S("action") is "صرف نقدية" or "خزنة وارد" or "خزنة منصرف"), r.Count(x => x.S("action").Contains("إلغاء"))); }

    // ------------------------------------------------------------------ العملاء (services.customer_balance / all_customer_balances / reports2 كشف حساب عميل)
    /// <summary>العملاء للقوايم. stopped: ومعاهم الموقوفين (لكشف الحساب — حسابهم لازم يفضل متاح).</summary>
    public static List<(long Id, string Label, string Name, string Code, string Kind, string Phone)> Customers(bool stopped = false)
    {
        using var s = new Sess(); return s.All("SELECT id,name,old_code,kind,phone,active FROM customers" + (stopped ? "" : " WHERE active=1") + " ORDER BY kind,name", r => (r.Lng(0), r.Str(1) + (r.Str(2) != "" ? $"  — {r.Str(2)}" : "") + (r.Lng(5) != 0 ? "" : " (موقوف)"), r.Str(1), r.Str(2), r.Str(3), r.Str(4)));
    }
    public static (double Balance, double Limit) CustomerBalance(long id)
    {
        using var s = new Sess(); double Q(string k) => s.Num("SELECT COALESCE(SUM(total),0) FROM invoices WHERE customer_id=@i AND kind=@k AND status=@s", ("i", id), ("k", k), ("s", "نهائية"));
        return (R2(Q("sale") - Q("return") - s.Num("SELECT COALESCE(SUM(amount),0) FROM payments WHERE customer_id=@i AND status=@s", ("i", id), ("s", "مسجل"))), R2(s.Num("SELECT credit_limit FROM customers WHERE id=@i", ("i", id))));
    }
    public static (List<Row> Rows, Row Totals) AllCustomerBalances(string q = "")
    {
        using var s = new Sess(); Dictionary<long, double> By(string k) => s.All("SELECT customer_id,COALESCE(SUM(total),0) FROM invoices WHERE status=@s AND kind=@k GROUP BY customer_id", r => (r.Lng(0), r.Dbl(1)), ("s", "نهائية"), ("k", k)).ToDictionary(x => x.Item1, x => x.Item2);
        var sales = By("sale"); var rets = By("return"); var pays = s.All("SELECT customer_id,COALESCE(SUM(amount),0) FROM payments WHERE status=@s GROUP BY customer_id", r => (r.Lng(0), r.Dbl(1)), ("s", "مسجل")).ToDictionary(x => x.Item1, x => x.Item2); q = T(q).ToLowerInvariant(); var rows = new List<Row>();
        foreach (var c in s.All("SELECT id,name,old_code,tax_id,active,kind FROM customers", r => (id: r.Lng(0), n: r.Str(1), code: r.Str(2), tax: r.Str(3), on: r.Lng(4) != 0, usd: r.Str(5) == "export")))
        {
            double deb = R2(sales.GetValueOrDefault(c.id) - rets.GetValueOrDefault(c.id)), cre = R2(pays.GetValueOrDefault(c.id)), net = R2(deb - cre); if (deb == 0 && cre == 0) continue; if (!c.on && net == 0) continue;
            if (q != "" && !c.n.Hit(q) && !c.code.Hit(q) && !c.tax.Hit(q)) continue;
            rows.Add(new Row { ["id"] = c.id, ["name"] = c.n + (c.on ? "" : " (موقوف)"), ["code"] = c.code, ["debit"] = deb, ["credit"] = cre, ["net"] = net, ["usd"] = c.usd, ["cur"] = c.usd ? "$" : "ج.م", ["status"] = net > 0 ? "مدين عليه" : net < 0 ? "دائن له" : "مسدّد" });
        }
        rows = rows.OrderBy(r => r.B("usd")).ThenByDescending(r => r.D("net")).ToList(); var eg = rows.Where(r => !r.B("usd")).ToList(); var us = rows.Where(r => r.B("usd")).ToList(); double td = R2(eg.Sum(r => r.D("debit"))), tc = R2(eg.Sum(r => r.D("credit")));      // الدولار مابيتجمعش على الجنيه
        return (rows, new Row { ["usd_net"] = R2(us.Sum(r => r.D("net"))), ["usd_count"] = us.Count, ["debit"] = td, ["credit"] = tc, ["net"] = R2(td - tc), ["count"] = rows.Count, ["active"] = rows.Count(r => r.D("net") != 0) });
    }
    /// <summary>كشف حساب عميل — reports2.run: كل الفواتير (آجل ونقدي) قصاد التحصيل.</summary>
    public static (List<Row> Rows, double Final) CustomerStatement(long cid, DateOnly d1, DateOnly d2)
    {
        using var s = new Sess();
        var inv = s.All("SELECT date,id,number,total,kind,payment FROM invoices WHERE customer_id=@i AND status=@s ORDER BY date,id", r => (d: Date(r, 0) ?? Today, t: 0, id: r.Lng(1), n: r.Str(2), a: r.Dbl(3), k: r.Str(4), p: r.Str(5), rf: ""), ("i", cid), ("s", "نهائية"));
        var pay = s.All("SELECT date,id,number,amount,method,ref FROM payments WHERE customer_id=@i AND status=@s ORDER BY date,id", r => (d: Date(r, 0) ?? Today, t: 1, id: r.Lng(1), n: r.Str(2), a: r.Dbl(3), k: r.Str(4), p: "", rf: r.Str(5)), ("i", cid), ("s", "مسجل"));
        double bal = inv.Where(i => i.d < d1).Sum(i => i.k == "sale" ? i.a : -i.a) - pay.Where(p => p.d < d1).Sum(p => p.a); var o = new List<Row>();
        void Add(DateOnly d, string n, string t, double deb, double cre) => o.Add(new Row { ["date"] = d, ["doc"] = n, ["desc"] = t, ["debit"] = R(deb), ["credit"] = R(cre), ["bal"] = R(bal) }); Add(d1, "", "رصيد أول المدة", 0, 0);
        foreach (var e in inv.Concat(pay).Where(e => e.d >= d1 && e.d <= d2).OrderBy(e => e.d).ThenBy(e => e.t).ThenBy(e => e.id))
        {
            if (e.t == 1) { bal -= e.a; Add(e.d, e.n, $"تحصيل {e.k}" + (e.rf != "" ? $" {e.rf}" : ""), 0, e.a); }
            else if (e.k == "sale") { bal += e.a; Add(e.d, e.n, $"فاتورة {e.p}", e.a, 0); }
            else { bal -= e.a; Add(e.d, e.n, "مرتجع / إشعار خصم", 0, e.a); }
        }
        return (o, R(bal));
    }
}
