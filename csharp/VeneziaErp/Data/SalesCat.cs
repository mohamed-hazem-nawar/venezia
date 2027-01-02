using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using VeneziaErp.Logic;

namespace VeneziaErp.Data;

/// <summary>الأصناف والعملاء ووكلاء التصدير والأسعار بالدولار — نقل services/cycle/export_sales.</summary>
public static partial class Fin
{
    public static partial class Sa
    {
        // ------------------------------------------------------------------ الأصناف
        public static bool Gs1Missing(string g) => !(g.Trim() is { Length: >= 8 } x && x.All(char.IsAsciiDigit));
        const string TM = "id:i code name size kind sorting color mpb:n price:n spec gs1 active:b price_usd:n extra stock:n";
        public static List<Row> Items(bool activeOnly, string q = "")
        {
            using var s = new Sess(); var bal = s.All("SELECT m.item_id,SUM(m.boxes) FROM stock_moves m JOIN warehouses w ON w.id=m.warehouse_id WHERE w.kind=@k GROUP BY m.item_id", r => (r.Lng(0), r.Dbl(1)), ("k", "finished")).ToDictionary(x => x.Item1, x => x.Item2); var bex = s.All("SELECT m.item_id,SUM(m.boxes) FROM stock_moves m JOIN warehouses w ON w.id=m.warehouse_id WHERE w.kind=@k GROUP BY m.item_id", r => (r.Lng(0), r.Dbl(1)), ("k", "export")).ToDictionary(x => x.Item1, x => x.Item2);
            var w = new W().Like(T(q), "code", "name", "gs1", "size", "color", "kind", "sorting", "pricing_spec"); if (activeOnly) w.And("active=1"); var l = Rs(s, TM, "SELECT id,code,name,size,kind,sorting,color,meters_per_box,price,pricing_spec,gs1,active,price_usd,extra,0 FROM items" + w.Sql + " ORDER BY code", w.Ps); foreach (var r in l) { r["stock"] = bal.GetValueOrDefault(r.L("id")); r["stock_ex"] = bex.GetValueOrDefault(r.L("id")); r["status"] = r.B("active") ? "نشط" : "معطل"; } return l;
        }
        public static Row Item(long id) { using var s = new Sess(); return Rs(s, TM, "SELECT id,code,name,size,kind,sorting,color,meters_per_box,price,pricing_spec,gs1,active,price_usd,extra,0 FROM items WHERE id=@i", ("i", id)).FirstOrDefault() ?? throw new FinError("الصنف مش موجود"); }
        public static Dictionary<long, string> Kinds(IEnumerable<long> ids) { using var s = new Sess(); return s.All($"SELECT id,kind FROM items WHERE id IN {In(ids)}", r => (r.Lng(0), r.Str(1))).ToDictionary(x => x.Item1, x => x.Item2); }
        public static long FindItem(string text) { using var s = new Sess(); return Convert.ToInt64(s.One("SELECT MIN(id) FROM items WHERE UPPER(code)=@c OR gs1=@g", ("c", T(text).ToUpperInvariant()), ("g", T(text))) ?? 0L); }
        public static (int Total, int Active, int Floors, int Walls, int Decor) ItemStats()
        { using var s = new Sess(); var k = s.All("SELECT kind,active,COUNT(*) FROM items GROUP BY kind,active", r => (K: r.Str(0), A: r.Lng(1) != 0, N: (int)r.Lng(2))); int N(params string[] p) => k.Where(x => p.Any(x.K.Contains)).Sum(x => x.N); return (k.Sum(x => x.N), k.Where(x => x.A).Sum(x => x.N), N("أرض", "ارض"), N("حوائط", "حائط"), N("ديكور")); }
        /// <summary>سعر الصنف بيتغيّر وبيتسجّل في سجل الأسعار (cycle.set_item_price).</summary>
        static bool Price(Sess s, long id, double price, string method, string user, string batch)
        {
            price = Q2(price); if (price < 0) throw new FinError("السعر ماينفعش بالسالب"); var o = s.All("SELECT code,name,price FROM items WHERE id=@i", r => (C: r.Str(0), N: r.Str(1), P: Q2(r.Dbl(2))), ("i", id)).FirstOrDefault(); if (o.C == null || Math.Abs(o.P - price) < .005) return false;
            s.Insert("price_log", ("at", DateTime.Now), ("batch", batch), ("item_id", id), ("code", o.C), ("name", o.N), ("old_price", o.P), ("new_price", price), ("method", method), ("user", user)); s.Exec("UPDATE items SET price=@p WHERE id=@i", ("p", price), ("i", id)); return true;
        }
        static string Batch() => $"{DateTime.Now:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..4]}";
        public static int SetPrices(Dictionary<long, double> v, string user, string method = "تعديل مباشر") { using var s = new Sess(true); string b = Batch(); int n = v.Count(x => Price(s, x.Key, x.Value, method, user, b)); s.Commit(); if (n > 0) Audit("تعديل أسعار", $"{n} صنف", method, user); return n; }
        public static int SetUsd(IEnumerable<long> ids, double v, string user) { if (v < 0) throw new FinError("السعر ماينفعش بالسالب"); using var s = new Sess(true); int n = s.Exec($"UPDATE items SET price_usd=@v WHERE id IN {In(ids)}", ("v", Q2(v))); s.Commit(); Audit("تعديل أسعار", $"{n} صنف", $"سعر التصدير $ {v:0.##}", user); return n; }
        public static readonly (string K, string Label)[] Methods_ = { ("inc", "زيادة مبلغ"), ("dec", "تخفيض مبلغ"), ("inc_pct", "زيادة نسبة %"), ("dec_pct", "تخفيض نسبة %"), ("set", "سعر جديد مباشر") };
        public static double NewPrice(double old, string m, double v) => m switch { "inc" => Q2(old + v), "dec" => Q2(Math.Max(old - v, 0)), "inc_pct" => Q2(old * (1 + v / 100)), "dec_pct" => Q2(Math.Max(old * (1 - v / 100), 0)), "set" => Q2(v), _ => throw new FinError("طريقة التعديل مش معروفة") };
        public static List<Row> PriceLog(string q, DateOnly? d1, DateOnly? d2)
        { var w = new W().Like(T(q), "code", "name", "[user]"); if (d1 is { } a) w.And("at>=@a", ("a", a.ToDateTime(TimeOnly.MinValue))); if (d2 is { } b) w.And("at<@b", ("b", b.AddDays(1).ToDateTime(TimeOnly.MinValue))); using var s = new Sess(); return Rs(s, "at:t code name old:n new:n method user", "SELECT at,code,name,old_price,new_price,method,[user] FROM price_log" + w.Sql + " ORDER BY id DESC" + Top(3000), w.Ps).Select(r => { r["diff"] = Q2(r.D("new") - r.D("old")); return r; }).ToList(); }
        public static int PriceLogCount() { using var s = new Sess(); return (int)s.Num("SELECT COUNT(*) FROM price_log"); }
        public static int SetGs1(Dictionary<long, string> v, string user)
        {
            using var s = new Sess(true); int n = 0; foreach (var (id, raw) in v) { string g = T(raw); if (g != "" && !g.All(char.IsAsciiDigit)) throw new FinError($"باركود GS1 لازم أرقام بس ({g})"); if (g.Length > 20) throw new FinError($"الباركود {g} أطول من 20 رقم"); if (g.Length >= 8 && s.One("SELECT MIN(code) FROM items WHERE gs1=@g AND id<>@i", ("g", g), ("i", id)) is string c) throw new FinError($"الباركود {g} متسجّل على الصنف {c}"); n += s.Exec("UPDATE items SET gs1=@g WHERE id=@i AND gs1<>@g", ("g", g), ("i", id)); }
            s.Commit(); if (n > 0) Audit("تعديل GS1 للأصناف", $"{n} صنف", "", user); return n;
        }
        /// <summary>كود GS1 في سطور فاتورة (حتى النهائية) — ومش مسموح لو اتبعتت.</summary>
        public static int SetInvoiceGs1(long inv, Dictionary<long, string> lines, string user)
        {
            using var s = new Sess(true); var i = s.All("SELECT number,eta_status FROM invoices WHERE id=@i", r => (N: r.Str(0), E: r.Str(1)), ("i", inv))[0]; if (i.E is "Valid" or "Submitted" or "في الانتظار" or "جاري الإرسال") throw new FinError($"الفاتورة {i.N} حالتها عند المصلحة «{i.E}» — مينفعش يتعدّل الـ GS1 بتاعها دلوقتي"); int n = 0;
            foreach (var (id, raw) in lines) { string g = T(raw); if (g != "" && !g.All(char.IsAsciiDigit)) throw new FinError($"باركود GS1 لازم أرقام بس ({g})"); if (s.Exec("UPDATE invoice_lines SET gs1=@g WHERE id=@l AND invoice_id=@i AND gs1<>@g", ("g", g), ("l", id), ("i", inv)) == 0) continue; n++; if (g != "" && s.One("SELECT item_id FROM invoice_lines WHERE id=@l", ("l", id)) is { } it) s.Exec("UPDATE items SET gs1=@g WHERE id=@i", ("g", g), ("i", it)); }
            s.Commit(); Log("تعديل GS1 في فاتورة", "invoices", new[] { inv }, user, $"العدد: {n}"); return n;
        }
        static readonly JsonSerializerOptions Jo = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        public static Dictionary<string, string> Extra(string js) { try { return JsonDocument.Parse(js is { Length: > 1 } ? js : "{}").RootElement.EnumerateObject().ToDictionary(x => x.Name, x => x.Value.ToString()); } catch (JsonException) { return new(); } }
        internal static string Dump(Dictionary<string, string> d) { var x = d.Where(k => k.Value != "").ToDictionary(k => k.Key, k => k.Value); return x.Count == 0 ? "" : JsonSerializer.Serialize(x, Jo); }
        /// <summary>إضافة أو تعديل صنف — كل الأعمدة، وتغيير السعر بيتسجّل.</summary>
        public static long SaveItem(long id, Dictionary<string, object?> v, Dictionary<string, string> cf, string user, string? seen = null)
        {
            string code = T(v["code"] as string), g = T(v["gs1"] as string); if (code == "") throw new FinError("الكود مطلوب"); if (g != "" && !g.All(char.IsAsciiDigit)) throw new FinError("باركود GS1 لازم أرقام بس"); using var s = new Sess(true); Same(s, "items", id, seen); if (Convert.ToInt64(s.One("SELECT MIN(id) FROM items WHERE code=@c", ("c", code)) ?? 0L) is var d && d != 0 && d != id) throw new FinError("الكود ده موجود"); string sort = Services.CanonSorting(v["sorting"] as string);
            var snap = ItemSnap(s, id == 0 ? Array.Empty<long>() : new[] { id }); double usd = v.TryGetValue("price_usd", out var uv) && uv is double ud ? ud : 0;
            if (id == 0) id = s.Insert("items", ItemCols(code, g, T(v["name"] as string), T(v["size"] as string), "", T(v["kind"] as string), sort, T(v["pricing_spec"] as string), T(v["color"] as string), 0, (double)v["meters_per_box"]!, (double)v["price"]!, (bool)v["active"]!, usd, 0, DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Dump(cf)));
            else
            {
                Price(s, id, (double)v["price"]!, "تعديل الصنف", user, Batch()); var ex = Extra(s.One("SELECT extra FROM items WHERE id=@i", ("i", id)) as string ?? ""); foreach (var (k, x) in cf) ex[k] = x;
                s.Exec("UPDATE items SET code=@c,gs1=@g,name=@n,size=@z,kind=@k,sorting=@so,pricing_spec=@sp,color=@co,meters_per_box=@m,active=@a,extra=@x WHERE id=@i", ("c", code), ("g", g), ("n", T(v["name"] as string)), ("z", T(v["size"] as string)), ("k", T(v["kind"] as string)), ("so", sort), ("sp", T(v["pricing_spec"] as string)), ("co", T(v["color"] as string)), ("m", v["meters_per_box"]), ("a", v["active"]), ("x", Dump(ex)), ("i", id));
            }
            if (v.ContainsKey("price_usd")) s.Exec("UPDATE items SET price_usd=@u WHERE id=@i", ("u", usd), ("i", id)); ItemDiff(s, snap, ItemSnap(s, new[] { id }), user); s.Commit(); Audit("حفظ صنف", code, T(v["name"] as string), user); return id;
        }
        static (string, object?)[] ItemCols(string code, string gs1, string name, string size, string cat, string kind, string sort, string spec, string color, double tiles, double m, double price, bool active, double usd, double min, string added, string extra) => new (string, object?)[] { ("extra", extra), ("code", code), ("gs1", gs1), ("name", name), ("size", size), ("category", cat), ("kind", kind), ("sorting", sort), ("pricing_spec", spec), ("color", color), ("tiles_per_box", tiles), ("meters_per_box", m), ("price", price), ("active", active), ("added_at", added), ("price_usd", usd), ("min_stock", min), ("cost", 0.0), ("barcode", "") };
        public static readonly string[] ItemHead = { "كود الصنف", "اسم الصنف", "باركود GS1", "المقاس", "الفئة العامة", "النوع", "الفرز", "مواصفات التسعير", "اللون", "البلاطات", "المتر", "السعر", "السعر بالدولار", "حد الطلب (م2)", "الحالة" };
        public static ImpResult ImportItems(string path, bool apply)
        {
            var o = new ImpResult(); using var s = new Sess(true); var have = s.All("SELECT code,id,name FROM items", r => (r.Str(0), (I: r.Lng(1), N: r.Str(2)))).ToDictionary(x => x.Item1, x => x.Item2); var snap = apply ? ItemSnap(s) : new(); var grades = Grades(); var seen = new HashSet<string>(); string b = Batch();
            foreach (var r in ReadRows(path, ItemHead.Concat(new[] { "كود", "GS1", "الاسم", "التصنيف", "السعه المترية", "السعة المترية", "السعر (ج.م)", "حد الطلب", "الحد الأدنى", "تاريخ الإضافة", "الكود", "سعر المتر", "م²/كرتونة", "سعر التصدير ($)" }).ToArray()))      // وكمان عناوين الملف اللي البرنامج نفسه بيصدّره
            {
                string code = r.T("كود الصنف", "كود", "الكود"); if (code == "") { o.Errors.Add($"سطر {r.N}: كود الصنف فاضي"); continue; } if (!seen.Add(code)) o.Errors.Add($"سطر {r.N}: الكود {code} متكرر في الملف (هياخد آخر سطر)");
                string gs = r.T("باركود GS1", "GS1"), nm = r.T("اسم الصنف", "الاسم"), sz = r.T("المقاس"), cat = r.T("الفئة العامة"), kd = r.T("النوع", "التصنيف"), so = Services.CanonSorting(r.T("الفرز")), sp = r.T("مواصفات التسعير"), co = r.T("اللون"), ad = Cut(r.T("تاريخ الإضافة"), 16); string? nx = null; foreach (var nc in new[] { "البلاطات", "المتر", "السعه المترية", "السعة المترية", "السعر", "السعر (ج.م)", "السعر بالدولار", "سعر التصدير", "سعر المتر", "م²/كرتونة", "سعر التصدير ($)", "حد الطلب (م2)", "حد الطلب", "الحد الأدنى" }) if (r.T(nc) is var nt && nt is not ("" or "—" or "-") && (!nt.Any(char.IsDigit) || nt.StartsWith('-'))) nx = $"{nc} = «{nt}»"; if (nx != null) { o.Errors.Add($"سطر {r.N}: رقم غلط ({nx}) — السطر اتساب"); continue; } double ti = r.F("البلاطات"), me = r.F("المتر", "السعه المترية", "السعة المترية", "م²/كرتونة"), pr = r.F("السعر", "السعر (ج.م)", "سعر المتر"), us = r.F("السعر بالدولار", "سعر التصدير", "سعر التصدير ($)"), mi = r.F("حد الطلب (م2)", "حد الطلب", "الحد الأدنى"); bool on = r.T("الحالة") != "معطل", old = have.TryGetValue(code, out var h);
                if (so != "" && !grades.Contains(so)) { grades.Add(so); o.Errors.Add($"سطر {r.N}: ⚠ فرز جديد «{so}» — هيتضاف للقايمة. لو غلطة كتابة صلّحها في الملف قبل الحفظ"); } if (!old && nm == "") { o.Errors.Add($"سطر {r.N}: صنف جديد ({code}) من غير اسم"); continue; } o.Preview.Add($"{(old ? "✎ تحديث" : "＋ جديد")}: {code} — {(nm != "" ? nm : h.N)}" + (pr != 0 ? $" — {M(pr)} ج.م" : "") + (us != 0 ? $" — $ {M(us)}" : "")); if (old) o.Updated++; else o.New++;
                if (!apply) { if (!old) have[code] = (0, nm); continue; }
                if (!old) { have[code] = (s.Insert("items", ItemCols(code, gs, nm, sz, cat, kd, so, sp, co, ti, me, pr, on, us, mi, ad, "")), nm); continue; }
                if (pr != 0) Price(s, h.I, pr, "استيراد من Excel", Session.Name, b);
                // صنف موجود: العمود الناقص أو الخانة الفاضية ماتمسحش البيانات القديمة
                var set = new List<string>(); var ps = new List<(string, object?)> { ("i", h.I) }; void U(string c, object? v, bool on2) { if (!on2) return; set.Add($"{c}=@{c}"); ps.Add((c, v)); }
                U("gs1", gs, gs != ""); U("name", nm, nm != ""); U("size", sz, sz != ""); U("category", cat, cat != ""); U("kind", kd, kd != ""); U("sorting", so, r.T("الفرز") != ""); U("pricing_spec", sp, sp != ""); U("color", co, co != ""); U("tiles_per_box", ti, ti != 0); U("meters_per_box", me, me != 0); U("active", on, r.T("الحالة") != ""); U("added_at", ad, ad != ""); U("price_usd", us, us != 0); U("min_stock", mi, mi != 0);
                if (set.Count > 0) s.Exec("UPDATE items SET " + string.Join(",", set) + " WHERE id=@i", ps.ToArray());
            }
            if (apply) { ItemDiff(s, snap, ItemSnap(s), Session.Name); s.Commit(); } return o;
        }
        public static ImpResult ImportGs1(string path, bool apply)
        {
            var o = new ImpResult(); string[] bc = { "Barcode", "GTIN", "GS1", "باركود", "باركود GS1" }, cd = { "Sku Number", "SKU", "Sku", "كود الصنف", "الكود" }, na = { "Description Arabic", "Functional Name Arabic", "اسم الصنف", "الوصف بالعربي", "Description English", "Functional Name English" }, va = { "Variant English", "Variant Arabic", "المقاس" }, ne = { "Net Content", "المتر", "السعة المترية" };
            using var s = new Sess(true); var by = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase); var taken = new Dictionary<string, string>(); foreach (var r in Rs(s, "id:i code gs1 name size m:n", "SELECT id,code,gs1,name,size,meters_per_box FROM items")) { by[r.S("code").Trim()] = r; if (r.S("gs1") != "") taken[r.S("gs1")] = r.S("code"); } var seen = new HashSet<string>(); static string C(string x) => x.EndsWith(".0") ? x[..^2] : x;
            foreach (var r in ReadRows(path, bc.Concat(cd).Concat(na).Concat(va).Concat(ne).ToArray()))
            {
                string b = C(r.T(bc)), c = C(r.T(cd)); if (b == "" && c == "") continue; if (b == "") { o.Errors.Add($"سطر {r.N}: مفيش باركود GS1 ({c})"); continue; } if (c == "") { o.Errors.Add($"سطر {r.N}: الباركود {b} من غير كود صنف (Sku) — مش هيتربط بصنف"); continue; } if (!b.All(char.IsAsciiDigit)) { o.Errors.Add($"سطر {r.N}: الباركود «{b}» مش أرقام"); continue; }
                if (!seen.Add(b)) { o.Errors.Add($"سطر {r.N}: الباركود {b} متكرر في الملف"); continue; } if (taken.TryGetValue(b, out var other) && !other.Equals(c, StringComparison.OrdinalIgnoreCase)) { o.Errors.Add($"سطر {r.N}: الباركود {b} متسجّل قبل كده على صنف تاني ({other})"); continue; }
                if (!by.TryGetValue(c, out var it)) { o.Preview.Add($"مش موجود — اتعدّى: {c} — {r.T(na)} — {b}"); continue; } if (it.S("gs1") != b) { o.Updated++; o.Preview.Add($"✎ تحديث الباركود: {c} — {it.S("name")} — {b}"); }
                if (apply) s.Exec("UPDATE items SET gs1=@g,name=@n,size=@z,meters_per_box=@m WHERE id=@i", ("g", b), ("n", it.S("name") != "" ? it.S("name") : r.T(na)), ("z", it.S("size") != "" ? it.S("size") : r.T(va)), ("m", it.D("m") != 0 ? it.D("m") : r.F(ne)), ("i", it.L("id")));
            }
            if (apply) s.Commit(); return o;
        }
        public static ImpResult ImportPrices(string path, bool apply)
        {
            var o = new ImpResult(); using var s = new Sess(true); string b = Batch(); var by = new Dictionary<string, (long I, string C, string N, double P)>(); var gs = new Dictionary<string, (long I, string C, string N, double P)>();
            foreach (var (it, g) in s.All("SELECT id,code,name,price,gs1 FROM items ORDER BY id", x => ((I: x.Lng(0), C: x.Str(1), N: x.Str(2), P: Q2(x.Dbl(3))), x.Str(4)))) { by.TryAdd(it.C, it); if (g != "") gs.TryAdd(g, it); } var seen = new Dictionary<long, int>();
            foreach (var r in ReadRows(path, "كود الصنف", "السعر الجديد", "كود", "السعر"))
            {
                string c = r.T("كود الصنف", "كود", "الكود", "code"); var raw = r.Pick("السعر الجديد", "السعر", "price", "new_price"); if (c == "" || Blank(raw)) continue;
                if (!by.TryGetValue(c, out var it) && !gs.TryGetValue(c, out it)) { o.Errors.Add($"سطر {r.N}: الكود {c} مش موجود في الأصناف"); continue; }
                if (raw is string rs && !rs.Any(char.IsDigit)) { o.Errors.Add($"سطر {r.N}: السعر «{rs}» مش رقم ({c})"); continue; } double p = Q2(ToNumber(raw)); if (p < 0) { o.Errors.Add($"سطر {r.N}: السعر بالسالب ({c})"); continue; }
                if (seen.TryGetValue(it.I, out int was)) { o.Errors.Add($"سطر {r.N}: الكود {c} متكرر (سطر {was}) — اتاخد أول سطر"); continue; } seen[it.I] = r.N; if (it.P == p) continue;
                o.Updated++; o.Preview.Add($"✎ {it.C} — {it.N}: {M(it.P)} ← {M(p)}{(p == 0 ? "  ⚠ صفر" : "")}"); if (apply) Price(s, it.I, p, "استيراد من Excel", Session.Name, b);
            }
            if (apply) s.Commit(); return o;
        }

