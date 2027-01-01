using System.Data.Common;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VeneziaErp.Data;

/// <summary>المحذوفات — نقل sales/trash.py: نفس الجدول ونفس الشكل، فاللي يتمسح من أي برنامج يرجع من أي برنامج.</summary>
public static partial class Fin
{
    public static class Trash
    {
        public const string Del = "مسح", Cancel = "إلغاء", Stop = "إيقاف", FinSec = "الإدارة المالية والحسابات"; public static readonly string[] Modes = { Del, Cancel, Stop };
        static readonly JsonSerializerOptions J = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        static string Ident(string n) => Regex.IsMatch(n, "^[A-Za-z_][A-Za-z0-9_]*$") ? $"[{n}]" : throw new FinError("سجل المحذوفات فيه اسم عمود غلط");

        // -------------------------------------------------------------- التسجيل
        static Dictionary<string, object?> RowOf(DbDataReader r)
        {
            var d = new Dictionary<string, object?>();
            for (int i = 0; i < r.FieldCount; i++) d[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i) is DateTime t ? (r.GetDataTypeName(i).Equals("date", StringComparison.OrdinalIgnoreCase) ? t.ToString("yyyy-MM-dd") : t.ToString("yyyy-MM-ddTHH:mm:ss.ffffff", CultureInfo.InvariantCulture)) : r.GetValue(i); return d;
        }
        static void Put(Sess s, string mode, string section, string kind, string title, string table, long id, object payload, string reason, string user) =>
            s.Insert("trash", ("at", DateTime.Now), ("username", Cut(user != "" ? user : Session.Name, 60)), ("mode", mode), ("section", section), ("kind", kind), ("title", Cut(title, 300)), ("reason", Cut(reason, 300)), ("table_name", table), ("row_id", id), ("payload", JsonSerializer.Serialize(payload, J)), ("old", false), ("restored_at", null), ("restored_by", ""));
        /// <summary>قبل المسح: السجل بكل أعمدته وسطوره.</summary>
        public static void Deleted(Sess s, string section, string kind, string title, string table, long id, string user = "", params (string Table, string Fk)[] lines)
        {
            var rows = new List<object>(); foreach (var (t, where) in new[] { (table, "id") }.Concat(lines)) foreach (var d in s.All($"SELECT * FROM {Ident(t)} WHERE {Ident(where)}=@i ORDER BY id", RowOf, ("i", id))) rows.Add(new { t, d }); if (rows.Count > 0) Put(s, Del, section, kind, title, table, id, new { rows }, "", user);
        }
        /// <summary>مسح جماعي = قيد واحد بيرجع مرة واحدة (زي BATCH في البايثون).</summary>
        public static void DeletedMany(Sess s, string section, string kind, string title, string table, IEnumerable<long> ids, string user = "") => Put(s, Del, section, kind, title, table, 0, new { rows = ids.SelectMany(i => s.All($"SELECT * FROM {Ident(table)} WHERE id=@i", RowOf, ("i", i))).Select(d => new { t = table, d }).ToList() }, "", user);
        public static void Hidden(Sess s, string mode, string section, string kind, string title, string table, long id, string field, object prev, string reason = "", string user = "") => Put(s, mode, section, kind, title, table, id, new { field, prev }, T(reason), user);
        /// <summary>السجل رجع من شاشته نفسها → يخرج من المحذوفات.</summary>
        public static void Close(Sess s, string table, long id) => s.Exec("UPDATE trash SET restored_at=@t, restored_by=@u WHERE table_name=@n AND row_id=@i AND restored_at IS NULL AND mode<>@d", ("t", DateTime.Now), ("u", Session.Name), ("n", table), ("i", id), ("d", Del));

