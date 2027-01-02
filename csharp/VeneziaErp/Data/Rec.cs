using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VeneziaErp.Data;

/// <summary>معاينة وتعديل ومسح أي سجل — نقل sales/records.py. القواعد نفسها جاية من assets/records.json (بيتولّد من البايثون) فالتلات برامج بيمشوا على نفس الجدول.</summary>
public static partial class Fin
{
    public static class Rec
    {
        public const string EditAct = "تعديل", DelAct = "مسح", Mark = "@أزرار"; const string H = "الشؤون الإدارية", C_ = "التكاليف", ItSec = "عهد تكنولوجيا المعلومات", ClSec = "العيادة والخدمات الطبية", Stk = "المخازن";
        public sealed record Field(string Key, string Label, string Kind, string[]? Options, bool Need, bool Strict, int Length, bool Null, bool Unique);
        public sealed record State(string Field, string[] Off, string Mode);
        public sealed record Spec(int Group, Field[] Fields, (string Name, string Kind)[] Cols, State? State);
        public sealed class Info { public string Table = "", Kind = "", Section = "", Title = "", NoEdit = "", NoRemove = "", Verb = ""; public long Id; public int Group; public List<(string, string)> Pairs = new(); public List<string> Heads = new(); public List<string[]> Lines = new(); public List<(Field F, string Value)> Fields = new(); public List<string> History = new(); }

        static readonly JsonElement J = Load(); public static readonly Dictionary<string, Spec> Tables = new(); static readonly Dictionary<string, string> Label = Map("label"); public static readonly Dictionary<string, string> ByScreen = Map("by_screen");
        static readonly Dictionary<string, string[]> Also = Lists("also"); public static readonly Dictionary<string, string[]> Perms = Lists("perms"); static readonly string[] Heads_ = Arr(J.GetProperty("heads")), Auto = Arr(J.GetProperty("auto_moves")); static readonly HashSet<string> Hide = Arr(J.GetProperty("hide")).ToHashSet();
        public static readonly string[] WhTabs = Arr(J.GetProperty("wh_tabs")); public static readonly (string Group, string[] Screens)[] Nav = J.GetProperty("nav").EnumerateArray().Select(x => (x[0].GetString()!, Arr(x[1]))).ToArray();
        static readonly Dictionary<string, (string Table, string Fk, (string, string)[] Cols)> Child = J.GetProperty("child").EnumerateObject().ToDictionary(x => x.Name, x => (x.Value[0].GetString()!, x.Value[1].GetString()!, Cols(x.Value[2])));
        static Rec()
        {
            foreach (var t in J.GetProperty("tables").EnumerateObject())
            {
                var v = t.Value; var st = v.GetProperty("state");
                Tables[t.Name] = new(v.GetProperty("group").GetInt32(), v.GetProperty("fields").EnumerateArray().Select(f => new Field(f.GetProperty("key").GetString()!, f.GetProperty("label").GetString()!, f.GetProperty("kind").GetString()!, f.GetProperty("options").ValueKind == JsonValueKind.Array ? Arr(f.GetProperty("options")) : null, f.GetProperty("need").GetBoolean(), f.GetProperty("strict").GetBoolean(), f.GetProperty("length").GetInt32(), f.GetProperty("null").GetBoolean(), f.GetProperty("unique").GetBoolean())).ToArray(),
                    Cols(v.GetProperty("cols")), st.ValueKind == JsonValueKind.Null ? null : new(st.GetProperty("field").GetString()!, Arr(st.GetProperty("off")), st.GetProperty("mode").GetString()!));
            }
        }
        static JsonElement Load() { using var s = typeof(Rec).Assembly.GetManifestResourceStream(typeof(Rec).Assembly.GetManifestResourceNames().First(n => n.EndsWith("records.json")))!; return JsonDocument.Parse(s).RootElement.Clone(); }
        static string[] Arr(JsonElement e) => e.EnumerateArray().Select(x => x.GetString()!).ToArray(); static (string, string)[] Cols(JsonElement e) => e.EnumerateArray().Select(x => (x[0].GetString()!, x[1].GetString()!)).ToArray();
        static Dictionary<string, string> Map(string k) => J.GetProperty(k).EnumerateObject().ToDictionary(x => x.Name, x => x.Value.GetString()!); static Dictionary<string, string[]> Lists(string k) => J.GetProperty(k).EnumerateObject().ToDictionary(x => x.Name, x => Arr(x.Value));

        // -------------------------------------------------------------- الصلاحيات (نفس صيغة screen_perms)
        public static string Token(string screen, string act) => $"{act}:{screen}";
        /// <summary>أسماء شاشات السي شارب اللي بتختلف عن أسماء الصلاحيات في البايثون.</summary>
        static readonly Dictionary<string, string> Alias = new() { ["بوابة الأمن (خروج الشحنات)"] = "اعتماد خروج الشحنات", ["بوابة الأمن النقدي (خروج)"] = "اعتماد خروج الشحنات", ["فواتير المبيعات النقدية"] = "فواتير المبيعات المحلية", ["فواتير التصدير"] = "مراجعة وفوترة التصدير", ["توجيه إذن الصرف للمخزن (تصدير)"] = "إذون مخزن التصدير (CPS)",
            ["إصدار إذن التسليم والفاتورة تصدير"] = "إذون مخزن التصدير (CPS)", ["حاسبة تكلفة التعبئة للمتر"] = "حاسبة تكلفة المتر المربع", ["إذون التسليم (الأرشيف)"] = "إذون تسليم محلي (الأرشيف)" };
        public static string ScreenOf(string s) => Alias.GetValueOrDefault(s, s);
        public static bool CanAct(string screen, string act, string table = "")
        {
            var u = Session.Current; if (u == null) return false; if (u.IsAdmin) return true; screen = ScreenOf(screen);
            if (u.Screens.Contains(Mark)) return u.Screens.Contains(Token(screen, act)); if (table is "customers" or "items" or "users") return Session.Has(table);
            // المسودة/المرفوض: اللي بيعمل التصاريح هو اللي بيعدّلها (نافذة التصريح نفسها بتقفل أي حالة تانية) — زي «فتح / تعديل» في البايثون
            if (table == "permits" && act == EditAct && screen.StartsWith("تصاريح مبيعات")) return Session.Has("edit_records") || Session.Has(screen.Contains("نقدي") ? new[] { "permits", "cash_sales" } : screen.Contains("تصدير") ? new[] { "permits", "export_sales" } : new[] { "permits" }); return act == EditAct && Session.Has("edit_records");
        }
        public static bool CanSee(string screen) => Session.CanSee(ScreenOf(screen), Perms.GetValueOrDefault(ScreenOf(screen)) ?? Array.Empty<string>());
        public static string TableOf(string screen) => ByScreen.GetValueOrDefault(ScreenOf(screen), "");
        public static bool HasActs(string screen) { screen = ScreenOf(screen); return WhTabs.Contains(screen) || Also.ContainsKey(screen) || ByScreen.TryGetValue(screen, out var t) && Tables.TryGetValue(t, out var s) && s.Group != 4; }
        public static bool Writable(string screen, string table) { string s = ScreenOf(screen); if (WhTabs.Contains(s)) s = "المخازن (كل المخازن)"; return table != "" && (ByScreen.GetValueOrDefault(s) == table || Also.TryGetValue(s, out var l) && l.Contains(table)); }