        // ------------------------------------------------------------------ العملاء المحليين
        public static readonly Dictionary<string, string> RTypes = new() { ["B"] = "شركة (B)", ["P"] = "شخص (P)", ["F"] = "أجنبي (F)" };
        const string CM = "id:i code name nickname country cc city tax_id address phone notes active:b rtype limit:n since extra kind", CS = "SELECT id,old_code,name,nickname,country,country_code,governorate,tax_id,address,phone,notes,active,receiver_type,credit_limit,since,extra,kind FROM customers";
        static Row CF(Row r) { r["status"] = r.B("active") ? "نشط" : "معطل"; r["rt"] = RTypes.GetValueOrDefault(r.S("rtype"), ""); return r; }
        public static List<Row> Customers(bool export, string q = "", bool? active = null, string country = "")
        { var w = new W().And(export ? "kind='export'" : "kind<>'export'").Like(T(q).TrimStart('#'), "name", "nickname", "old_code", "country", "address", "governorate", "tax_id"); if (active is bool a) w.And("active=@a", ("a", a)); if (country != "") w.And("country=@co", ("co", country)); using var s = new Sess(); var l = Rs(s, CM, CS + w.Sql + " ORDER BY name", w.Ps).Select(CF).ToList(); return export ? l.OrderBy(r => long.TryParse(r.S("code"), out var n) ? n : long.MaxValue).ThenBy(r => r.S("code"), StringComparer.Ordinal).ToList() : l; }
        public static Row Customer(long id) { using var s = new Sess(); return Rs(s, CM, CS + " WHERE id=@i", ("i", id)).Select(CF).FirstOrDefault() ?? throw new FinError("العميل مش موجود"); }
        public static string CLabel(Row c) { string nick = c.S("nickname") != "" && c.S("nickname") != c.S("name") ? $" ({c.S("nickname")})" : ""; return c.S("kind") == "export" ? $"#{c.S("code")} - {c.S("name")}{nick} - [{(c.S("cc") != "" ? c.S("cc") : c.S("country"))}]" : c.S("name") + nick + (c.S("city") != "" ? $"  — {c.S("city")}" : ""); }
        static (string, object?)[] CIns(string name, string tax, string rt, string extra, string gov, string addr, string phone, string notes, bool active, double lim, string nick, string code, string since, string kind, string country, string cc) => new (string, object?)[] { ("name", name), ("tax_id", tax), ("receiver_type", rt), ("extra", extra), ("governorate", gov), ("address", addr), ("phone", phone), ("notes", notes), ("active", active), ("credit_limit", lim), ("nickname", nick), ("old_code", code), ("since", since), ("kind", kind), ("country", country), ("country_code", cc) };
        public static long SaveCustomer(long id, Func<string, string> v, double limit, bool active, string rtype, Dictionary<string, string> cf, string user, string? seen = null)
        {
            string n = T(v("name")); if (n == "") throw new FinError("الاسم مطلوب"); if (T(v("tax_id")).Any(char.IsLetter)) throw new FinError("الرقم الضريبي / القومي لازم أرقام بس"); if (T(v("phone")).Any(char.IsLetter)) throw new FinError("التليفون فيه حروف"); if (limit < 0) throw new FinError("حد الائتمان ماينفعش بالسالب"); using var s = new Sess(true); Same(s, "customers", id, seen); if (!CanCredit) limit = id == 0 ? 0 : s.Num("SELECT credit_limit FROM customers WHERE id=@i", ("i", id)); var snap = CustSnap(s, id == 0 ? Array.Empty<long>() : new[] { id });
            if (id == 0) id = s.Insert("customers", CIns(n, T(v("tax_id")), rtype, Dump(cf), T(v("city")), T(v("address")), T(v("phone")), T(v("notes")), active, limit, T(v("nickname")), "", T(v("since")), "local", "", ""));
            else s.Exec("UPDATE customers SET name=@n,tax_id=@t,receiver_type=@r,governorate=@g,address=@a,phone=@p,notes=@o,active=@ac,credit_limit=@l,since=@s,nickname=@k,extra=@x WHERE id=@i", ("n", n), ("t", T(v("tax_id"))), ("r", rtype), ("g", T(v("city"))), ("a", T(v("address"))), ("p", T(v("phone"))), ("o", T(v("notes"))), ("ac", active), ("l", limit), ("s", T(v("since"))), ("k", T(v("nickname"))), ("x", Dump(cf)), ("i", id));
            CustDiff(s, snap, CustSnap(s, new[] { id }), user); s.Commit(); Audit("حفظ عميل", n, "", user); return id;
        }
        /// <summary>تنبيه قبل الحفظ (مش منع): اسم أو رقم ضريبي متسجل قبل كده، أو عدد أرقام غير 9/14.</summary>
        public static string CustomerWarn(long id, string name, string tax)
        {
            name = T(name); tax = T(tax); var w = new List<string>(); using var s = new Sess(); foreach (var (n, x) in s.All("SELECT name,tax_id FROM customers WHERE kind<>'export' AND id<>@i", r => (r.Str(0), r.Str(1)), ("i", id))) { if (FilterTable.Fold(n) == FilterTable.Fold(name)) w.Add($"• فيه عميل بنفس الاسم: {n}"); else if (tax != "" && x == tax) w.Add($"• الرقم الضريبي ده متسجل للعميل: {n}"); }
            int d = tax.Count(char.IsDigit); if (tax != "" && d is not (9 or 14)) w.Add($"• الرقم مكتوب {d} رقم — المفروض 9 للشركة أو 14 للرقم القومي"); return string.Join("\n", w.Take(5));
        }
        /// <summary>حد الائتمان للحسابات والمدير بس (قرار المستخدم 31-12-2026).</summary>
        public static bool CanCredit => Session.Has("permit_approve", "credit_override"); public const string NoCredit = "حد الائتمان بيغيّره الحسابات أو المدير بس.";
        public static int CreditFor(IEnumerable<long> ids, double lim, string user) { if (!CanCredit) throw new FinError(NoCredit); if (lim < 0) throw new FinError("حد الائتمان ماينفعش بالسالب"); var l = ids.ToList(); int n = CSet(l, "kind<>'export'", "credit_limit=@l", user, ("l", lim)); Audit("حد ائتمان", $"{n} عميل محدد", M(lim), user); return n; }
        static int CSet(IEnumerable<long> ids, string from, string set, string user, params (string, object?)[] ps) { var l = ids.ToList(); using var s = new Sess(true); var snap = CustSnap(s, l); int n = s.Exec($"UPDATE customers SET {set} WHERE id IN {In(l)} AND {from}", ps); CustDiff(s, snap, CustSnap(s, l), user); s.Commit(); return n; }
        /// <summary>العملاء اللي هيتغيّر حدّهم: المحافظة بأي طريقة كتابة (القاهره = القاهرة).</summary>
        public static List<long> CreditIds(string gov) { using var s = new Sess(); string g = Norm(gov); return s.All("SELECT id,governorate FROM customers WHERE kind<>'export'", r => (r.Lng(0), r.Str(1))).Where(x => g == "" || Norm(x.Item2) == g).Select(x => x.Item1).ToList(); }
        public static int BulkCredit(string gov, double lim, string user) { if (!CanCredit) throw new FinError(NoCredit); if (lim < 0) throw new FinError("حد الائتمان ماينفعش بالسالب"); var ids = CreditIds(gov); if (ids.Count == 0) throw new FinError($"مفيش عملاء في محافظة «{T(gov)}»"); int n = 0; foreach (var c in ids.Chunk(500)) n += CSet(c, "kind<>'export'", "credit_limit=@l", user, ("l", lim)); Audit("حد ائتمان جماعي", T(gov) == "" ? "كل العملاء" : T(gov), $"{n} عميل — {M(lim)}", user); return n; }
        public static readonly string[] CustHead = { "اسم العميل", "اسم الشهرة", "الرقم الضريبي", "نوع المستلم", "المحافظة", "العنوان", "التليفون", "الكود القديم" };
        public static ImpResult ImportCustomers(string path, bool apply)
        {
            var o = new ImpResult(); using var s = new Sess(true); var have = new Dictionary<string, long>(); var snap = apply ? CustSnap(s) : new(); foreach (var (i, n, t) in s.All("SELECT id,name,tax_id FROM customers WHERE kind<>'export'", r => (r.Lng(0), r.Str(1), r.Str(2)))) have[t != "" ? t : n] = i;
            foreach (var r in ReadRows(path, CustHead))
            {
                string n = r.T("اسم العميل", "الاسم"); if (n == "") { o.Errors.Add($"سطر {r.N}: اسم العميل فاضي"); continue; } string tax = TaxOf(r, "الرقم الضريبي", "الرقم الضريبي/القومي", "الرقم الضريبى"); if (tax.Any(char.IsLetter)) { o.Errors.Add($"سطر {r.N}: الرقم الضريبي لازم أرقام بس ({n})"); continue; }
                string rt = r.T("نوع المستلم"); rt = rt.StartsWith("B") || rt.Contains("شركة") ? "B" : "P"; string gov = r.T("المحافظة"), ad = r.T("العنوان"), ph = r.T("التليفون", "الهاتف", "الموبايل"), nk = r.T("اسم الشهرة"), cd = r.T("الكود في النظام القديم", "الكود القديم", "الكود"), key = tax != "" ? tax : n; bool old = have.TryGetValue(key, out var id); o.Preview.Add($"{(old ? "✎ تحديث" : "＋ جديد")}: {cd} — {n} — {gov}"); if (old) o.Updated++; else o.New++;
                if (!apply) { have[key] = id; continue; } if (!old) { have[key] = s.Insert("customers", CIns(n, tax, rt, "", gov, ad, ph, "", true, 0, nk, cd, "", "local", "", "")); continue; }
                foreach (var (c, v) in new[] { ("name", n), ("tax_id", tax), ("receiver_type", rt), ("governorate", gov), ("address", ad), ("phone", ph), ("nickname", nk), ("old_code", cd) }) if (v != "") s.Exec($"UPDATE customers SET {c}=@v WHERE id=@i", ("v", v), ("i", id));
            }
            if (apply) { CustDiff(s, snap, CustSnap(s), Session.Name); s.Commit(); } return o;
        }

