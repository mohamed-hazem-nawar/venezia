using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace VeneziaErp.Data;

public static partial class Fin
{
    /// <summary>إرسال من ملف Excel — نقل eta/builder.py و engine.py و gs1.py: نفس الملفات القديمة (شيت الفواتير + شيت البنود) والنتايج بتتكتب في نفس الملف.</summary>
    public static partial class Eta
    {
        public sealed class XInv
        {
            public int Row; public string Kind = "", Id = "", KeyH = "", Customer = "", Status = "", Uuid = "", Type = "I", Ref = "", Err = "", Src = ""; public decimal Total; public string[] Cols = Array.Empty<string>(); public O Doc = new(); public List<string> Probs = new(), Warns = new(); public List<(string Code, string Name)> Missing = new();
            public string TypeAr => Type switch { "C" => "إشعار خصم", "D" => "إشعار إضافة", _ => "فاتورة" }; public bool Sendable => Status is not ("Valid" or "Submitted") && Probs.Count == 0;
        }
        sealed class XR : Dictionary<string, object?> { public int N; public string S(string k) => Sv(this.GetValueOrDefault(k)); public decimal D(string k) => decimal.TryParse(S(k).Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0; }
        static string Sv(object? v) => v switch { null => "", DateTime t => t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), double d when d == Math.Floor(d) && Math.Abs(d) < 1e15 => ((long)d).ToString(CultureInfo.InvariantCulture), double d => d.ToString("R", CultureInfo.InvariantCulture), _ => Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim() };
        static (List<string> H, List<XR> R) Tbl(IXLWorksheet w)
        {
            int lr = w.LastRowUsed()?.RowNumber() ?? 0, lc = w.LastColumnUsed()?.ColumnNumber() ?? 0; object? V(int r, int c) { var x = w.Cell(r, c); var v = x.HasFormula ? x.CachedValue : x.Value; return v.IsBlank ? null : v.IsNumber ? v.GetNumber() : v.IsDateTime ? v.GetDateTime() : v.IsError ? null : v.ToString(CultureInfo.InvariantCulture); }
            if (lr == 0) return (new(), new()); var h = Enumerable.Range(1, lc).Select(c => Sv(V(1, c))).ToList(); var o = new List<XR>(); for (int r = 2; r <= lr; r++) { var x = new XR { N = r }; for (int c = 0; c < lc; c++) if (h[c] != "") x[h[c]] = V(r, c + 1); if (x.Values.Any(v => Sv(v) != "")) o.Add(x); } return (h.Where(x => x != "").ToList(), o);
        }
        // ---- أكواد GS1
        static string GNorm(string c) => Regex.Replace(Regex.Replace(c.Trim(), @"\.0+$", ""), @"[\s\-_/\\]", "").ToUpperInvariant(); static string Digits(string c) => string.Concat(c.Where(char.IsAsciiDigit)); static bool Check(string g) { if (g.Length is not (8 or 12 or 13 or 14)) return false; int t = 0; for (int i = 0; i < g.Length - 1; i++) t += (g[^(i + 2)] - '0') * (i % 2 == 0 ? 3 : 1); return (10 - t % 10) % 10 == g[^1] - '0'; }
        static (string Path, Dictionary<string, string> Sku, HashSet<string> All)? _pr;
        static (string Path, Dictionary<string, string> Sku, HashSet<string> All) Products(Acc s)
        {
            string p = s["products_path"]; if (!File.Exists(p)) p = ""; if (_pr is { } c && c.Path == p) return c; var sk = new Dictionary<string, string>(); var all = new HashSet<string>(); void Add(string b, string k) { if (b == "") return; all.Add(b); if (k != "") { sk[k] = b; sk.TryAdd(GNorm(k), b); } }
            if (p != "") { using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); using var wb = new XLWorkbook(fs); foreach (var r in Tbl(wb.Worksheet("Product")).R) Add(r.S("Barcode"), r.S("Sku Number")); } else { using var st = typeof(Eta).Assembly.GetManifestResourceStream("gs1_products.tsv")!; using var rd = new StreamReader(st, Encoding.UTF8); while (rd.ReadLine() is { } l) { var a = l.Split('\t'); Add(a[0], a.Length > 1 ? a[1] : ""); } }
            _pr = (p, sk, all); return _pr.Value;
        }
        static Dictionary<string, string> Overrides() => Ov().Select(x => (x.Key, V: Digits(x.Value?.ToString() ?? ""))).Where(x => x.V != "").ToDictionary(x => x.Key, x => x.V);