        // -------------------------------------------------------------- القراءة
        static string T(string n) => Regex.IsMatch(n, "^[a-z_]+$") && (Tables.ContainsKey(n) || Child.Values.Any(c => c.Table == n)) ? n : throw new FinError("جدول مش معروف");
        static Row Read(DbDataReader r, (string Name, string Kind)[] cols)
        {
            var d = new Row(); int i = 0;
            foreach (var (n, k) in cols) { d[n] = r.IsDBNull(i) ? null : k switch { "date" => Date(r, i), "stamp" => Stamp(r, i), "num" => r.Dbl(i), "int" => r.Lng(i), "bool" => r.Lng(i) != 0, _ => r.Str(i) }; i++; } return d;
        }
        static string Sel((string Name, string Kind)[] cols) => string.Join(",", cols.Select(c => $"[{c.Name}]"));
        static Row Get(Sess s, string table, long id) { if (!Tables.TryGetValue(table, out var sp)) throw new FinError("السجل ده للمعاينة من شاشته بس"); var l = s.All($"SELECT {Sel(sp.Cols)} FROM {T(table)} WHERE id=@i", r => Read(r, sp.Cols), ("i", id)); return l.Count > 0 ? l[0] : throw new FinError("السجل مش موجود (يمكن اتمسح)"); }
        static string Name(Sess s, string table, object? id, string col = "name") => id == null ? "" : s.One($"SELECT {col} FROM {table} WHERE id=@i", ("i", id)) as string ?? "";
        static string Emp(Sess s, object? id) => id == null ? "" : s.All("SELECT code,name FROM employees WHERE id=@i", r => $"{r.Str(0)} — {r.Str(1)}", ("i", id)).FirstOrDefault() ?? "";
        static string Gn(double v) => v.ToString("0.######", CultureInfo.InvariantCulture); static string Dy(Row o, string k) => o.Dt(k) is DateOnly d ? d.ToString("dd/MM/yyyy") : "None"; static string St(Row o, string k, string f = "dd/MM/yyyy HH:mm") => o.TryGetValue(k, out var v) && v is DateTime t ? t.ToString(f) : "";
        static (string Sec, string Kind, string Title) Head(Sess s, string t, Row o)
        {
            string Ch() => o.S("channel") switch { "cash" => "المبيعات النقدية", "export" => "مبيعات التصدير", _ => "المبيعات المحلية" }; string E(string x) => string.Join(" — ", new[] { Emp(s, o["employee_id"]), x }.Where(y => y != "")); string N = o.S("number"); string Cu() => Name(s, "customers", o["customer_id"]);
            var (a, b, c) = t switch
            {
                "invoices" => (Ch(), o.S("kind") == "return" ? "مرتجع" : "فاتورة", $"{N} — {Cu()} — {M(o.D("total"))}"), "permits" => (Ch(), "تصريح بيع", $"{N} — {Cu()} — {M(o.D("total"))}"), "deliveries" => (Stk, "إذن تسليم", $"{N} / {o.S("cp_number")} — {Cu()} — {Gn(o.D("boxes"))} كرتونة"),
                "items" => ("المبيعات المحلية", "صنف", $"{o.S("code")} — {o.S("name")}"), "customers" => (o.S("kind") == "export" ? "مبيعات التصدير" : "المبيعات المحلية", "عميل", o.S("name")), "spare_parts" => (Stk, "قطعة غيار", $"{o.S("code")} — {o.S("name")}"),
                "payments" => (FinSec_, "إيصال تحصيل", $"{N} — {Cu()} — {M(o.D("amount"))} {o.S("method")}"), "expenses" => (FinSec_, "سند صرف", $"{N} — {(o.S("notes") != "" ? o.S("notes") : o.S("category"))} — {M(o.D("amount"))}"), "purchases" => (FinSec_, "فاتورة مشتريات", $"{N} — {Name(s, "suppliers", o["supplier_id"])} — {M(o.D("total"))}"),
                "supplier_payments" => (FinSec_, "دفعة مورد", $"{N} — {Name(s, "suppliers", o["supplier_id"])} — {M(o.D("amount"))}"), "suppliers" => (FinSec_, "مورد", o.S("name")), "account_nodes" => (FinSec_, "حساب توجيه", o.S("name")), "journal_entries" => (FinSec_, "قيد يومية", $"{N} — {o.S("description")}"), "fixed_assets" => (FinSec_, "أصل ثابت", $"{N} — {o.S("name")}"),
                "cash_moves" => (FinSec_, "حركة خزنة", $"{N} — {(o.S("reason") != "" ? o.S("reason") : o.S("account"))} — {M(o.D("amount"))}"), "bank_moves" => (FinSec_, "حركة بنك", $"{N} — {o.S("bank")} — {M(o.D("amount"))}"), "withhold_lines" => (FinSec_, "سطر نموذج 41", $"{o.S("name")} — {M(o.D("amount"))}"), "exchange_rates" => ("مبيعات التصدير", "سعر دولار", $"{o.Dt("date"):yyyy-MM} — {Gn(o.D("rate"))}"),
                "stock_moves" => (Stk, "حركة مخزن", $"{o.S("kind")} — {Name(s, "items", o["item_id"])} — {Gn(o.D("boxes") != 0 ? o.D("boxes") : o.D("qty"))}"), "spare_part_moves" => (Stk, "حركة قطع غيار", $"{N} — {o.S("direction")} — {Gn(o.D("qty"))}"), "equipment" => (Stk, "معدة", $"{o.S("code")} — {o.S("name")}"), "spare_suppliers" => (Stk, "مورد قطع غيار", o.S("name")), "contractors" => (Stk, "مقاول / خارجي", o.S("name")), "custodies" => (Stk, "عهدة شخصية", $"{N} — {o.S("recipient")} — {o.S("item_desc")}"),
                "archive_deliveries" => ("المبيعات المحلية", "إذن أرشيف", N != "" ? N : o.S("id")), "recipes" => (C_, "خلطة", $"{o.S("code")} — {o.S("name")}"), "design_cards" => (C_, "بطاقة تصميم", $"{o.S("code")} — {o.S("name")}"), "cost_bom" => (C_, "معيار تعبئة", o.S("size")), "production_runs" => (C_, "حصر إنتاج", $"{Dy(o, "date")} — {o.S("design")} — {o.S("size")}"), "employees" => (H, "موظف", $"{o.S("code")} — {o.S("name")}"), "stations" => (H, "مكنة حضور", o.S("name")),
                "card_swipes" => (H, "ضربة كارت", E($"{o.S("kind")} — {St(o, "swipe_at")}")), "employee_balances" => (H, "رصيد إجازات", E(o.S("year"))), "payroll_entries" => (H, "مرتب شهر", E($"{o.S("year")}/{o.S("month")}")), "tamayoz_entries" => (H, "تميز شهر", E($"{o.S("year")}/{o.S("month")}")), "employee_salaries" => (H, "استحقاق موظف", E("")), "audit_log" => ("الإدارة", "سجل حركة", $"{o.S("action")} — {o.S("target")}"), "users" => ("الإدارة", "مستخدم", $"{o.S("username")} — {o.S("full_name")}"),
                "employee_effects" => (H, "مؤثر موظف", E($"{o.S("effect")} — {Dy(o, "date")}")), "employee_shift_days" => (H, "وردية موظف", E($"{o.S("shift")} — {Dy(o, "date")}")), "warnings" => (H, "إنذار / جزاء", E($"{o.S("kind")} — {Dy(o, "date")}")), "certificates" => (H, "شهادة", E($"{o.S("kind")} — {Dy(o, "date")}")), "penalty_entries" => (H, "جزاء / تلفيات", E("")), "leave_reconciles" => (H, "إقرار إجازات", E("")), "cashbox_receipts" => (H, "إيصال خزينة", E("")),
                "employee_exits" => (H, "إذن خروج", E(Dy(o, "date"))), "clinic_visits" => (ClSec, "زيارة عيادة", E($"{o.S("complaint")} — {Dy(o, "date")}")), "it_custody" => (ItSec, "عهدة", E(o.S("item"))), "postal_letters" => (H, "مراسلة", o.S("to_name")), _ => ("أخرى", t, N != "" ? N : $"#{o.S("id")}")
            };
            return (a, b, Cut(c == "" ? $"#{o.S("id")}" : c, 300));
        }
        const string FinSec_ = Trash.FinSec;
        static string Show(Sess s, string k, object? v)
        {
            if (v is long id && id != 0) { if (k == "employee_id") return Emp(s, v); string? t = k switch { "customer_id" => "customers", "supplier_id" => "suppliers", "item_id" => "items", "warehouse_id" => "warehouses", _ => null }; if (t != null) return Name(s, t, v); if (k is "permit_id") return Name(s, "permits", v, "number"); if (k is "invoice_id") return Name(s, "invoices", v, "number"); }
            return v switch { null => "", bool b => b ? "نعم" : "لا", double d => M(d), DateTime t => t.ToString("dd/MM/yyyy HH:mm"), DateOnly d => d.ToString("dd/MM/yyyy"), string x when k is "channel" or "kind" => x switch { "local" => "محلي", "cash" => "نقدي", "export" => "تصدير", "sale" => "بيع", "return" => "مرتجع", _ => x }, _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "" };
        }
        static List<(string, string)> Pairs(Sess s, Row o, (string Name, string Kind)[] cols)
        {
            var l = new List<(string, string)>(); bool code = cols.Any(c => c.Name == "code");
            foreach (var (k, _) in cols) { if (Hide.Contains(k) && !(k == "item_id" && !code) || !Label.TryGetValue(k, out var lb)) continue; var v = o[k]; if (v is null or "" || v is 0.0 or 0L && k is not ("amount" or "total")) continue; l.Add((lb, Show(s, k, v))); } return l;
        }