        // ------------------------------------------------------------------ وكلاء التصدير
        public static readonly Dictionary<string, string> CC = "السودان=SD;اليمن=YE;فلسطين=PS;الأردن=JO;لبنان=LB;ليبيا=LY;سوريا=SY;تركيا=TR;قبرص=CY;رومانيا=RO;السنغال=SN;غينيا=GN;كينيا=KE;رواندا=RW;الصومال=SO;سلطنة عمان=OM;أرمينيا=AM;بوركينا فاسو=BF;الكونغو=CG;مقدونيا الشمالية=MK;كوسوفو=XK;kosovo=XK;الكاميرون=CM;السويد=SE;جيبوتي=DJ;المملكة المتحدة=GB;بلغاريا=BG;تانزانيا=TZ;صربيا=RS;مالي=ML;هايتي=HT;مايوت=YT;مدغشقر=MG;غانا=GH;ليبيريا=LR;الإمارات العربية المتحدة=AE;السعودية=SA;العراق=IQ;الكويت=KW;قطر=QA;البحرين=BH;الجزائر=DZ;تونس=TN;المغرب=MA;إثيوبيا=ET;نيجيريا=NG;تشاد=TD;اليونان=GR;إيطاليا=IT".Split(';').Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]);
        public static readonly string[] AgentHead = { "الكود", "اسم العميل / الشركة", "اسم الشهرة", "الدولة", "كود الدولة", "المدينة / المقاطعة", "الرقم الضريبي الدولي", "العنوان وميناء الاستلام", "التليفون", "ملاحظات", "الحالة" };
        public static List<string> Countries() { using var s = new Sess(); return s.All("SELECT DISTINCT country FROM customers WHERE kind='export'", r => r.Str(0)).Where(x => x != "").Concat(CC.Keys.Where(k => k != "kosovo")).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList(); }
        static string NextAgent(Sess s) { var n = s.All("SELECT old_code FROM customers WHERE kind='export'", r => long.TryParse(r.Str(0), out var x) ? x : 0); long m = n.DefaultIfEmpty(0).Max(); return (m > 0 ? m + 1 : 1000001).ToString(); }
        public static string NextAgent() { using var s = new Sess(); return NextAgent(s); }
        public static long SaveAgent(long id, Func<string, string> v, bool active, string user, string? seen = null)
        {
            string n = T(v("name")), code = T(v("code")).TrimStart('#'), co = T(v("country")); if (n == "") throw new FinError("اسم العميل / الشركة مطلوب"); if (co == "") throw new FinError("الدولة مطلوبة"); using var s = new Sess(true); Same(s, "customers", id, seen); if (code == "") code = NextAgent(s); if (s.One("SELECT MIN(name) FROM customers WHERE kind='export' AND old_code=@c AND id<>@i", ("c", code), ("i", id)) is string dup) throw new FinError($"الكود {code} مستخدم قبل كده للوكيل: {dup}");
            var snap = CustSnap(s, id == 0 ? Array.Empty<long>() : new[] { id }); string nk = T(v("nickname")) != "" ? T(v("nickname")) : n, cc = Cut(T(v("cc")) != "" ? T(v("cc")).ToUpperInvariant() : CC.GetValueOrDefault(co, ""), 4);
            if (id == 0) id = s.Insert("customers", CIns(n, T(v("tax_id")), "F", "", T(v("city")), T(v("address")), T(v("phone")), T(v("notes")), active, 0, nk, code, "", "export", co, cc));
            else s.Exec("UPDATE customers SET name=@n,old_code=@c,nickname=@k,country=@co,country_code=@cc,governorate=@g,tax_id=@t,address=@a,phone=@p,notes=@o,active=@ac WHERE id=@i AND kind='export'", ("n", n), ("c", code), ("k", nk), ("co", co), ("cc", cc), ("g", T(v("city"))), ("t", T(v("tax_id"))), ("a", T(v("address"))), ("p", T(v("phone"))), ("o", T(v("notes"))), ("ac", active), ("i", id)); CustDiff(s, snap, CustSnap(s, new[] { id }), user); s.Commit(); Audit("حفظ وكيل تصدير", $"{code} — {n}", co, user); return id;
        }
        public static int SetActive(IEnumerable<long> ids, bool on, string user) { int n = CSet(ids, "kind='export'", "active=@a", user, ("a", on)); Audit(on ? "تنشيط وكيل تصدير" : "تعطيل وكيل تصدير", $"{n} وكيل", "", user); return n; }
        public static ImpResult ImportAgents(string path, bool apply)
        {
            var o = new ImpResult(); using var s = new Sess(true); var have = new Dictionary<string, long>(); var snap = apply ? CustSnap(s) : new(); foreach (var (c, i) in s.All("SELECT old_code,id FROM customers WHERE kind='export'", r => (r.Str(0), r.Lng(1)))) have[c] = i;
            foreach (var r in ReadRows(path, AgentHead))
            {
                string n = r.T("اسم العميل / الشركة", "اسم العميل", "الاسم"), code = r.T("الكود").TrimStart('#'), co = r.T("الدولة"); if (n == "" && code == "") continue; if (n == "") { o.Errors.Add($"سطر {r.N}: الاسم فاضي"); continue; } if (co == "") { o.Errors.Add($"سطر {r.N}: الدولة فاضية ({n})"); continue; } long id = 0; bool old = code != "" && have.TryGetValue(code, out id); string st = r.T("الحالة");
                string nk = r.T("اسم الشهرة") is { Length: > 0 } a ? a : n, cc = Cut((r.T("كود الدولة") is { Length: > 0 } b ? b : CC.GetValueOrDefault(co, "")).ToUpperInvariant(), 4), ci = r.T("المدينة / المقاطعة", "المدينة"), tx = r.T("الرقم الضريبي الدولي", "الرقم الضريبي"), ad = r.T("العنوان وميناء الاستلام", "العنوان"), ph = r.T("التليفون"), nt = r.T("ملاحظات"); o.Preview.Add($"{(old ? "✎ تحديث" : "＋ جديد")}: {code} — {n} — {co}"); if (old) o.Updated++; else o.New++; if (!apply) continue;
                if (old) { foreach (var (c, v) in new[] { ("name", n), ("nickname", nk), ("country", co), ("country_code", cc), ("governorate", ci), ("tax_id", tx), ("address", ad), ("phone", ph), ("notes", nt) }) if (v != "" || c == "notes") s.Exec($"UPDATE customers SET {c}=@v WHERE id=@i", ("v", v), ("i", id)); if (st != "") s.Exec("UPDATE customers SET active=@a WHERE id=@i", ("a", st != "معطل"), ("i", id)); }
                else { if (code == "") code = NextAgent(s); have[code] = s.Insert("customers", CIns(n, tx, "F", "", ci, ad, ph, nt, st != "معطل", 0, nk, code, "", "export", co, cc)); }
            }
            if (apply) { CustDiff(s, snap, CustSnap(s), Session.Name); s.Commit(); } return o;
        }

        // ------------------------------------------------------------------ سعر الدولار
        public static string MonthLabel(DateOnly d) => $"{new[] { "يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر" }[d.Month - 1]} {d.Year}";
        const string RM = "id:i rate:n date:d by at:t source", RS = "SELECT id,rate,date,[by],at,source FROM exchange_rates WHERE currency='USD' AND source";
        /// <summary>سعر الشهر اليدوي؛ ولو مش متسجل: آخر سعر قبله وok=false.</summary>
        public static (double Rate, DateOnly? Date, string By, bool Ok, DateOnly Month) Rate(DateOnly? on = null)
        {
            var d = on ?? Today; var a = new DateOnly(d.Year, d.Month, 1); var b = a.AddMonths(1); using var s = new Sess(); var r = Rs(s, RM, RS + "<>'API' AND date>=@a AND date<@b ORDER BY id DESC", ("a", a), ("b", b)).FirstOrDefault(); if (r != null) return (r.D("rate"), r.Dt("date"), r.S("by"), true, a);
            r = Rs(s, RM, RS + "<>'API' AND date<@b ORDER BY date DESC,id DESC", ("b", b)).FirstOrDefault(); return r != null ? (r.D("rate"), r.Dt("date"), r.S("by"), false, a) : (50, null, "", false, a);
        }
        public static Row? Market() { using var s = new Sess(); return Rs(s, RM, RS + "='API' ORDER BY date DESC,id DESC").FirstOrDefault(); }
        public static void SetRate(double rate, DateOnly d, string user, bool market = false)
        { if (rate is < 1 or > 1000) throw new FinError("سعر الصرف مش منطقي — اكتب سعر الدولار بالجنيه (مثلاً 54.50)"); if (!market) d = new DateOnly(d.Year, d.Month, 1); using var s = new Sess(true); s.Insert("exchange_rates", ("currency", "USD"), ("rate", Math.Round(rate, 4)), ("date", d), ("by", user), ("at", DateTime.Now), ("source", market ? "API" : "يدوي")); s.Commit(); Audit("سعر الدولار", MonthLabel(d), $"{rate:0.####}", user); }
        public static List<Row> RateHistory() { using var s = new Sess(); var l = Rs(s, RM, RS + "<>'API' ORDER BY date DESC,id DESC" + Top(500)); for (int i = 0; i < l.Count; i++) { l[i]["month"] = l[i].Dt("date") is { } d ? MonthLabel(d) : ""; l[i]["change"] = i + 1 < l.Count ? Math.Round(l[i].D("rate") - l[i + 1].D("rate"), 4) : null; } return l; }
        public static async Task<double> FetchRate()
        { try { using var h = new HttpClient { Timeout = TimeSpan.FromSeconds(8) }; using var j = JsonDocument.Parse(await h.GetStringAsync("https://open.er-api.com/v6/latest/USD")); return j.RootElement.GetProperty("rates").GetProperty("EGP").GetDouble(); } catch (Exception e) { throw new FinError($"مقدرتش أجيب السعر من الإنترنت ({e.Message}). اكتب السعر يدوي."); } }

        // ------------------------------------------------------------------ قائمة أسعار التصدير
        public static readonly (string K, string Label)[] BuiltinSpecs = { ("digital", "ديجيتال (لامع / مط / ديكور / فورم)"), ("heavy", "هيفي 12 مللي (H.D / H.W)"), ("laser", "ديجيتال قطع ليزر"), ("strips", "شرائح") };
        /// <summary>نوع مواصفات مخصّص يضيفه المستخدم: مفتاح ثابت + اسم للعرض + كلمة مفتاحية بتتعرّف بيها الأصناف في التسعير.</summary>
        public sealed record SpecType(string Key, string Label, string Keyword);
        static List<SpecType>? _specCache;
        public static List<SpecType> CustomSpecs() { if (_specCache != null) return _specCache; try { var v = Setting("pricing_specs_custom"); _specCache = string.IsNullOrWhiteSpace(v) ? new() : System.Text.Json.JsonSerializer.Deserialize<List<SpecType>>(v) ?? new(); } catch { _specCache = new(); } return _specCache; }
        public static void SaveCustomSpecs(IEnumerable<SpecType> l)
        {
            var used = new HashSet<string>(BuiltinSpecs.Select(x => x.K)); var clean = new List<SpecType>();
            foreach (var x in l) { string lab = (x.Label ?? "").Trim(); if (lab == "") continue; string key = (x.Key ?? "").Trim(); if (key == "" || !used.Add(key)) { int i = 0; while (!used.Add("c" + i)) i++; key = "c" + i; } string kw = (x.Keyword ?? "").Trim(); clean.Add(new SpecType(key, lab, kw == "" ? lab : kw)); }
            using var s = new Sess(true); PutSetting(s, "pricing_specs_custom", System.Text.Json.JsonSerializer.Serialize(clean)); s.Commit(); _specCache = clean;
        }
        /// <summary>كل أنواع المواصفات: الثابتة (4) + المخصّصة اللي المستخدم أضافها.</summary>
        public static (string K, string Label)[] Specs => BuiltinSpecs.Concat(CustomSpecs().Select(c => (c.Key, c.Label))).ToArray();
        public static readonly (string K, string Label, string Def)[] Adds = { ("exp_add_dark", "أسود/كحلي", "0.50"), ("exp_add_red", "أحمر/موف", "0.85"), ("exp_add_laser", "ليزر", "0.20"), ("exp_second_diff", "الفرز الثاني أقل بـ", "0.20") };
        /// <summary>زيادة مخصّصة للتسعير: اسم + شرط على لون البلاطة ونوعها + قيمة ($ للمتر). فاضي = أي. تنطبق فوق الزيادات الثابتة.</summary>
        public sealed record CustomAdd(string Name, string Color, string Type, double Value);
        public static List<CustomAdd> CustomAdds() { try { var s = Setting("exp_custom_adds"); return string.IsNullOrWhiteSpace(s) ? new() : System.Text.Json.JsonSerializer.Deserialize<List<CustomAdd>>(s) ?? new(); } catch { return new(); } }
        public static void SaveCustomAdds(IEnumerable<CustomAdd> l) { using var s = new Sess(true); PutSetting(s, "exp_custom_adds", System.Text.Json.JsonSerializer.Serialize(l.ToList())); s.Commit(); }
        public sealed record Rule(string Sizes, string Spec, string Label, double First, double Second);
        static readonly Rule[] Seed = { new("60*30", "digital", "ديجيتال لامع + مط", 2.50, 2.30), new("60*20|60*14.5", "strips", "شرائح — ديجيتال لامع + فارمة + مط قطع ليزر", 2.90, 2.70), new("80*40", "digital", "ديجيتال لامع + مط", 2.70, 2.50), new("41.9*41.9", "heavy", "هيفي 12 مللي", 2.75, 2.55), new("50*50", "digital", "ديجيتال لامع + مط", 2.60, 2.40), new("60*60", "heavy", "هيفي 12 مللي", 2.80, 2.60), new("60*60", "laser", "ديجيتال قطع ليزر", 2.60, 2.40), new("120*60", "laser", "ديجيتال قطع ليزر", 3.65, 3.45) };
        static (double, double)? Dims(string z) { var n = Regex.Matches(z.Replace("،", "."), @"\d+(?:\.\d+)?").Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).Take(2).OrderBy(x => x).ToArray(); return n.Length == 2 ? (n[0], n[1]) : null; }
        static string SpecOf(Row it) { string t = $"{it.S("spec")} {it.S("name")}".ToLowerInvariant(); foreach (var cs in CustomSpecs()) if (cs.Keyword.Length > 0 && t.Contains(cs.Keyword.ToLowerInvariant())) return cs.Key; return t.Contains("ليزر") ? "laser" : t.Contains("شرائح") ? "strips" : t.Contains("h.d") || t.Contains("h.w") || t.Contains("هيفي") || t.Contains("heavy") ? "heavy" : "digital"; }
        public static List<Rule> Rules() { using var s = new Sess(); return s.All("SELECT sizes,spec,label,first,second FROM export_price_rules ORDER BY sort_order,id", r => new Rule(r.Str(0), r.Str(1), r.Str(2), r.Dbl(3), r.Dbl(4))); }
        public static void SeedRules() { using var s = new Sess(true); if (s.Num("SELECT COUNT(*) FROM export_price_rules") > 0) return; for (int i = 0; i < Seed.Length; i++) Rule_(s, Seed[i], i); foreach (var a in Adds) if (Pre(s, a.K, "") == "") PutSetting(s, a.K, a.Def); s.Commit(); }
        static void Rule_(Sess s, Rule r, int i) => s.Insert("export_price_rules", ("sizes", r.Sizes), ("spec", r.Spec), ("label", r.Label), ("first", r.First), ("second", r.Second), ("sort_order", i));
        public static Dictionary<string, double> AddsNow() => Adds.ToDictionary(a => a.K, a => double.TryParse(Setting(a.K, a.Def) is { Length: > 0 } v ? v : a.Def, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : double.Parse(a.Def, CultureInfo.InvariantCulture));
        public static void SaveRules(List<Rule> l, Dictionary<string, double> add, string user)
        {
            foreach (var r in l) { if (Dims(r.Sizes.Split('|')[0]) == null) throw new FinError($"المقاس «{r.Sizes}» مش مفهوم — اكتبه زي 60*30"); if (Specs.All(x => x.K != r.Spec)) throw new FinError("المواصفات لازم تكون من القايمة"); if (r.First is < 0 or >= 100 || r.Second is < 0 or >= 100) throw new FinError("السعر بالدولار للمتر مش منطقي"); }
            using var s = new Sess(true); s.Exec("DELETE FROM export_price_rules"); for (int i = 0; i < l.Count; i++) Rule_(s, l[i], i); foreach (var (k, v) in add) PutSetting(s, k, v.ToString("0.0###", CultureInfo.InvariantCulture)); s.Commit(); Audit("قائمة أسعار التصدير", $"{l.Count} سطر", "", user);
        }
        /// <summary>سعر المتر بالدولار من القائمة — 0 لو مفيش قاعدة.</summary>
        public static double UsdPrice(Row it, List<Rule>? rules = null, Dictionary<string, double>? sur = null, List<CustomAdd>? custom = null)
        {
            rules ??= Rules(); sur ??= AddsNow(); custom ??= CustomAdds(); var d = Dims(it.S("size")); string sp = SpecOf(it), so = Services.CanonSorting(it.S("sorting")); if (d == null || so is not ("أول" or "ثاني")) return 0; var c = rules.Where(r => r.Sizes.Split('|').Any(z => Dims(z) == d)).ToList(); var u = c.FirstOrDefault(r => r.Spec == sp); double ex = 0;
            if (u == null && sp == "laser") { u = c.FirstOrDefault(r => r.Spec == "digital"); if (u != null) ex += sur["exp_add_laser"]; } if (u == null && c.Count == 1) u = c[0]; if (u == null) return 0; double b = so == "أول" ? u.First : u.Second != 0 ? u.Second : u.First - sur["exp_second_diff"]; string col = it.S("color");
            if (new[] { "اسود", "أسود", "كحلي", "كحلى" }.Any(col.Contains)) ex += sur["exp_add_dark"]; else if (new[] { "احمر", "أحمر", "موف" }.Any(col.Contains)) ex += sur["exp_add_red"]; foreach (var ca in custom) { bool cm = ca.Color.Length == 0 || col.Contains(ca.Color); bool tm = ca.Type.Length == 0 || ($"{it.S("spec")} {it.S("name")}").Contains(ca.Type); if (cm && tm) ex += ca.Value; } return Math.Round(b + ex, 4, MidpointRounding.ToEven);
        }
        public static double ExportPrice(Row it) => it.D("price_usd") != 0 ? it.D("price_usd") : UsdPrice(it);
        public static (int Total, int Priced, List<Row> Missing) Coverage()
        {
            var ru = Rules(); var su = AddsNow(); var cu = CustomAdds(); var l = Items(true).Where(i => Services.CanonSorting(i.S("sorting")) is "أول" or "ثاني").ToList(); var no = l.Where(i => UsdPrice(i, ru, su, cu) == 0).ToList();
            return (l.Count, l.Count - no.Count, no.GroupBy(i => (Z: i.S("size") == "" ? "؟" : i.S("size"), P: i.S("spec") == "" ? "-" : i.S("spec"), S: i.S("sorting") == "" ? "-" : i.S("sorting"))).OrderByDescending(g => g.Count()).Take(60).Select(g => new Row { ["size"] = g.Key.Z, ["spec"] = g.Key.P, ["sorting"] = g.Key.S, ["n"] = (double)g.Count() }).ToList());
        }
        public static readonly string[] RuleHead = { "المقاس", "المواصفات", "الوصف", "أول ($)", "ثاني ($)" };
        static string SpecKey(string v) { string t = Norm(v); foreach (var (k, l) in Specs) if (t == Norm(k) || t == Norm(l) || t != "" && Norm(l).Contains(t)) return k; foreach (var cs in CustomSpecs()) if (cs.Keyword.Length > 0 && t != "" && (t.Contains(Norm(cs.Keyword)) || Norm(cs.Keyword).Contains(t))) return cs.Key; foreach (var (w, k) in new[] { ("ليزر", "laser"), ("هيفي", "heavy"), ("شرائح", "strips"), ("ديجيتال", "digital") }) if (t.Contains(Norm(w))) return k; return ""; }
        public static ImpResult ImportRules(string path, bool apply)
        {
            var o = new ImpResult(); var l = Rules(); string Key(Rule r) => string.Join(";", r.Sizes.Split('|').Select(z => Dims(z)?.ToString() ?? "").OrderBy(x => x)) + r.Spec;
            var existing = CustomSpecs().ToList(); var pending = new Dictionary<string, SpecType>(); var used = new HashSet<string>(BuiltinSpecs.Select(x => x.K).Concat(existing.Select(x => x.Key)));
            string SpecLabel(string k) { var f = Specs.FirstOrDefault(x => x.K == k); return f.Label ?? pending.Values.FirstOrDefault(p => p.Key == k)?.Label ?? k; }
            foreach (var r in ReadRows(path, RuleHead))
            {
                string z = r.T("المقاس").Replace("×", "*").Replace("x", "*").Replace("X", "*"); if (z == "") continue; if (Dims(z.Split('|')[0]) == null) { o.Errors.Add($"سطر {r.N}: المقاس «{z}» مش مفهوم"); continue; }
                string specText = r.T("المواصفات"); string sp = SpecKey(specText);
                if (sp == "") { string lbl = specText.Trim(); if (lbl == "") { o.Errors.Add($"سطر {r.N}: المواصفات فاضية"); continue; } string nk = Norm(lbl); if (!pending.TryGetValue(nk, out var st)) { int j = 0; while (!used.Add("c" + j)) j++; st = new SpecType("c" + j, lbl, lbl); pending[nk] = st; o.Preview.Add($"＋ نوع مواصفات جديد هيتعمل: {lbl}"); } sp = st.Key; }
                double a = r.F("أول ($)"), b = r.F("ثاني ($)"); if (a is <= 0 or >= 100 || b is < 0 or >= 100) { o.Errors.Add($"سطر {r.N}: السعر مش منطقي"); continue; }
                var n = new Rule(z, sp, r.T("الوصف") is { Length: > 0 } d ? d : SpecLabel(sp), a, b != 0 ? b : Math.Max(0, a - AddsNow()["exp_second_diff"])); int i = l.FindIndex(x => Key(x) == Key(n)); o.Preview.Add($"{(i >= 0 ? "✎ تحديث" : "＋ جديد")}: {z} — {SpecLabel(sp)} — أول $ {n.First:0.00} — ثاني $ {n.Second:0.00}"); if (i >= 0) { l[i] = n with { Sizes = l[i].Sizes }; o.Updated++; } else { l.Add(n); o.New++; }
            }
            if (apply && (o.New + o.Updated > 0 || pending.Count > 0)) { if (pending.Count > 0) SaveCustomSpecs(existing.Concat(pending.Values)); SaveRules(l, AddsNow(), Session.Name); } return o;
        }
    }
}