        // -------------------------------------------------------------- العرض
        static JsonElement Pay(string p) => JsonDocument.Parse(p == "" ? "{}" : p).RootElement;
        static string PrevOf(string p) => Pay(p).TryGetProperty("prev", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        static string Locked(string table, string mode, string kind, string payload) => table == "invoices" && mode == Cancel && kind == "فاتورة" ? (PrevOf(payload) == "مسودة" ? "بترجع مع إذن التسليم بتاعها" : "فاتورة نهائية اتلغت — بتتعمل فاتورة جديدة") : "";
        public static List<Row> Rows(string section = "", string mode = "", string q = "", DateOnly? d1 = null, DateOnly? d2 = null, bool restored = false)
        {
            var w = new W().And("restored_at IS " + (restored ? "NOT NULL" : "NULL")); if (section != "") w.And("section=@sec", ("sec", section)); if (mode != "") w.And("mode=@m", ("m", mode)); if (d1 is DateOnly a) w.And("at>=@a", ("a", a.ToDateTime(TimeOnly.MinValue))); if (d2 is DateOnly b) w.And("at<@b", ("b", b.AddDays(1).ToDateTime(TimeOnly.MinValue))); w.Like(T(q), "title", "kind", "username", "reason"); using var s = new Sess();
            return s.All("SELECT id,at,username,mode,section,kind,title,reason,table_name,payload,old,restored_at,restored_by FROM trash" + w.Sql + " ORDER BY at DESC,id DESC" + Top(5000), r => { string n = Locked(r.Str(8), r.Str(3), r.Str(5), r.Str(9)); return new Row { ["id"] = r.Lng(0), ["at"] = r.Lng(10) != 0 ? "قبل السلة" : Stamp(r, 1)?.ToString("dd/MM/yyyy HH:mm") ?? "", ["user"] = r.Str(2), ["mode"] = r.Str(3), ["section"] = r.Str(4), ["kind"] = r.Str(5), ["title"] = r.Str(6), ["reason"] = r.Str(7), ["note"] = restored ? $"رجع {Stamp(r, 11):dd/MM/yyyy HH:mm} — {r.Str(12)}" : n, ["can"] = n == "" }; }, w.Ps);
        }
        public static List<string> Sections() { using var s = new Sess(); return s.All("SELECT DISTINCT section FROM trash ORDER BY section", r => r.Str(0)); }
        public static (int Total, int Del, int Other, int Back) Stats() { using var s = new Sess(); int N(string w) => (int)s.Num("SELECT COUNT(*) FROM trash WHERE " + w, ("m", Del)); int t = N("restored_at IS NULL"), d = N("restored_at IS NULL AND mode=@m"); return (t, d, t - d, N("restored_at IS NOT NULL")); }
        static readonly Dictionary<string, string> Label = new() { ["number"] = "الرقم", ["code"] = "الكود", ["name"] = "الاسم", ["date"] = "التاريخ", ["amount"] = "المبلغ", ["total"] = "الإجمالي", ["notes"] = "ملاحظات", ["note"] = "ملاحظات", ["reason"] = "السبب", ["kind"] = "النوع", ["status"] = "الحالة", ["method"] = "طريقة الدفع", ["ref"] = "المرجع", ["bank"] = "البنك", ["customer_id"] = "العميل", ["supplier_id"] = "المورد", ["employee_id"] = "الموظف", ["item_id"] = "الصنف", ["created_by"] = "سجّله", ["by_user"] = "سجّله", ["created_at"] = "وقت التسجيل", ["description"] = "البيان", ["qty"] = "الكمية", ["boxes"] = "الكراتين", ["complaint"] = "الشكوى", ["diagnosis"] = "التشخيص", ["treatment"] = "العلاج", ["rest_days"] = "أيام الراحة", ["phone"] = "التليفون", ["address"] = "العنوان", ["category"] = "التصنيف", ["subtotal"] = "قبل الخصم", ["discount"] = "الخصم", ["vat"] = "ض.ق.م", ["penalty"] = "الجزاء", ["shift"] = "الوردية", ["effect"] = "المؤثر", ["unit_price"] = "السعر", ["payment"] = "الدفع", ["size"] = "المقاس", ["sorting"] = "الفرز", ["item"] = "العهدة", ["serial"] = "السيريال", ["out_time"] = "الخروج", ["back_time"] = "العودة", ["to_whom"] = "موجّهة إلى", ["doc_type"] = "نوع المستند", ["due_date"] = "الاستحقاق", ["cancel_reason"] = "سبب الإلغاء", ["username"] = "اسم المستخدم", ["full_name"] = "الاسم الكامل", ["label"] = "الاسم", ["governorate"] = "المحافظة", ["tax_id"] = "الرقم الضريبي", ["approved_by"] = "اعتمده", ["purchase_date"] = "تاريخ الشراء", ["cost"] = "التكلفة", ["before_tax"] = "قبل الضريبة", ["account"] = "الحساب", ["car"] = "العربية", ["driver"] = "السواق" };
        static readonly Dictionary<string, string> Refs = new() { ["customer_id"] = "customers", ["supplier_id"] = "suppliers", ["item_id"] = "items", ["employee_id"] = "employees" };
        static readonly Dictionary<string, (string T, string Fk)> Lines = new() { ["invoices"] = ("invoice_lines", "invoice_id"), ["permits"] = ("permit_lines", "permit_id"), ["deliveries"] = ("delivery_lines", "delivery_id"), ["purchases"] = ("purchase_lines", "purchase_id"), ["journal_entries"] = ("journal_lines", "entry_id") };
        public static (string Title, List<(string, string)> Fields, List<List<(string, string)>> Lines) Preview(long tid)
        {
            using var s = new Sess(); var t = One(s, tid); var p = Pay(t.Payload); List<Dictionary<string, object?>> raw;
            if (p.TryGetProperty("rows", out var rs)) raw = rs.EnumerateArray().Select(x => x.GetProperty("d").EnumerateObject().ToDictionary(k => k.Name, k => Val(k.Value))).ToList();
            else if (t.Row != 0) { raw = s.All($"SELECT * FROM {Ident(t.Table)} WHERE id=@i", RowOf, ("i", t.Row)); if (Lines.TryGetValue(t.Table, out var l)) raw.AddRange(s.All($"SELECT * FROM {l.T} WHERE {l.Fk}=@i ORDER BY id", RowOf, ("i", t.Row))); }
            else raw = p.GetProperty("ids").EnumerateArray().Take(300).SelectMany(i => s.All($"SELECT * FROM {Ident(t.Table)} WHERE id=@i", RowOf, ("i", i.GetInt64()))).ToList();
            string Show(string k, object v) { if (Refs.TryGetValue(k, out var rt)) return s.One($"SELECT name FROM {rt} WHERE id=@i", ("i", v)) as string ?? v.ToString()!; if (v is DateTime dt) return dt.ToString("dd/MM/yyyy HH:mm"); if (v is double d) return M(d); string x = v.ToString()!; return k.EndsWith("_at") && x.Length > 16 ? x[..16].Replace('T', ' ') : x; }
            List<(string, string)> F(Dictionary<string, object?> d) => d.Where(x => Label.ContainsKey(x.Key) && x.Value is not (null or "" or 0L or 0.0 or 0) && !(x.Key == "kind" && t.Table is "invoices" or "customers" or "items" && x.Key == "kind")).Select(x => (Label[x.Key], Show(x.Key, x.Value!))).ToList();
            bool one = t.Row != 0 && raw.Count > 0; return ($"{t.Kind}: {t.Title}", one ? F(raw[0]) : new(), raw.Skip(one ? 1 : 0).Take(500).Select(F).ToList());
        }

        // -------------------------------------------------------------- الاسترجاع
        static (string Mode, string Kind, string Title, string Table, long Row, string Payload, bool Back) One(Sess s, long tid) { var l = s.All("SELECT mode,kind,title,table_name,row_id,payload,restored_at FROM trash WHERE id=@i", r => (r.Str(0), r.Str(1), r.Str(2), r.Str(3), r.Lng(4), r.Str(5), !r.IsDBNull(6)), ("i", tid)); return l.Count > 0 ? l[0] : throw new FinError("السجل مش موجود"); }
        static object? Val(JsonElement e) => e.ValueKind switch { JsonValueKind.Null => null, JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.Number => e.TryGetInt64(out var n) && !e.GetRawText().Contains('.') && !e.GetRawText().Contains('e', StringComparison.OrdinalIgnoreCase) ? (object)n : e.GetDouble(), _ => Regex.IsMatch(e.GetString()!, @"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d") ? DateTime.Parse(e.GetString()!, CultureInfo.InvariantCulture) : e.GetString() };
        public static (List<string> Ok, List<string> Bad) RestoreMany(IEnumerable<long> ids, string user) 
        {
            var ok = new List<string>(); var bad = new List<string>(); var left = ids.ToList(); int n;      // اللي تابع لسجل تاني بيتجرّب تاني بعد ما التاني يرجع
            do { n = left.Count; bad.Clear(); foreach (long i in left.ToList()) try { ok.Add(Restore(i, user)); left.Remove(i); } catch (FinError e) { bad.Add(e.Message); } } while (left.Count > 0 && left.Count < n);
            return (ok, bad);
        }
        public static string Restore(long tid, string user)
        {
            string label, note = "";
            using (var s = new Sess(true))
            {
                var t = One(s, tid); label = $"{t.Kind}: {t.Title}"; if (t.Back) throw new FinError("السجل ده رجع قبل كده"); if (Locked(t.Table, t.Mode, t.Kind, t.Payload) is { Length: > 0 } why) throw new FinError(why); var p = Pay(t.Payload);
                try
                {
                    if (t.Mode == Del)
                    {
                        Insert(s, p.GetProperty("rows")); foreach (var x in p.GetProperty("rows").EnumerateArray().Where(x => x.GetProperty("t").GetString() == "stock_moves").Select(x => x.GetProperty("d")))      // رجوع صرف: الرصيد لازم يكفي
                        { double V(string k) => x.TryGetProperty(k, out var e) && e.ValueKind == JsonValueKind.Number ? e.GetDouble() : 0; if (V("qty") >= 0 && V("boxes") >= 0) continue; var b = s.All("SELECT COALESCE(SUM(qty),0),COALESCE(SUM(boxes),0) FROM stock_moves WHERE item_id=@i AND warehouse_id=@w", r => (r.Dbl(0), r.Dbl(1)), ("i", (long)V("item_id")), ("w", (long)V("warehouse_id")))[0]; if (b.Item1 < -.001 || b.Item2 < -.001) throw new FinError("رصيد الصنف دلوقتي مايكفيش يرجّع الصرف ده — هيبقى بالسالب"); }
                    }
                    else foreach (long id in p.TryGetProperty("ids", out var ids) ? ids.EnumerateArray().Select(x => x.GetInt64()).ToList() : new List<long> { t.Row }) note = Undo(s, t.Table, id, p.GetProperty("field").GetString()!, PrevOf(t.Payload), user);
                    s.Exec("UPDATE trash SET restored_at=@t, restored_by=@u WHERE id=@i", ("t", DateTime.Now), ("u", Cut(user, 60)), ("i", tid)); s.Commit();
                }
                catch (DbException) { throw new FinError($"«{t.Title}» مينفعش يرجع دلوقتي: فيه سجل تاني واخد نفس الرقم أو الكود، أو السجل اللي تابع له ممسوح — رجّعه الأول. هو لسه موجود في المحذوفات."); }
            }
            Audit("استرجاع من المحذوفات", label, "", user); return $"رجع ✓ — {label}" + (note != "" ? $" — {note}" : "");
        }
        // العمود اللي بيشاور على جدول تاني — للتأكد إن الأب موجود وتظبيط السطور لو الأب خد رقم داخلي جديد
        static readonly Dictionary<string, string> Parent = new() { ["customer_id"] = "customers", ["supplier_id"] = "suppliers", ["employee_id"] = "employees", ["item_id"] = "items", ["warehouse_id"] = "warehouses", ["parent_id"] = "account_nodes", ["invoice_id"] = "invoices", ["permit_id"] = "permits", ["purchase_id"] = "purchases", ["entry_id"] = "journal_entries", ["ref_invoice_id"] = "invoices" };
        static void Insert(Sess s, JsonElement rows)
        {
            var moved = new Dictionary<(string, long), long>();
            foreach (var x in rows.EnumerateArray().OrderBy(x => x.GetProperty("t").GetString()!.EndsWith("_lines") ? 1 : 0).ThenBy(x => x.GetProperty("d").TryGetProperty("parent_id", out var pp) && pp.ValueKind == JsonValueKind.Number ? 1 : 0))
            {
                string t = x.GetProperty("t").GetString()!; var d = x.GetProperty("d").EnumerateObject().ToDictionary(k => k.Name, k => Val(k.Value)); long old = Convert.ToInt64(d["id"]);
                foreach (var k in d.Keys.ToList()) if (d[k] is long v && Parent.TryGetValue(k, out var pt)) { if (moved.TryGetValue((pt, v), out long nv)) d[k] = nv; else if (s.One($"SELECT id FROM {pt} WHERE id=@i", ("i", v)) == null) throw new FinError("السجل ده تابع لسجل تاني ممسوح — رجّع التاني الأول. هو لسه موجود في المحذوفات."); }
                bool taken = s.One($"SELECT id FROM {Ident(t)} WHERE id=@i", ("i", old)) != null; if (taken) d.Remove("id"); bool idn = Db.IsMssql && !taken; if (idn) s.Exec($"SET IDENTITY_INSERT {Ident(t)} ON");
                var ps = d.Select((k, n) => (P: $"p{n}", C: k.Key, V: k.Value)).ToList(); string sql = $"INSERT INTO {Ident(t)}({string.Join(",", ps.Select(k => Ident(k.C)))}) VALUES({string.Join(",", ps.Select(k => "@" + k.P))})"; var args = ps.Select(k => (k.P, k.V)).ToArray();
                if (taken) moved[(t, old)] = Convert.ToInt64(s.One(sql + ";" + Db.LastIdSql(), args)); else s.Exec(sql, args); if (idn) s.Exec($"SET IDENTITY_INSERT {Ident(t)} OFF");
                if (t == "bank_moves" && d.GetValueOrDefault("cash_move_number") is string cm && cm != "") s.Exec("UPDATE cash_moves SET status=@a WHERE number=@n AND status=@b", ("a", "مسجل"), ("n", cm), ("b", "ملغي"));      // حركة الخزنة بترجع مع حركة البنك
            }
        }
        static string Undo(Sess s, string table, long id, string field, string prev, string user)
        {
            string Str(string c) => s.One($"SELECT {c} FROM {Ident(table)} WHERE id=@i", ("i", id)) as string ?? ""; void St(string v, string extra = "") => s.Exec($"UPDATE {Ident(table)} SET status=@v{extra} WHERE id=@i", ("v", v), ("i", id));
            if (field == "active") { s.Exec($"UPDATE {Ident(table)} SET active=1 WHERE id=@i", ("i", id)); return ""; }
            switch (table)
            {
                case "expenses": if (field == "deleted") s.Exec("UPDATE expenses SET deleted=0, deleted_by='', deleted_at=NULL, delete_reason='' WHERE id=@i", ("i", id)); else St("مسجل", ", cancel_reason=''"); return "";
                case "payments": St("مسجل", ", cancel_reason=''"); if (Str("check_state") != "مرتد") return ""; s.Exec("UPDATE payments SET check_state=@c WHERE id=@i", ("c", "تحت التحصيل"), ("i", id)); return "الشيك رجع «تحت التحصيل»";
                case "supplier_payments": case "journal_entries": St("مسجل", ", cancel_reason=''"); return ""; case "fixed_assets": St("مسجل"); return "";
                case "purchases":
                    St("مسجلة", ", cancel_reason=''"); string pn = Str("number"); foreach (var l in PurchaseStock(s, pn)) if (Math.Abs(l.Net) < 1e-9) InsMove(s, Today, l.Item, l.Wh, l.Q, l.B, "استرجاع مشتريات", $"استرجاع {pn}", user); return "";
                case "permits":
                    if (Str("channel") is ("" or "local") && prev is ("" or "معتمد")) { St("بانتظار الاعتماد", ", approved_by='', approved_at=NULL, wh_released=0"); return "محتاج اعتماد الحسابات من جديد"; } St(prev == "" ? "معتمد" : prev); return "";
                case "deliveries": UndoDelivery(s, id, prev, user); return ""; case "invoices": UndoReturn(s, id, prev, user); return "";
                case "employees": St(prev == "" ? "active" : prev, ", status_note=''"); return "";
                default: s.Exec($"UPDATE {Ident(table)} SET {Ident(field)}=@v WHERE id=@i", ("v", prev), ("i", id)); return "";
            }
        }
        static string G(double v) => v.ToString("G6", CultureInfo.InvariantCulture);
        static void UndoDelivery(Sess s, long id, string prev, string user)
        {
            var d = s.All("SELECT number,cp_number,permit_id,warehouse_id,invoice_id FROM deliveries WHERE id=@i", r => (n: r.Str(0), cp: r.Str(1), p: r.Lng(2), wh: r.IsDBNull(3) ? 0 : r.Lng(3), inv: r.IsDBNull(4) ? 0 : r.Lng(4)), ("i", id))[0]; var p = s.All("SELECT number,status FROM permits WHERE id=@i", r => (n: r.Str(0), st: r.Str(1)), ("i", d.p))[0];
            if (p.st is not ("معتمد" or "مصروف جزئي")) throw new FinError($"الإذن {d.n} تابع لتصريح {p.n} وحالته «{p.st}» — رجّع التصريح أو اعتمده الأول. الإذن لسه موجود في المحذوفات.");
            var pl = s.All("SELECT id,boxes,delivered_boxes,delivered_qty FROM permit_lines WHERE permit_id=@i", r => (id: r.Lng(0), b: r.Dbl(1), db: r.Dbl(2), dq: r.Dbl(3)), ("i", d.p)).ToDictionary(x => x.id); var dl = s.All("SELECT permit_line_id,item_id,code,boxes,qty FROM delivery_lines WHERE delivery_id=@i ORDER BY line_no", r => (pl: r.IsDBNull(0) ? 0 : r.Lng(0), it: r.IsDBNull(1) ? 0 : r.Lng(1), c: r.Str(2), b: r.Dbl(3), q: r.Dbl(4)), ("i", id));
            foreach (var x in dl) if (pl.TryGetValue(x.pl, out var l) && x.b > l.b - l.db + 1e-6) throw new FinError($"الصنف {x.c}: باقي التصريح {G(l.b - l.db)} كرتونة والإذن محتاج {G(x.b)} — اتصرف مكانه إذن تاني. الإذن لسه موجود في المحذوفات.");
            var miss = new List<string>(); foreach (var g in dl.Where(x => x.it != 0).GroupBy(x => x.it)) { double q = g.Sum(x => x.q), b = g.Sum(x => x.b), hq = s.Num("SELECT COALESCE(SUM(qty),0) FROM stock_moves WHERE item_id=@i AND warehouse_id=@w", ("i", g.Key), ("w", d.wh)), hb = s.Num("SELECT COALESCE(SUM(boxes),0) FROM stock_moves WHERE item_id=@i AND warehouse_id=@w", ("i", g.Key), ("w", d.wh)); if (hq < q - .001) miss.Add(b > hb ? $"{g.First().c}: ناقص {G(b - hb)} كرتونة ({M(q - hq)} م²)" : $"{g.First().c}: ناقص {M(q - hq)} م²"); }
            if (miss.Count > 0) throw new FinError("البضاعة مش كفاية دلوقتي — " + string.Join("، ", miss.Take(6)) + ". الإذن لسه موجود في المحذوفات، ورجّعه أول ما الرصيد يكفي.");
            foreach (var x in dl) { if (pl.TryGetValue(x.pl, out var l)) { l.db = R2(l.db + x.b); l.dq = Logic.Services.R3(l.dq + x.q); pl[x.pl] = l; s.Exec("UPDATE permit_lines SET delivered_boxes=@b, delivered_qty=@q WHERE id=@i", ("b", l.db), ("q", l.dq), ("i", x.pl)); } if (x.it != 0) InsMove(s, Today, x.it, d.wh, -x.q, -x.b, "استرجاع صرف", $"{d.cp} / {d.n}", user); }
            if (d.inv != 0) s.Exec("UPDATE invoices SET status=@a WHERE id=@i AND status=@b", ("a", "مسودة"), ("b", "ملغاة"), ("i", d.inv)); s.Exec("UPDATE deliveries SET status=@v WHERE id=@i", ("v", prev != "" ? prev : d.inv != 0 ? "بانتظار الخروج" : "بانتظار إذن التسليم والفاتورة"), ("i", id));
            s.Exec("UPDATE permits SET status=@v WHERE id=@i", ("v", pl.Values.All(l => l.db >= l.b - 1e-6) ? "مصروف بالكامل" : "مصروف جزئي"), ("i", d.p));
        }
        static void UndoReturn(Sess s, long id, string prev, string user)
        {
            var h = s.All("SELECT ref_invoice_id,number,date,warehouse_id,delivery_id FROM invoices WHERE id=@i", r => (rf: r.IsDBNull(0) ? 0 : r.Lng(0), n: r.Str(1), d: Date(r, 2) ?? Today, wh: r.IsDBNull(3) ? 0 : r.Lng(3), del: !r.IsDBNull(4)), ("i", id))[0]; Dictionary<string, double> By(string sql, params (string, object?)[] ps) => s.All(sql, r => (r.Str(0), r.Dbl(1)), ps).ToDictionary(x => x.Item1, x => x.Item2);
            var sold = By("SELECT code,SUM(qty) FROM invoice_lines WHERE invoice_id=@i GROUP BY code", ("i", h.rf)); var back = By("SELECT l.code,SUM(l.qty) FROM invoice_lines l JOIN invoices i ON i.id=l.invoice_id WHERE i.ref_invoice_id=@i AND i.status<>@x GROUP BY l.code", ("i", h.rf), ("x", "ملغاة")); var L = s.All("SELECT code,qty,boxes,item_id FROM invoice_lines WHERE invoice_id=@i ORDER BY line_no", r => (c: r.Str(0), q: r.Dbl(1), b: r.Dbl(2), it: r.IsDBNull(3) ? 0 : r.Lng(3)), ("i", id));
            foreach (var l in L) { double left = sold.GetValueOrDefault(l.c) - back.GetValueOrDefault(l.c); if (l.q > left + .0001) throw new FinError($"الصنف {l.c}: المتاح للمرتجع {G(left)} بس — اتعمل مرتجع تاني مكانه. المرتجع لسه موجود في المحذوفات."); }
            string was = prev == "" ? "مسودة" : prev; s.Exec("UPDATE invoices SET status=@v WHERE id=@i", ("v", was), ("i", id)); if (was != "نهائية" || h.del) return; long wh = h.wh != 0 ? h.wh : Convert.ToInt64(s.One("SELECT MIN(id) FROM warehouses WHERE active=1") ?? 1L);
            foreach (var l in L.Where(l => l.it != 0)) { InsMove(s, h.d, l.it, wh, l.q, l.b, "مرتجع مبيعات", h.n, user); s.Exec("UPDATE stock_moves SET invoice_id=@i WHERE id=(SELECT MAX(id) FROM stock_moves)", ("i", id)); }
        }
    }
}