        // -------------------------------------------------------------- القواعد
        static string Linked(Sess s, string t, Row o)
        {
            if (t == "stock_moves") { if (o.S("kind").StartsWith("تحويل")) return "دي حركة تحويل بين مخزنين — اعمل تحويل عكسي عشان المخزنين يتظبطوا سوا"; if (o["invoice_id"] != null || Auto.Any(a => o.S("kind").StartsWith(a))) return "الحركة دي أثر مستند — عدّل أو ألغي المستند نفسه وهي هتتظبط لوحدها"; }
            if (t == "cash_moves" && o.S("number") != "" && s.One("SELECT number FROM bank_moves WHERE cash_move_number=@n", ("n", o.S("number"))) is string b) return $"الحركة دي تبع حركة البنك {b} — عدّل أو ألغي من «الإيداعات البنكية»"; return "";
        }
        static bool Off(Spec sp, Row o) => sp.State is { } st && st.Off.Contains(o[st.Field] is bool b ? (b ? "1" : "0") : o.S(st.Field)); static bool Taxed(string t, Row o) => t == "invoices" && o.S("eta_status") is "Valid" or "Submitted" or "في الانتظار";
        static string NoEdit(Sess s, string t, Row o)
        {
            var sp = Tables[t]; if (sp.Group == 4) return "ده سجل رقابة — معاينة بس"; if (sp.Fields.Length == 0) return "السجل ده للمعاينة بس"; if (sp.State?.Mode == Trash.Cancel && Off(sp, o)) return "المستند ملغي — رجّعه من «المحذوفات» الأول";
            if (t == "expenses" && o.B("deleted")) return "السند ممسوح — رجّعه من «المحذوفات» الأول"; if (Taxed(t, o)) return "الفاتورة اتبعتت للضرائب — معاينة بس. التصحيح بيبقى بمرتجع"; return Linked(s, t, o);
        }
        static string NoRemove(Sess s, string t, Row o)
        {
            var sp = Tables[t]; if (sp.Group == 4) return "ده سجل رقابة — مابيتمسحش"; if (Off(sp, o)) return sp.State!.Mode == Trash.Stop ? "متوقف بالفعل" : "ملغي بالفعل"; if (t == "expenses" && (o.B("deleted") || o.S("status") == "ملغي")) return "ممسوح بالفعل";
            if (Taxed(t, o)) return "الفاتورة اتبعتت للضرائب — ماتتمسحش. اعمل لها مرتجع أو ألغيها من بوابة المصلحة الأول"; if (t == "invoices" && o.S("status") == "مسودة" && s.Num("SELECT COUNT(*) FROM deliveries WHERE invoice_id=@i", ("i", o["id"])) > 0) return "المسودة دي تبع إذن تسليم — ألغيها من المراجعة أو ألغي الإذن"; if (t == "users" && o.B("is_admin") && s.Num("SELECT COUNT(*) FROM users WHERE is_admin=1 AND active=1") <= 1) return "ده آخر مدير في البرنامج";
            if (t == "deliveries" && o.S("status") is not ("بانتظار إذن التسليم والفاتورة" or "بانتظار الخروج")) return $"الإذن حالته «{o.S("status")}» — الإلغاء قبل خروج العربية بس. بعد الخروج ألغي الفاتورة أو اعمل مرتجع.";
            if (t == "exchange_rates" && o.Dt("date") is DateOnly d) { var a = new DateOnly(d.Year, d.Month, 1); if (s.Num("SELECT COUNT(*) FROM invoices WHERE currency=@c AND date>=@a AND date<@b", ("c", "USD"), ("a", a), ("b", a.AddMonths(1))) > 0) return "فيه فواتير تصدير اتعملت بسعر الشهر ده"; }
            if (t == "stock_moves" && o.S("kind").Contains("داخلي") && s.Num("SELECT COUNT(*) FROM stock_moves WHERE ref_no=@r AND warehouse_id=@w", ("r", o.S("ref_no")), ("w", o["warehouse_id"])) > 1) return "ده سطر من إذن داخلي بكذا صنف — استعمل «إلغاء الإذن» عشان يتلغي كله"; string l = Linked(s, t, o); if (t == "stock_moves" && l == "" && (o.D("boxes") > 0 || o.D("qty") > 0)) { var x = s.All("SELECT COALESCE(SUM(boxes),0),COALESCE(SUM(qty),0) FROM stock_moves WHERE item_id=@i AND warehouse_id=@w", r => (r.Dbl(0), r.Dbl(1)), ("i", o["item_id"]), ("w", o["warehouse_id"]))[0]; if (x.Item1 - o.D("boxes") < -.001 || x.Item2 - o.D("qty") < -.001) return "الكمية دي اتصرف منها — لو اتلغت رصيد الصنف هيبقى بالسالب"; }
            return l;
        }
        static bool Draft(Row o) => o.S("status") is "مسودة" or "مرفوض";
        static string VerbOf(string t, Row o) { int g = Tables[t].Group; if (g == 3 && (t is "permits" or "invoices" && Draft(o) || t is "stock_moves" or "spare_part_moves" or "bank_moves" or "expenses")) return "مسح"; return g switch { 1 => "مسح", 2 => "إيقاف", 3 => "إلغاء", _ => "" }; }