public static partial class Fin
{
    public static partial class Sa
    {
        /// <summary>إلغاء فاتورة: النهائية بترجّع المخزون، وفاتورة الإذن بترجّعه للمبيعات تطلّع واحدة جديدة.</summary>
        public static void CancelInvoice(long id, string reason, string user)
        {
            string st, eta; bool del; using (var s = new Sess()) { var o = s.All("SELECT status,eta_status,delivery_id FROM invoices WHERE id=@i", r => (r.Str(0), r.Str(1), !r.IsDBNull(2)), ("i", id))[0]; (st, eta, del) = o; }
            if (st == "ملغاة") throw new FinError("الفاتورة ملغاة بالفعل"); if (eta is "Valid" or "Submitted" or "في الانتظار") throw new FinError($"الفاتورة دي متبعتة لمصلحة الضرائب ({eta}).\nمينفعش تتلغي من هنا: اعمل لها مرتجع، أو ألغيها من بوابة المصلحة الأول."); if (st != "مسودة") { Rec.Remove("invoices", id, reason, user); return; }
            using var w = new Sess(true); w.Exec("UPDATE invoices SET status=@s,notes=@n WHERE id=@i", ("s", "ملغاة"), ("n", Cut((w.One("SELECT notes FROM invoices WHERE id=@i", ("i", id)) as string ?? "") + " — " + reason, 400)), ("i", id)); if (del) w.Exec("UPDATE deliveries SET status=@s,invoice_id=NULL WHERE invoice_id=@i", ("s", DIssued), ("i", id)); w.Commit(); Log("إلغاء فاتورة", "invoices", new[] { id }, user, $"السبب: {reason}");
        }
    }
}