        static string DocType(string v) { string t = v.Trim().ToLowerInvariant(); if (t == "") return "I"; if (t is "c" or "credit" or "credit note" || t.Contains("خصم") || t.Contains("دائن")) return "C"; if (t is "d" or "debit" or "debit note" || t.Contains("اضافة") || t.Contains("إضافة") || t.Contains("اضافه") || t.Contains("مدين")) return "D"; return t is "i" or "invoice" || t.Contains("فاتورة") || t.Contains("فاتوره") ? "I" : "?"; }
        static string F2(decimal d) => Math.Round(d, 2, MidpointRounding.ToEven).ToString("0.00", CultureInfo.InvariantCulture); static uint Crc(byte[] b) { uint c = 0xFFFFFFFF; foreach (byte x in b) { c ^= x; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1; } return ~c; }

        /// <summary>load_invoices: بيقرا الملف ويجهّز كل مستند ومشاكله.</summary>
        public static List<XInv> LoadXls(string path, Acc s)
        {
            if (!path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) throw new FinError("احفظ الملف من الإكسيل بصيغة xlsx الأول (عشان النتايج بتتكتب جواه)"); XLWorkbook wb; try { using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); wb = new XLWorkbook(fs); } catch (Exception e) when (e is not IOException and not UnauthorizedAccessException) { throw new FinError("مش قادر أقرا الملف — لو عليه باسورد شيله الأول (" + e.Message + ")"); }
            using (wb)
            {
                if (wb.Worksheets.Count < 2) throw new FinError("الملف لازم يكون فيه شيتين: الفواتير والبنود"); var (H, sm) = Tbl(wb.Worksheet(1)); var (_, ln) = Tbl(wb.Worksheet(2)); var (_, sku, gt) = Products(s); var ov = Overrides(); bool ex = H.Contains("العملة") && H.Contains("كود الفاتورة"); string kh = ex ? "كود الفاتورة" : "رقم الفاتورة"; foreach (var need in new[] { kh, "تاريخ الإصدار" }) if (!H.Contains(need)) throw new FinError($"العمود '{need}' مش موجود في الشيت الأول");
                string sf = s.Prod ? "فعلي" : "تجريبي"; string[] cols = s.Prod && !H.Contains("حالة الفعلي") && H.Contains("حالة الضرائب") ? new[] { "حالة الضرائب", "كود الضرائب (UUID)", "رقم الإرسال (Submission ID)", "أخطاء / ملاحظات الرد" } : new[] { $"حالة ال{sf}", $"UUID {sf}", $"Submission ID {sf}", "ملاحظات الرد" };
                var by = ln.GroupBy(l => l.S(kh)).ToDictionary(g => g.Key, g => g.ToList()); int dp = s.Decimals; decimal R(decimal x) => Math.Round(x, dp, MidpointRounding.AwayFromZero); string unit = Nz(s["unit_type"], "MTK"); var o = new List<XInv>();
                foreach (var h in sm)
                {
                    string key = h.S(kh); if (key == "") continue; var L = by.GetValueOrDefault(key) ?? new(); string st = h.S(cols[0]); var v = new XInv { Row = h.N, Kind = ex ? "export" : "local", Id = key, KeyH = kh, Cols = cols, Src = path, Status = st is "-" or "لم ترسل" ? "" : st, Uuid = h.S(cols[1]), Customer = h.S(ex ? "اسم العميل الخارجي" : "اسم العميل") }; var P = v.Probs; var items = new List<object>(); decimal ts = 0, tt = 0;
                    string G(XR l, string code, string col) { string g = Digits(l.S(col)); if (g != "" && (gt.Count == 0 || gt.Contains(g))) return g; string? a = ov.GetValueOrDefault(code) ?? sku.GetValueOrDefault(code) ?? sku.GetValueOrDefault(GNorm(code)); if (a != null) return a; if (g != "" && Check(g)) { v.Warns.Add($"GS1 {g} للصنف {code} مش في ملف المنتجات (المصلحة هي اللي هتحكم عليه)"); return g; } P.Add($"GS1 غير موجود للصنف {code}"); if (!v.Missing.Any(m => m.Code == code)) v.Missing.Add((code, Nz(l.S("بيان الصنف"), l.S("اسم وتوصيف الصنف")))); return g; }
                    O Item(string desc, string gs, decimal qty, string code, decimal sales, decimal total, O unitv, decimal tax, int rate) => new O().Add("description", desc).Add("itemType", "GS1").Add("itemCode", gs).Add("unitType", unit).Add("quantity", R5(qty)).Add("internalCode", code).Add("salesTotal", sales).Add("total", total).Add("valueDifference", 0).Add("totalTaxableFees", 0).Add("netTotal", sales).Add("itemsDiscount", 0).Add("unitValue", unitv).Add("taxableItems", new List<object> { new O().Add("taxType", "T1").Add("amount", tax).Add("subType", rate != 0 ? "V009" : "V001").Add("rate", rate) });
                    string dt = h.S("تاريخ الإصدار"); dt = (dt.Length > 10 ? dt[..10] : dt) + "T00:00:00Z"; O Doc(O rec) => new O().Add("issuer", Issuer(s)).Add("receiver", rec).Add("documentType", "I").Add("documentTypeVersion", "1.0").Add("dateTimeIssued", dt).Add("taxpayerActivityCode", s["activity_code"]).Add("internalID", key); string de = h.S("إذن التسليم");
                    if (!ex)
                    {
                        if (h.S("الدولة") is not ("" or "EG")) P.Add("الدولة مش مصر — استخدم ملف التصدير"); foreach (var l in L) { string code = l.S("كود الصنف الداخلي"); decimal q = l.D("الكمية بالمتر (Qty)"), pr = l.D("سعر الوحدة (ج.م)"), sl = R(q * pr), tx = R(sl * 14 / 100); ts += sl; tt += tx; items.Add(Item($"{l.S("بيان الصنف")} {l.S("الفرز")}".Trim(), G(l, code, "كود GS1 الدولي"), q, code, sl, R(sl + tx), new O().Add("currencySold", "EGP").Add("amountEGP", R(pr)), tx, 14)); }
                        if (items.Count == 0) P.Add("مفيش بنود"); v.Total = ts + tt; decimal ft = h.D("الصافي شامل الضريبة (ج.م)"); if (items.Count > 0 && Math.Abs(v.Total - ft) > .05m) P.Add($"فرق في الإجمالي: محسوب {F2(v.Total)} / الملف {F2(ft)}"); string tid = h.S("الرقم الضريبي");
                        v.Doc = Doc(new O().Add("address", new O().Add("country", "EG").Add("governate", Nz(h.S("المحافظة"), s["def_governate"])).Add("regionCity", s["def_city"]).Add("street", Nz(h.S("العنوان"), s["def_street"])).Add("buildingNumber", "1")).Add("type", tid.Length == 14 ? "P" : "B").Add("id", tid).Add("name", v.Customer)); if (de != "") v.Doc.Add("purchaseOrderReference", de);
                        v.Doc.Add("invoiceLines", items).Add("totalDiscountAmount", 0).Add("totalSalesAmount", ts).Add("netAmount", ts).Add("taxTotals", new List<object> { new O().Add("taxType", "T1").Add("amount", tt) }).Add("totalAmount", v.Total).Add("extraDiscountAmount", 0).Add("totalItemsDiscountAmount", 0);
                    }
                    else
                    {
                        string cur = Nz(h.S("العملة"), "USD"); decimal fh = h.D("سعر الصرف"); foreach (var l in L) { string code = l.S("كود الصنف"); decimal q = l.D("الكمية (م²)"), fx = l.D("سعر الصرف"), sold = l.D("سعر الوحدة بالعملة"); if (fx == 0) fx = fh; decimal pr = R(sold * fx); if (fx == 0) P.Add($"سعر الصرف ناقص للصنف {code}"); decimal sl = R(q * pr); ts += sl; decimal fn = l.D("إجمالي البند (ج.م)"); if (fn != 0 && Math.Abs(fn - sl) > 1) v.Warns.Add($"{code}: إجمالي الملف {l.S("إجمالي البند (ج.م)").Replace(",", "")} / المحسوب {F2(sl)}"); items.Add(Item(Sp(l.S("اسم وتوصيف الصنف"), l.S("المقاس"), l.S("الفرز"), l.S("اللون")), G(l, code, "كود GS1 / EGS الدولي"), q, code, sl, sl, new O().Add("currencySold", cur).Add("amountEGP", pr).Add("amountSold", R5(sold)).Add("currencyExchangeRate", R5(fx)), 0, 0)); }
                        if (items.Count == 0) P.Add("مفيش بنود"); decimal xt = h.D("الخصم (ج.م)"), ft = h.D("الإجمالي بالجنيه المصري"); v.Total = ts - xt; if (items.Count > 0 && Math.Abs(v.Total - ft) > 1) v.Warns.Add($"إجمالي الملف {F2(ft)} / المحسوب {F2(v.Total)} (راجع أسعار الصرف والكميات)"); string cc = h.S("كود الدولة"), pl = Nz(h.S("الدولة/المدينة"), cc), rid = Nz(h.S("كود العميل الخارجي"), h.S("رقم العميل الخارجي"), h.S("كود العميل"));
                        if (rid == "") { rid = "EX-" + (100000 + Crc(Encoding.UTF8.GetBytes(v.Customer.Trim().ToLowerInvariant())) % 900000); v.Warns.Add($"كود العميل الأجنبي اتولّد تلقائي ({rid}). لو عايز كود معين اكتبه في عمود «كود العميل الخارجي»"); }
                        v.Doc = Doc(new O().Add("address", new O().Add("country", cc).Add("governate", pl).Add("regionCity", pl).Add("street", Nz(h.S("العنوان"), pl)).Add("buildingNumber", "1")).Add("type", "F").Add("id", rid).Add("name", v.Customer)).Add("invoiceLines", items).Add("totalDiscountAmount", 0).Add("totalSalesAmount", ts).Add("netAmount", ts).Add("taxTotals", new List<object> { new O().Add("taxType", "T1").Add("amount", 0) }).Add("totalAmount", v.Total).Add("extraDiscountAmount", xt).Add("totalItemsDiscountAmount", 0); if (de != "") v.Doc.Add("purchaseOrderReference", de);
                    }
                    string ty = DocType(h.S("نوع المستند")); if (ty == "?") { P.Add($"نوع المستند «{h.S("نوع المستند")}» مش مفهوم (اكتب: فاتورة / إشعار خصم / إشعار إضافة)"); ty = "I"; } v.Type = ty; v.Ref = h.S("الفاتورة الأصلية"); v.Doc["documentType"] = ty; string er = h.S(cols[3]); if (v.Status is not ("Valid" or "") || er is not ("" or "-")) v.Err = er; o.Add(v);
                }
                var idx = new Dictionary<string, XInv>(); foreach (var i in o) idx[i.Id] = i; foreach (var i in o.Where(x => x.Type != "I")) { string r = i.Ref.Trim(); if (r == "") i.Probs.Add($"{i.TypeAr}: اكتب الفاتورة الأصلية في عمود «الفاتورة الأصلية»"); else if (r == i.Id) i.Probs.Add("الإشعار مشاور على نفسه"); else if (idx.TryGetValue(r, out var q)) { if (q.Type != "I") i.Probs.Add($"الفاتورة الأصلية {r} نفسها إشعار — لازم تكون فاتورة"); else if (q.Uuid != "") i.Doc["references"] = new List<object> { q.Uuid }; } else if (IsUuid(r)) i.Doc["references"] = new List<object> { r }; } return o;
            }
        }
        static bool IsUuid(string r) => r.Length == 26 && r.All(char.IsLetterOrDigit) && r.ToUpperInvariant() == r;

        /// <summary>engine.send: واحدة واحدة عشان التقدم يبان وتقدر تقف. دايمًا بتاريخ ووقت الإرسال زي البرنامج القديم.</summary>
        public static List<Rs_> SendXls(Acc s, List<XInv> invs, string pin, Action<int, string> step, Action<string> log, Func<bool> stop, Func<Acc, string, ISigner>? open = null)
        {
            CheckEnv(s); var res = new List<Rs_>(); using var sg = (open ?? OpenToken)(s, pin); using var api = new Api(s); var known = s.Prod ? api.Recent() : new(); Dictionary<string, (string Uuid, string Status, string At)>? old = null; string v = s["sig_profile"] == "G" ? "G" : "F", alt = v == "G" ? "F" : "G"; int k = 0;
            foreach (var i in invs)
            {
                if (stop()) break; step(++k, i.Id); Rs_ r; try
                {
                    if (i.Probs.Count > 0) r = new() { Id = i.Id, Status = "Error", Err = string.Join(" | ", i.Probs) };
                    else
                    {
                        if (i.Type != "I" && i.Doc["references"] == null) { old ??= api.Recent(5); string rf = i.Ref.Trim(); if (old.TryGetValue(rf, out var q) && q.Uuid != "" && q.Status == "Valid") i.Doc["references"] = new List<object> { q.Uuid }; else { res.Add(new() { Id = i.Id, Status = "Error", Err = $"الفاتورة الأصلية {rf}: " + (q.Uuid == null ? "مش لاقيها في آخر 500 مستند عند المصلحة — اكتب الـ UUID بتاعها في عمود «الفاتورة الأصلية»" : $"حالتها {q.Status} (لازم Valid)") }); continue; } }
                        if (known.TryGetValue(i.Id, out var d) && d.Status is "Valid" or "Submitted") { log($"{i.Id}: موجودة عند المصلحة بحالة {d.Status} — متبعتتش تاني"); res.Add(new() { Id = i.Id, Status = d.Status, Uuid = d.Uuid, Err = "موجودة عند المصلحة بالفعل" }); continue; }
                        var doc = Prep(i.Doc, true); r = api.Submit(new() { Sign(doc, sg, v) }).FirstOrDefault() ?? new() { Id = i.Id, Status = "Error", Err = "المصلحة مارجّعتش رد" }; if (r.Status == "Rejected" && SigErr(r.Err) && s.Fallback) { log($"{i.Id}: المصلحة رفضت التوقيع — بجرّب الشكل {alt}"); r = api.Submit(new() { Sign(doc, sg, alt) }).FirstOrDefault() ?? r; }
                    }
                }
                catch (Exception e) { log($"⚠ وقف عند {i.Id}: {e.Message}"); break; }     // النت قطع: اللي اتبعت محفوظ والباقي يتبعت بعدين
                r.Err = ArErr(r.Err); res.Add(r); log($"{r.Id}: {r.Status} {r.Err}".Trim());
            }
            return res;
        }
        public static List<Rs_> RefreshXls(Acc s, List<XInv> invs, Action<string> log)
        { var need = invs.Where(i => i.Status != "Valid" && (i.Uuid != "" || i.Status == "Submitted")).ToList(); var res = new List<Rs_>(); if (need.Count == 0) { log("مفيش فواتير محتاجة تحديث"); return res; } using var api = new Api(s); var kn = need.Any(i => i.Uuid == "") ? api.Recent() : new(); foreach (var i in need) { string u = i.Uuid != "" ? i.Uuid : kn.TryGetValue(i.Id, out var q) ? q.Uuid : ""; if (u == "") { log($"{i.Id}: مش لاقيها عند المصلحة"); continue; } var (st, e) = api.Status(u); if (st == "Error") { log($"{i.Id}: تعذّر الاستعلام — {e}"); continue; } e = ArErr(e); log($"{i.Id}: {st} {e}".Trim()); res.Add(new() { Id = i.Id, Status = st, Uuid = u, Err = e }); } return res; }
        public static int PdfXls(Acc s, List<XInv> invs, string dir, Action<string> log)
        { int n = 0; using var api = new Api(s); var kn = api.Recent(); foreach (var i in invs.Where(x => x.Status == "Valid")) { kn.TryGetValue(i.Id, out var q); string u = Nz(i.Uuid, q.Uuid ?? ""); if (u == "") { log($"{i.Id}: مش لاقيها عند المصلحة"); continue; } var (b, e) = api.Pdf(u); if (b == null) { log($"{i.Id}: فشل — {e}"); continue; } var day = DateTime.TryParse(q.At, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t) ? TimeZoneInfo.ConvertTimeFromUtc(t, Cairo()) : DateTime.Now; string f = Path.Combine(dir, $"{day:dd-MM} فواتير الكترونية"); Directory.CreateDirectory(f); string nm = Regex.Replace(i.Customer == "" ? i.Id : $"{i.Id} - {i.Customer}", @"[^\w.\- ]", "_").Trim(); File.WriteAllBytes(Path.Combine(f, (nm.Length > 150 ? nm[..150] : nm) + ".pdf"), b); n++; log($"{i.Id}: اتنزّلت"); } return n; }
        static TimeZoneInfo Cairo() { foreach (var n in new[] { "Egypt Standard Time", "Africa/Cairo" }) try { return TimeZoneInfo.FindSystemTimeZoneById(n); } catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { } return TimeZoneInfo.Local; }

        static void Backup(string path) { string b = Path.ChangeExtension(path, null) + ".backup" + Path.GetExtension(path); if (!File.Exists(b)) File.Copy(path, b); }
        static void SaveWb(XLWorkbook wb, string path) { try { wb.SaveAs(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new FinError("مش قادر أكتب في الملف — اقفله من الإكسيل وجرّب تاني"); } }
        /// <summary>write_back: النتايج في نفس الملف (بعد نسخة احتياطية جنبه أول مرة).</summary>
        public static void WriteBack(string path, List<XInv> invs, List<Rs_> res)
        {
            var by = invs.Where(i => i.Src == path).GroupBy(i => i.Id).ToDictionary(g => g.Key, g => g.Last()); var l = res.Where(r => by.ContainsKey(r.Id)).ToList(); if (l.Count == 0) return; Backup(path); using var wb = new XLWorkbook(path); var ws = wb.Worksheet(1); var hd = new Dictionary<string, int>(); int lc = ws.LastColumnUsed()!.ColumnNumber(); for (int c = 1; c <= lc; c++) if (Sv(ws.Cell(1, c).Value.IsBlank ? null : ws.Cell(1, c).Value.ToString(CultureInfo.InvariantCulture)) is { Length: > 0 } t) hd[t] = c;
            foreach (var r in l) { var i = by[r.Id]; foreach (var h in i.Cols) if (!hd.ContainsKey(h)) { hd[h] = ++lc; ws.Cell(1, lc).Value = h; } void P(int k, string v) => ws.Cell(i.Row, hd[i.Cols[k]]).Value = v; P(0, r.Status); if (r.Uuid != "") P(1, r.Uuid); if (r.Sub != "") P(2, r.Sub); P(3, r.Err); } SaveWb(wb, path);
        }
        /// <summary>سجل الإرسال الموحّد (record_eta_sent) — إعادة الإرسال ماتتعدّش مرتين.</summary>
        /// sent = إرسال جديد (بيتسجّل يومه وساعته ومين)، وتحديث الحالة بعدين مايغيرش يوم الإرسال.
        public static void Record(IEnumerable<(XInv I, Rs_ R)> l, Acc a, string user, bool sent)
        {
            static string C(string v) => v.Length > 190 ? v[..190] : v; using var s = new Sess(true); var now = DateTime.Now; foreach (var (i, r) in l)
            {
                var up = new List<(string, object?)> { ("st", r.Status), ("er", C(r.Err)), ("k", i.Kind), ("t", (double)i.Total), ("n", i.Id), ("e", a.Env), ("c", C(i.Customer)), ("u", r.Uuid != "" ? r.Uuid : i.Uuid) }; string q = "UPDATE eta_send_log SET status=@st,err=@er,kind=@k,total=@t,customer=@c,uuid=@u"; if (sent) { q += ",sent_at=@a,day=@d,source=@so,file_name=@f,by_user=@b,company=@co"; up.AddRange(new (string, object?)[] { ("a", now), ("d", DateOnly.FromDateTime(now)), ("so", "excel"), ("f", C(Path.GetFileName(i.Src))), ("b", user), ("co", C(a.Name)) }); }
                if (s.Exec(q + " WHERE number=@n AND env=@e", up.ToArray()) == 0) s.Insert("eta_send_log", ("number", i.Id), ("kind", i.Kind), ("env", a.Env), ("status", r.Status), ("total", (double)i.Total), ("source", "excel"), ("sent_at", now), ("day", DateOnly.FromDateTime(now)), ("customer", C(i.Customer)), ("uuid", r.Uuid != "" ? r.Uuid : i.Uuid), ("file_name", C(Path.GetFileName(i.Src))), ("by_user", user), ("err", C(r.Err)), ("company", C(a.Name)));
            } s.Commit();
        }
        /// <summary>سجل اللي اتبعت بتاريخ الإرسال: من ملف Excel ومن البرنامج.</summary>
        public static List<Row> SentLog(DateOnly? d1, DateOnly? d2, string env, string kind, string q)
        {
            using var s = new Sess(); var l = Rs(s, "id:i number kind env status total:n source at:t day:d customer uuid file by err company icust iuuid", "SELECT g.id,g.number,g.kind,g.env,g.status,g.total,g.source,g.sent_at,g.day,g.customer,g.uuid,g.file_name,g.by_user,g.err,g.company,(SELECT MAX(c.name) FROM invoices i JOIN customers c ON c.id=i.customer_id WHERE i.number=g.number AND g.source='app'),(SELECT MAX(i.eta_uuid) FROM invoices i WHERE i.number=g.number AND g.source='app') FROM eta_send_log g WHERE g.env=@e" + (d1 != null ? " AND g.day>=@a" : "") + (d2 != null ? " AND g.day<=@b" : "") + (kind != "" ? " AND g.kind=@k" : "") + " ORDER BY g.sent_at DESC,g.id DESC", ("e", env), ("a", d1), ("b", d2), ("k", kind));
            foreach (var r in l) { if (r.S("customer") == "") r["customer"] = r.S("icust"); if (r.S("uuid") == "") r["uuid"] = r.S("iuuid"); } return l.Where(r => q == "" || (r.S("number") + " " + r.S("customer") + " " + r.S("uuid") + " " + r.S("file")).Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        /// <summary>حفظ GS1: على الجهاز (بيتفتكر) + دليل الأصناف + شيت البنود في الملفات لو طلبت.</summary>
        public static int SaveGs1Xls(Dictionary<string, string> m, IEnumerable<string> files)
        {
            var g = m.Where(x => x.Value.Trim() != "").ToDictionary(x => x.Key, x => Digits(x.Value)); foreach (var (c, v) in g) if (!Check(v)) throw new FinError($"كود GS1 «{m[c]}» للصنف {c} رقم التحقق بتاعه غلط"); if (g.Count == 0) return 0; var o = Ov(); foreach (var (c, v) in g) o[c] = v; File.WriteAllText(OvFile, o.ToJsonString(JO)); using (var s = new Sess(true)) { foreach (var (c, v) in g) s.Exec("UPDATE items SET gs1=@g WHERE code=@c", ("g", v), ("c", c)); s.Commit(); } int n = 0;
            foreach (var p in files.Distinct()) { using var wb = new XLWorkbook(p); var ws = wb.Worksheet(2); int lc = ws.LastColumnUsed()?.ColumnNumber() ?? 0, lr = ws.LastRowUsed()?.RowNumber() ?? 0; int Col(params string[] h) => Enumerable.Range(1, lc).FirstOrDefault(c => h.Contains(ws.Cell(1, c).GetString().Trim())); int cc = Col("كود الصنف الداخلي", "كود الصنف"), gc = Col("كود GS1 الدولي", "كود GS1 / EGS الدولي"); if (cc == 0 || gc == 0) throw new FinError("مش لاقي عمود كود الصنف أو GS1 في شيت البنود"); Backup(p); int b = n; for (int r = 2; r <= lr; r++) if (g.TryGetValue(ws.Cell(r, cc).GetString().Trim(), out var v)) { ws.Cell(r, gc).Style.NumberFormat.Format = "@"; ws.Cell(r, gc).Value = v; n++; } if (n > b) SaveWb(wb, p); } return n;
        }
    }
}