        /// <summary>وارد لحسابات أخرى: بيانات اللي دفع محفوظة في extra — بتتعرض وتتعدّل زي أي خانة.</summary>
        static readonly Field[] PayerF = new[] { ("payer", "الاسم"), ("phone", "التليفون"), ("nat", "رقم العميل / الرقم القومي"), ("desc", "البيان") }.Select(x => new Field(x.Item1, x.Item2, x.Item1 == "desc" ? "long" : "text", null, false, false, 0, false, false)).ToArray();
        static Dictionary<string, string>? Payer(string t, Row o)
        {
            if (t != "cash_moves" || o.S("direction") != "وارد") return null; var x = Sa.Extra(o.S("extra")); var d = PayerF.ToDictionary(f => f.Key, f => x.GetValueOrDefault(f.Key) ?? "");
            if (d["payer"] == "" && d["desc"] == "") d["desc"] = o.S("reason"); if (d["nat"] == "") d["nat"] = o.S("ref"); return d;
        }
        static int SavePayer(Sess s, long id, Row o, Dictionary<string, string> old, Dictionary<string, string> v, List<string> diff)
        {
            var n = old.ToDictionary(x => x.Key, x => System.Text.RegularExpressions.Regex.Replace((v.GetValueOrDefault(x.Key) ?? x.Value).Trim(), @"\s+", " ")); foreach (var f in PayerF) if (old[f.Key] != n[f.Key]) diff.Add($"{f.Label}: «{old[f.Key]}» ← «{n[f.Key]}»"); if (diff.Count == 0) return 0;
            if (n["phone"].Any(char.IsLetter)) throw new FinError("التليفون أرقام بس"); if (n["payer"] == "" && n["desc"] == "") throw new FinError("اكتب الاسم أو البيان"); var ex = Sa.Extra(o.S("extra")); foreach (var (k, x) in n) if (x == "") ex.Remove(k); else ex[k] = x;
            o["reason"] = Cut(string.Join(" — ", new[] { n["payer"], n["desc"] }.Where(x => x != "")), 120); o["ref"] = Cut(n["nat"], 60); s.Exec("UPDATE cash_moves SET reason=@r,ref=@f,extra=@x WHERE id=@i", ("r", o["reason"]), ("f", o["ref"]), ("x", Sa.Dump(ex)), ("i", id)); return diff.Count;
        }
        public static Info Get(string table, long id)
        {
            using var s = new Sess(); var o = Get(s, table, id); var sp = Tables[table]; var (sec, kind, title) = Head(s, table, o); var i = new Info { Table = table, Id = id, Group = sp.Group, Section = sec, Kind = kind, Title = title, Pairs = Pairs(s, o, sp.Cols), NoEdit = NoEdit(s, table, o), NoRemove = NoRemove(s, table, o), Verb = VerbOf(table, o) };
            if (table == "employees") i.Pairs = i.Pairs.Select(p => p.Item1 == "الحالة" ? (p.Item1, p.Item2 switch { "active" => "على رأس العمل", "suspended_temp" => "موقوف مؤقتًا", "suspended_final" => "موقوف نهائي", var x => x }) : p).ToList();
            if (Child.TryGetValue(table, out var ch))
            {
                var got = s.All($"SELECT {Sel(ch.Cols)} FROM {T(ch.Table)} WHERE {ch.Fk}=@i ORDER BY id", r => Read(r, ch.Cols), ("i", id)).Select(x => Pairs(s, x, ch.Cols)).ToList(); foreach (var g in got) foreach (var (h, _) in g) if (!i.Heads.Contains(h)) i.Heads.Add(h);
                i.Lines = got.Select(g => i.Heads.Select(h => g.FirstOrDefault(x => x.Item1 == h).Item2 ?? "").ToArray()).ToList();
            }
            else if (table == "expenses") { i.Lines = s.All("SELECT main_account,sub_account,amount,discount,net,notes FROM routing_lines WHERE doc_type=@t AND doc_id=@i ORDER BY sort", r => new[] { r.Str(0), r.Str(1), M(r.Dbl(2)), M(r.Dbl(3)), M(r.Dbl(4)), r.Str(5) }, ("t", "expense"), ("i", id)); if (i.Lines.Count > 0) i.Heads = new() { "ح رئيسي", "ح فرعي", "المبلغ", "الخصم", "الصافي", "ملاحظات" }; }
            else if (table is "recipes" or "design_cards")
                try
                {
                    var e = JsonDocument.Parse(o.S(table == "recipes" ? "components" : "colors") is { Length: > 1 } js ? js : "[]").RootElement; string P(JsonElement x, string k) => x.TryGetProperty(k, out var v) ? v.ToString() : "";
                    if (table == "recipes") { i.Heads = new() { "كود الخامة", "الخامة", "النسبة %", "السعر" }; i.Lines = e.EnumerateArray().Select(x => new[] { P(x, "code"), P(x, "name"), P(x, "pct"), P(x, "price") }).ToList(); } else { i.Heads = new() { "اللون", "Gr/Mq" }; i.Lines = e.ValueKind == JsonValueKind.Object ? e.EnumerateObject().Select(x => new[] { x.Name, x.Value.ToString() }).ToList() : new(); }
                    if (i.Lines.Count == 0) i.Heads.Clear();
                }
                catch (JsonException) { }
            if (Payer(table, o) is { } py)
            {
                if (i.NoEdit == "") foreach (var f in PayerF) i.Fields.Add((f, py[f.Key])); string a = Label["reason"], b = Label["ref"]; int at = i.Pairs.FindIndex(p => p.Item1 == a); if (at < 0) at = i.Pairs.Count; i.Pairs = i.Pairs.Take(at).Concat(PayerF.Where(f => py[f.Key] != "").Select(f => (f.Label, py[f.Key]))).Concat(i.Pairs.Skip(at).Where(p => p.Item1 != a && p.Item1 != b)).ToList();
            }
            else if (i.NoEdit == "") foreach (var f in sp.Fields) i.Fields.Add((f, o[f.Key] switch { null => "", DateOnly d => d.ToString("dd/MM/yyyy"), bool b => b ? "1" : "0", double d => d.ToString("0.######", CultureInfo.InvariantCulture), var v => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "" }));
            i.History = s.All("SELECT at,username,details FROM audit_log WHERE action=@a AND target=@t ORDER BY id DESC" + Top(20), r => $"{Stamp(r, 0):dd/MM/yyyy HH:mm} — {r.Str(1)}: {r.Str(2)}", ("a", "تعديل سجل"), ("t", Cut($"{kind}: {title}", 200))); return i;
        }

        // -------------------------------------------------------------- التعديل
        static object? Parse(Field f, string v)
        {
            v = v.Trim(); if (f.Kind == "bool") return v is "1" or "true" or "True" or "نعم";
            if (f.Kind is "num" or "int")
            {
                string x = v.Replace(",", "").Replace("٬", ""); for (int i = 0; i < 10; i++) x = x.Replace((char)('٠' + i), (char)('0' + i)); x = x.Replace('٫', '.'); if (!double.TryParse(x == "" ? "0" : x, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) throw new FinError($"«{f.Label}» لازم رقم");
                if (double.IsNaN(d) || Math.Abs(d) > 1e13) throw new FinError($"«{f.Label}» رقم مش مظبوط"); if (d < 0) throw new FinError($"«{f.Label}» ماينفعش بالسالب"); return f.Kind == "int" ? (long)d : d;
            }
            if (f.Kind == "date") return v == "" ? null : DateOnly.TryParseExact(v.Length > 10 ? v[..10] : v, new[] { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "dd-MM-yyyy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : throw new FinError($"«{f.Label}» تاريخ مش مظبوط"); return v;
        }
        public static int Update(string table, long id, Dictionary<string, string> values, string user)
        {
            string kind, title; var diff = new List<string>();
            using (var s = new Sess(true))
            {
                var o = Get(s, table, id); var sp = Tables[table]; if (NoEdit(s, table, o) is { Length: > 0 } no) throw new FinError(no); var set = new List<(string, object?)>();
                var py = Payer(table, o); if (py != null && SavePayer(s, id, o, py, values, diff) == 0) return 0;
                if (py == null) foreach (var f in sp.Fields)
                {
                    if (!values.TryGetValue(f.Key, out var raw)) continue; var v = Parse(f, raw); var old = o[f.Key]; if (f.Need && v is null or "" or 0.0 or 0L && f.Need || v is null && !f.Null) throw new FinError($"اكتب «{f.Label}»");
                    if (f.Strict && !Equals(v, old) && !f.Options!.Contains(v as string)) throw new FinError($"«{f.Label}» لازم يكون: " + string.Join(" / ", f.Options!)); if (v is string t && f.Length > 0 && t.Length > f.Length) throw new FinError($"«{f.Label}» أطول من {f.Length} حرف");
                    if (Equals(v, old) || v is null or "" && old is null or "") continue; if (f.Key == "credit_limit" && !Sa.CanCredit) throw new FinError(Sa.NoCredit); if (f.Unique && v is string u && u != "" && s.Num($"SELECT COUNT(*) FROM {table} WHERE [{f.Key}]=@v AND id<>@i", ("v", v), ("i", id)) > 0) throw new FinError($"«{f.Label}» «{v}» متسجّل لسجل تاني");
                    diff.Add($"{f.Label}: «{Show(s, f.Key, old)}» ← «{Show(s, f.Key, v)}»"); set.Add((f.Key, v)); o[f.Key] = v;
                }
                if (diff.Count == 0) return 0; if (table == "employees") Hd.CheckIds(s, id, set.Where(x => x.Item1 == "national_id").Select(x => x.Item2 as string).FirstOrDefault(), set.Where(x => x.Item1 == "mobile").Select(x => x.Item2 as string).FirstOrDefault()); if (table == "employee_shift_days") { set.Add(("modified_by", user)); set.Add(("modified_at", DateTime.Now)); }
                if (table is "employee_shift_days" or "employee_effects" && s.Num($"SELECT COUNT(*) FROM {table} WHERE employee_id=@e AND date=@d AND id<>@i", ("e", o["employee_id"]), ("d", o["date"]), ("i", id)) > 0) throw new FinError("الموظف متسجّل له سجل تاني في نفس اليوم");
                if (table is "customers" or "items" or "suppliers" or "users" or "account_nodes" or "equipment" or "spare_suppliers" or "contractors" or "stations" && set.Any(x => x.Item1 == "active" && x.Item2 is true)) Trash.Close(s, table, id);
                var isn = table == "items" ? Sa.ItemSnap(s, new[] { id }) : null; var csn = table == "customers" ? Sa.CustSnap(s, new[] { id }) : null; if (py == null) s.Exec($"UPDATE {T(table)} SET {string.Join(",", set.Select(x => $"[{x.Item1}]=@{x.Item1}"))} WHERE id=@id_", set.Append(("id_", id)).ToArray()); if (isn != null) Sa.ItemDiff(s, isn, Sa.ItemSnap(s, new[] { id }), user); if (csn != null) Sa.CustDiff(s, csn, Sa.CustSnap(s, new[] { id }), user); (_, kind, title) = Head(s, table, o); s.Commit();
            }
            Audit("تعديل سجل", $"{kind}: {title}", string.Join(" | ", diff), user); return diff.Count;
        }

        // -------------------------------------------------------------- المسح / الإيقاف / الإلغاء
        static void Cancel(Sess s, string t, long id, Row o, string off, string reason, string user, string extra = "", params (string, object?)[] ps) { var (sec, kind, title) = Head(s, t, o); Trash.Hidden(s, Trash.Cancel, sec, kind, title, t, id, "status", o.S("status"), reason, user); s.Exec($"UPDATE {T(t)} SET status=@st{extra} WHERE id=@id_", ps.Append(("st", off)).Append(("id_", (object?)id)).ToArray()); }
        public static string Remove(string table, long id, string reason, string user)
        {
            reason = reason.Trim(); string v, kind, title; int g;
            using (var s = new Sess(true))
            {
                var o = Get(s, table, id); if (NoRemove(s, table, o) is { Length: > 0 } no) throw new FinError(no); g = Tables[table].Group; v = VerbOf(table, o); string sec; (sec, kind, title) = Head(s, table, o); bool draft = Draft(o); if (g == 3 && !draft && reason == "") throw new FinError("اكتب السبب"); string why = Cut($"{reason} — {user} {DateTime.Now:dd/MM/yyyy HH:mm}", 200);
                void Delete(params (string, string)[] lines) { Trash.Deleted(s, sec, kind, title, table, id, user, lines); foreach (var (t, fk) in lines) s.Exec($"DELETE FROM {T(t)} WHERE {fk}=@i", ("i", id)); s.Exec($"DELETE FROM {T(table)} WHERE id=@i", ("i", id)); s.Exec("UPDATE trash SET reason=@r WHERE table_name=@t AND row_id=@i AND restored_at IS NULL", ("r", Cut(reason, 300)), ("t", table), ("i", id)); }
                bool own = true; var isn = table == "items" ? Sa.ItemSnap(s, new[] { id }) : null; var csn = table == "customers" ? Sa.CustSnap(s, new[] { id }) : null;
                switch (table)
                {
                    case "payments": case "expenses": case "purchases": case "fixed_assets": own = false; break;      // ليهم دوال كاملة فوق
                    case "supplier_payments": Cancel(s, table, id, o, "ملغي", reason, user, ", cancel_reason=@w", ("w", why)); break;
                    case "journal_entries": Cancel(s, table, id, o, "ملغي", reason, user, ", cancel_reason=@w", ("w", reason)); break;
                    case "withhold_lines": Cancel(s, table, id, o, "ملغي", reason, user, ", cancel_reason=@w", ("w", Cut(reason, 200))); break;
                    case "cash_moves": Cancel(s, table, id, o, "ملغي", reason, user); break;
                    case "bank_moves": if (o.S("cash_move_number") != "") s.Exec("UPDATE cash_moves SET status=@s WHERE number=@n", ("s", "ملغي"), ("n", o.S("cash_move_number"))); Delete(); break;
                    case "permits":
                        if (draft) { Delete(("permit_lines", "permit_id")); break; } if (s.Num("SELECT COUNT(*) FROM deliveries WHERE permit_id=@i AND status<>@c", ("i", id), ("c", "ملغى")) > 0) { if (o.S("status") != "مصروف جزئي") throw new FinError("التصريح اتصرف بالكامل — مينفعش يتلغي"); s.Exec("UPDATE permits SET status=@s WHERE id=@i", ("s", "مصروف بالكامل"), ("i", id)); v = "إقفال الباقي"; break; }
                        Cancel(s, table, id, o, "ملغى", reason, user); break;
                    case "deliveries": CancelDelivery(s, id, o, reason, user); break;
                    case "invoices": if (draft) { Delete(("invoice_lines", "invoice_id")); break; } CancelInvoice(s, id, o, reason, user); break;
                    case "employees": Trash.Hidden(s, Trash.Stop, sec, kind, title, table, id, "status", o.S("status"), reason, user); s.Exec("UPDATE employees SET status=@s" + (reason != "" ? ", status_note=@n" : "") + " WHERE id=@i", ("s", "suspended_final"), ("n", Cut(reason, 200)), ("i", id)); break;
                    default: if (g == 2) { Trash.Hidden(s, Trash.Stop, sec, kind, title, table, id, "active", true, reason, user); s.Exec($"UPDATE {T(table)} SET active=0 WHERE id=@i", ("i", id)); } else Delete(); break;
                }
                if (isn != null) Sa.ItemDiff(s, isn, Sa.ItemSnap(s, new[] { id }), user); if (csn != null) Sa.CustDiff(s, csn, Sa.CustSnap(s, new[] { id }), user);
                if (own) s.Commit();
                if (!own) { s.Dispose(); _ = table switch { "payments" => CancelPayment(id, reason, user), "expenses" => SoftDeleteExpense(id, reason, user), "purchases" => CancelPurchase(id, reason, user), _ => DisposeAsset(id, reason, user) }; }
            }
            Audit($"{v} سجل", $"{kind}: {title}", reason, user); return $"{v} ✓ — {kind}: {title}";
        }
        static void CancelDelivery(Sess s, long id, Row o, string reason, string user)
        {
            if (o.S("status") is not ("بانتظار إذن التسليم والفاتورة" or "بانتظار الخروج")) throw new FinError($"الإذن حالته «{o.S("status")}» — الإلغاء قبل خروج العربية بس");
            if (o["invoice_id"] is long inv && s.One("SELECT status FROM invoices WHERE id=@i", ("i", inv)) as string == "مسودة") s.Exec("UPDATE invoices SET status=@s WHERE id=@i", ("s", "ملغاة"), ("i", inv));
            Cancel(s, "deliveries", id, o, "ملغى", reason, user); Sa.QtyDropped(s, id);
            foreach (var l in s.All("SELECT permit_line_id,item_id,qty,boxes FROM delivery_lines WHERE delivery_id=@i", r => (P: r.IsDBNull(0) ? 0 : r.Lng(0), I: r.IsDBNull(1) ? 0 : r.Lng(1), Q: r.Dbl(2), B: r.Dbl(3)), ("i", id)))
            {
                if (l.P != 0) s.Exec("UPDATE permit_lines SET delivered_boxes=ROUND(delivered_boxes-@b,2), delivered_qty=ROUND(delivered_qty-@q,2) WHERE id=@i", ("b", l.B), ("q", l.Q), ("i", l.P));
                if (l.I != 0) InsMove(s, Today, l.I, o.L("warehouse_id"), l.Q, l.B, "إلغاء صرف", $"{o.S("cp_number")} / {o.S("number")}", user);
            }
            bool left = s.Num("SELECT COUNT(*) FROM permit_lines WHERE permit_id=@i AND delivered_boxes>0.000001", ("i", o["permit_id"])) > 0; s.Exec("UPDATE permits SET status=@s WHERE id=@i", ("s", left ? "مصروف جزئي" : "معتمد"), ("i", o["permit_id"]));
        }
        static void CancelInvoice(Sess s, long id, Row o, string reason, string user)
        {
            if (o.S("kind") == "sale" && s.Num("SELECT COUNT(*) FROM invoices WHERE ref_invoice_id=@i AND status<>@s", ("i", id), ("s", "ملغاة")) > 0) throw new FinError("الفاتورة عليها مرتجعات — ألغي المرتجعات الأول");
            Cancel(s, "invoices", id, o, "ملغاة", reason, user);
            if (o.S("status") == "نهائية" && o["delivery_id"] == null)
            {
                int sg = o.S("kind") == "sale" ? 1 : -1; long wh = o.L("warehouse_id"); if (wh == 0) wh = Convert.ToInt64(s.One("SELECT MIN(id) FROM warehouses WHERE active=1") ?? 0L);
                foreach (var l in s.All("SELECT item_id,qty,boxes FROM invoice_lines WHERE invoice_id=@i AND item_id IS NOT NULL", r => (r.Lng(0), r.Dbl(1), r.Dbl(2)), ("i", id))) { InsMove(s, o.Dt("date") ?? Today, l.Item1, wh, sg * l.Item2, sg * l.Item3, "إلغاء " + (sg == 1 ? "فاتورة" : "مرتجع"), o.S("number"), user); }
            }
            if (o["delivery_id"] is long d) s.Exec("UPDATE deliveries SET status=@s, invoice_id=NULL WHERE id=@d AND invoice_id=@i", ("s", "بانتظار إذن التسليم والفاتورة"), ("d", d), ("i", id));
        }

        // -------------------------------------------------------------- السجل اللي وراء الصف
        static readonly string[] ByNo = { "invoices", "payments", "expenses", "purchases", "supplier_payments", "journal_entries", "cash_moves", "bank_moves", "permits", "deliveries", "fixed_assets", "custodies" };
        static readonly Dictionary<string, string> Prefix = new() { ["RC"] = "payments", ["EX"] = "expenses", ["PU"] = "purchases", ["SP"] = "supplier_payments", ["JE"] = "journal_entries", ["FA"] = "fixed_assets", ["CM"] = "cash_moves", ["BK"] = "bank_moves", ["BD"] = "bank_moves", ["Pe"] = "permits", ["De"] = "deliveries", ["CUST"] = "custodies" };
        static (string, long)? ByNumber(Sess s, string no)
        {
            if (no == "" || no.Length > 40) return null; string p = Prefix.GetValueOrDefault(no.Split('-')[0], ""); foreach (var t in (p != "" ? new[] { p } : Array.Empty<string>()).Concat(ByNo.Where(x => x != p))) if (s.One($"SELECT MAX(id) FROM {t} WHERE number=@n", ("n", no)) is { } i) return (t, Convert.ToInt64(i));
            return s.One("SELECT MAX(id) FROM deliveries WHERE cp_number=@n", ("n", no)) is { } d ? ("deliveries", Convert.ToInt64(d)) : null;
        }
        static (string, long)? By(Sess s, string t, string col, string v) => v != "" && s.One($"SELECT MIN(id) FROM {t} WHERE {col}=@v", ("v", v)) is { } i ? (t, Convert.ToInt64(i)) : null;
        static bool Same(Sess s, string t, Row o, string[] cells)
        {
            var seen = cells.Select(c => c.TrimStart('●', ' ').Trim()).ToHashSet(); var ids = new List<string>(); foreach (var k in new[] { "number", "cp_number", "code", "username", "to_name" }) if (o.S(k) != "") ids.Add(o.S(k)); if (o.L("employee_id") != 0) ids.Add(Name(s, "employees", o["employee_id"], "code")); if (t == "stock_moves") ids = new() { Name(s, "items", o["item_id"], "code"), o.S("id"), $"IN-{o.S("id")}", $"OUT-{o.S("id")}", o.S("ref_no") };
            if (t is "customers" or "suppliers" or "account_nodes" or "contractors" or "equipment" or "spare_suppliers") ids.Add(o.S("name")); if (t == "employee_effects") ids.Add(Dy(o, "date")); ids.RemoveAll(x => x == ""); return ids.Count == 0 || ids.Any(x => seen.Contains(x.Trim()));
        }
        public static (string Table, long Id)? Resolve(string screen, string[] heads, string[] cells, long rid = 0, string table = "")
        {
            string Cl(string x) => x.Replace("▾", "").Replace("▼", "").Replace("\u200E", "").Trim(); cells = cells.Select(Cl).ToArray(); if (table == "") table = heads.Contains("سجّل بواسطة") && heads.Contains("العارضة") ? "leave_reconciles" : TableOf(screen); using var s = new Sess();
            if (table != "" && rid > 0 && Tables.TryGetValue(table, out var sp)) { var l = s.All($"SELECT {Sel(sp.Cols)} FROM {T(table)} WHERE id=@i", r => Read(r, sp.Cols), ("i", rid)); if (l.Count > 0 && Same(s, table, l[0], cells)) return (table, rid); }
            var row = new Dictionary<string, string>(); for (int i = 0; i < Math.Min(heads.Length, cells.Length); i++) row[Cl(heads[i])] = cells[i]; string G(params string[] k) => k.Select(x => row.GetValueOrDefault(x, "")).FirstOrDefault(x => x != "") ?? "";
            foreach (var h in Heads_) if (ByNumber(s, G(h)) is { } r) return r; if (table is "permits" or "deliveries" && G("رقم الفاتورة", "رقم") is { Length: > 0 } nn && ByNumber(s, nn) is { } rr) return rr;
            if (G("كود الموظف") != "" || row.ContainsKey("اسم الموظف") || row.ContainsKey("القسم") && (row.ContainsKey("كود") || row.ContainsKey("الكود"))) if (By(s, "employees", "code", G("كود الموظف", "كود", "الكود")) is { } e) return e;
            foreach (var h in new[] { "كود الصنف", "الكود", "كود", "الصنف" }) if (By(s, "items", "code", G(h)) is { } it) return it;
            foreach (var h in new[] { "اسم العميل / الشركة", "العميل / الوكيل", "اسم العميل", "العميل", "الاسم" }) if (By(s, "customers", "name", G(h)) is { } c) return c; foreach (var h in new[] { "اسم المورد الرسمي", "اسم الممول (المورد)", "المورد" }) if (By(s, "suppliers", "name", G(h)) is { } u) return u; return null;
        }
        /// <summary>الصنف والعميل: باسورد مخصص لو متعمل، وإلا باسورد المستخدم.</summary>
        public static bool NeedPw(string table) => table is "items" or "customers";
        /// <summary>اسم الباسورد المطلوب بالظبط — عشان المربع يقول للمستخدم يكتب أنهي واحد.</summary>
        public static string PwName(string table) => Setting(table == "items" ? "item_edit_pw_hash" : "import_pw_hash") == "" ? "باسورد دخولك للبرنامج" : table == "items" ? "باسورد تعديل الصنف" : "باسورد استيراد الإكسل";
        public static string PwBad(string table) => $"الباسورد غلط — المطلوب «{PwName(table)}»";
        public static bool PwOk(string table, string pw) { if (!NeedPw(table)) return true; string h = Setting(table == "items" ? "item_edit_pw_hash" : "import_pw_hash"); if (h == Adm.Locked) { if (table == "items") PwLog("item_edit_pw_hash", "", "مقفول"); throw new FinError("تعديل الأصناف مقفول من الأدمن — كلّم مدير النظام."); } bool ok = h != "" ? Session.Check(pw, h) : Session.VerifyPassword(pw); if (table == "items") PwLog("item_edit_pw_hash", ok ? "دخل الباسورد صح" : "باسورد غلط", ok ? "تم" : "فشل"); return ok; }
    }
}
