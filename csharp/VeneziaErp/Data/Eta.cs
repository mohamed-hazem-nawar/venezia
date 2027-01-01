using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Net.Pkcs11Interop.Common;
using Net.Pkcs11Interop.HighLevelAPI;

namespace VeneziaErp.Data;

public static partial class Fin
{
    /// <summary>
    /// الفاتورة الإلكترونية — نقل eta_legacy/eta + eta_bridge + signer_agent: نفس ملف الحسابات (%APPDATA%\EtaInvoicing) ونفس شكل المستند والتوقيع ونفس طابور «في الانتظار»،
    /// فوسيط البايثون ووسيط السي شارب يقدروا يشتغلوا مع بعض من غير ما فاتورة تتبعت مرتين.
    /// </summary>
    public static partial class Eta
    {
        public const string Queued = "في الانتظار", Working = "جاري الإرسال", SReal = " — فعلي", STest = " — تجريبي", TestRin = "244536392"; static readonly string[] Locked = { "Valid", "Submitted", Queued, Working };
        public sealed class PinError : FinError { public PinError(string m) : base(m) { } }

        // ================================================================== الحسابات (settings.py)
        static string Home => Environment.GetEnvironmentVariable("APPDATA") is { Length: > 0 } a ? a : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        public static string Dir { get { string p = Path.Combine(Home, "EtaInvoicing"); Directory.CreateDirectory(p); return p; } }
        static string Store => Path.Combine(Dir, "profiles_py.json"); static readonly JsonSerializerOptions JO = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        public sealed class Acc
        {
            public readonly string Name; public readonly JsonObject J; public Acc(string name, JsonObject j) { Name = name; J = j; foreach (var (k, v) in Def) if (!J.ContainsKey(k) || J[k] == null) J[k] = v switch { string t => JsonValue.Create(t), bool b => JsonValue.Create(b), _ => JsonValue.Create((int)v) }; }
            static readonly (string, object)[] Def = { ("env", "preprod"), ("client_id", ""), ("secret_enc", ""), ("pin_enc", ""), ("products_path", ""), ("pdf_dir", ""), ("last_xlsx", ""), ("pkcs11_dll", ""), ("cert_thumbprint", ""), ("date_mode", "today"), ("sig_profile", "F"), ("sig_fallback", true), ("unit_type", "MTK"), ("decimals", 5), ("issuer_rin", "200315234"), ("issuer_name", "شركة سيراميكا فينيسيا"), ("activity_code", "2393"), ("issuer_governate", "Giza"), ("issuer_city", "6 October"), ("issuer_street", "قطعة 69 المنطقة الصناعية 4"), ("issuer_building", "1"), ("def_governate", "Giza"), ("def_city", "6 October"), ("def_street", "Industrial Zone") };
            public string this[string k] { get => J[k] is not JsonValue v ? "" : v.TryGetValue<string>(out var t) ? t : v.ToJsonString(); set => J[k] = value; } public int Decimals { get => int.TryParse(this["decimals"], out int d) ? d : 5; set => J["decimals"] = value; } public bool Fallback => J["sig_fallback"]?.GetValueKind() != JsonValueKind.False;
            public string Env => this["env"]; public bool Prod => Env == "prod"; public string Secret { get => DbConfig.Unprotect(this["secret_enc"]); set => this["secret_enc"] = value == "" ? "" : DbConfig.Protect(value); } public string Pin { get => DbConfig.Unprotect(this["pin_enc"]); set => this["pin_enc"] = value == "" ? "" : DbConfig.Protect(value); }
            public bool HasKeys => this["client_id"] != "" && this["secret_enc"] != ""; public bool Ready => HasKeys && this["issuer_rin"] != "" && this["activity_code"] != "";
            public string IdUrl => TestUrl ?? (Prod ? "https://id.eta.gov.eg" : "https://id.preprod.eta.gov.eg"); public string ApiUrl => TestUrl ?? (Prod ? "https://api.invoicing.eta.gov.eg" : "https://api.preprod.invoicing.eta.gov.eg");
        }
        /// <summary>للاختبار بس (سيرفر وهمي على الجهاز نفسه) — مابيتقراش من أي ملف أو إعداد.</summary>
        internal static string? TestUrl;
        static readonly string[] Blank = { "issuer_rin", "issuer_name", "activity_code", "issuer_governate", "issuer_city", "issuer_street", "issuer_building" };
        static Acc Mk(string name, string env, bool blank) { var a = new Acc(name, new JsonObject { ["env"] = env }); if (blank) foreach (var k in Blank) a[k] = ""; return a; }
        static readonly Dictionary<string, string> Old = new() { ["حساب التجريبي"] = "فاروق مصطفى محمد" + STest, ["سيراميكا فينيسيا (فعلي)"] = "سيراميكا فينيسيا" + SReal };
        static (string Active, Dictionary<string, Acc> P) Load()
        {
            var d = new Dictionary<string, Acc>(); string act = ""; const string cv = "سيراميكا فينيسيا", fm = "فاروق مصطفى محمد";
            if (File.Exists(Store))
            {
                JsonNode? j; try { j = JsonNode.Parse(File.ReadAllText(Store, Encoding.UTF8)); } catch (JsonException) { throw new FinError("ملف حسابات الضرائب على الجهاز ده بايظ (profiles_py.json) — استورد ملف الحسابات تاني بعد ما تمسحه."); }
                foreach (var (n, v) in j!["profiles"]!.AsObject()) { string k = Old.GetValueOrDefault(n, n); if (!d.ContainsKey(k)) d[k] = new(k, (JsonObject)v!.DeepClone()); } act = j["active"]?.ToString() ?? ""; act = Old.GetValueOrDefault(act, act);
            }
            void Df(string n, Func<Acc> f) { if (!d.ContainsKey(n)) d[n] = f(); } Df(cv + SReal, () => Mk(cv + SReal, "prod", false)); Df(cv + STest, () => Mk(cv + STest, "preprod", false)); Df(fm + SReal, () => Mk(fm + SReal, "prod", true));
            Df(fm + STest, () => { var a = Mk(fm + STest, "preprod", true); a["issuer_rin"] = TestRin; a["issuer_name"] = fm; a["activity_code"] = "5510"; a["issuer_governate"] = "Cairo"; a["issuer_city"] = "Azbakeya"; a["issuer_street"] = "9 ش عمادالدين الاريكيه"; a["issuer_building"] = "9"; a["client_id"] = "9cea815f-ce62-4285-9296-063c2f92856f"; return a; }); return (d.ContainsKey(act) ? act : fm + STest, d);
        }
        static void Write(string active, Dictionary<string, Acc> p) { var o = new JsonObject(); foreach (var (n, a) in p) { var c = (JsonObject)a.J.DeepClone(); c.Remove("name"); o[n] = c; } string t = Store + ".tmp"; File.WriteAllText(t, new JsonObject { ["active"] = active, ["profiles"] = o }.ToJsonString(JO), new UTF8Encoding(false)); File.Move(t, Store, true); }
        public static List<Acc> Accounts() => Load().P.Values.ToList(); public static Acc Get(string name) => Load().P.GetValueOrDefault(name) ?? throw new FinError($"الحساب «{name}» مش موجود"); public static void Save(Acc a) { var (_, p) = Load(); p[a.Name] = a; Write(a.Name, p); }
        static string Base(string n) => n.EndsWith(SReal) ? n[..^SReal.Length] : n.EndsWith(STest) ? n[..^STest.Length] : n; public static List<string> Companies() => Load().P.Keys.Select(Base).Distinct().ToList();
        public static Acc Profile(string company, string env)
        {
            var (_, p) = Load(); string n = company + (env == "prod" ? SReal : STest); if (p.TryGetValue(n, out var a)) return a; if (!p.TryGetValue(company + (env == "prod" ? STest : SReal), out var o)) throw new FinError($"الشركة «{company}» مالهاش حساب على الجهاز ده — ضيفها من «حسابات الضرائب»");
            a = new(n, (JsonObject)o.J.DeepClone()); a["env"] = env; a["client_id"] = a["secret_enc"] = a["pin_enc"] = ""; Save(a); return a;
        }
        public static string NewCompany(string name) { name = name.Trim(); if (name == "") throw new FinError("اكتب اسم الشركة"); var (_, p) = Load(); if (p.ContainsKey(name + SReal)) throw new FinError("الشركة دي موجودة"); foreach (var (s, e) in new[] { (SReal, "prod"), (STest, "preprod") }) { var a = Mk(name + s, e, true); a["issuer_name"] = name; p[a.Name] = a; } Write(name + STest, p); return name + STest; }
        public static void Delete(string name) { var (a, p) = Load(); if (p.Count <= 1) throw new FinError("لازم يفضل حساب واحد على الأقل"); p.Remove(name); Write(a == name ? p.Keys.First() : a, p); }

        // ---- ملف الحسابات المشفّر .etacfg (cfgio.py — نفس الصيغة بالظبط: AES-256-GCM + PBKDF2)
        const string Magic = "ETACFG1"; static byte[] Key(string pw, byte[] salt, int it) => Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pw), salt, it, HashAlgorithmName.SHA256, 32); static string OvFile => Path.Combine(Dir, "gs1_overrides.json");
        static JsonObject Ov() { try { return (JsonObject)JsonNode.Parse(File.ReadAllText(OvFile))!; } catch { return new(); } }
        public static int Export(string path, string pw)
        {
            if (pw.Length < 6) throw new FinError("الباسورد لازم يكون 6 حروف على الأقل"); var (act, p) = Load(); var pr = new JsonObject(); foreach (var (n, a) in p) { var c = (JsonObject)a.J.DeepClone(); foreach (var k in new[] { "secret_enc", "pin_enc", "name" }) c.Remove(k); c["secret"] = a.Secret; c["pin"] = a.Pin; pr[n] = c; }
            byte[] raw = Encoding.UTF8.GetBytes(new JsonObject { ["active"] = act, ["gs1"] = Ov(), ["profiles"] = pr, ["users"] = new JsonObject() }.ToJsonString(JO)), salt = RandomNumberGenerator.GetBytes(16), nonce = RandomNumberGenerator.GetBytes(12), ct = new byte[raw.Length], tag = new byte[16]; using (var g = new AesGcm(Key(pw, salt, 600_000), 16)) g.Encrypt(nonce, raw, ct, tag, Encoding.ASCII.GetBytes(Magic));
            File.WriteAllText(path, new JsonObject { ["format"] = Magic, ["iter"] = 600_000, ["salt"] = Convert.ToBase64String(salt), ["nonce"] = Convert.ToBase64String(nonce), ["data"] = Convert.ToBase64String(ct.Concat(tag).ToArray()) }.ToJsonString()); return p.Count;
        }
        public static int Import(string path, string pw)
        {
            JsonNode j; byte[] D(string k) => Convert.FromBase64String(j[k]!.ToString()); byte[] salt, nonce, all; try { j = JsonNode.Parse(File.ReadAllText(path))!; if (j["format"]?.ToString() != Magic) throw new FormatException(); salt = D("salt"); nonce = D("nonce"); all = D("data"); if (all.Length < 16) throw new FormatException(); } catch (Exception e) when (e is not IOException) { throw new FinError("ده مش ملف إعدادات صالح"); }
            var raw = new byte[all.Length - 16]; try { using var g = new AesGcm(Key(pw, salt, 600_000), 16); g.Decrypt(nonce, all.AsSpan(0, raw.Length), all.AsSpan(raw.Length), raw, Encoding.ASCII.GetBytes(Magic)); } catch (CryptographicException) { throw new FinError("الباسورد غلط أو الملف اتعدّل"); }
            var data = JsonNode.Parse(raw)!; var (act, p) = Load(); var pr = data["profiles"]!.AsObject();
            foreach (var (n, v) in pr) { var o = (JsonObject)v!.DeepClone(); string sec = o["secret"]?.ToString() ?? "", pin = o["pin"]?.ToString() ?? ""; o.Remove("secret"); o.Remove("pin"); if (!p.TryGetValue(n, out var a)) p[n] = a = new(n, o); else foreach (var (k, x) in o.ToList()) if (x != null && x.ToString() != "") a.J[k] = x.DeepClone(); if (sec != "") a.Secret = sec; if (pin != "") a.Pin = pin; }
            string na = data["active"]?.ToString() ?? ""; Write(p.ContainsKey(na) ? na : act, p); if (data["gs1"] is JsonObject { Count: > 0 } gs) { var o = Ov(); foreach (var (c, g) in gs) o[c] = g?.ToString() ?? ""; File.WriteAllText(OvFile, o.ToJsonString(JO)); } return pr.Count;
        }

        // ================================================================== المستند (eta_bridge.build_doc + canon.py)
        /// <summary>قاموس مرتّب: ترتيب الحقول بيدخل في التوقيع.</summary>
        public sealed class O : List<(string K, object V)> { public O Add(string k, object v) { Add((k, v)); return this; } public object? this[string k] { get => this.FirstOrDefault(x => x.K == k).V; set { int i = FindIndex(x => x.K == k); if (i >= 0) this[i] = (k, value!); else Add((k, value!)); } } public O Copy() { var o = new O(); o.AddRange(this); return o; } }
        static decimal Dm(double v) => decimal.Parse(v.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture); static decimal R5(decimal d) => Math.Round(d, 5, MidpointRounding.AwayFromZero); static string Num(object n) { string s = Convert.ToDecimal(n).ToString("0.############################", CultureInfo.InvariantCulture); return s == "-0" ? "0" : s; }
        static string Q(string s) { var b = new StringBuilder("\""); foreach (char c in s) b.Append(c switch { '"' => "\\\"", '\\' => "\\\\", '\n' => "\\n", '\r' => "\\r", '\t' => "\\t", '\b' => "\\b", '\f' => "\\f", < ' ' => $"\\u{(int)c:x4}", _ => c.ToString() }); return b.Append('"').ToString(); }
        public static string Json(object o) => o switch { O d => "{" + string.Join(",", d.Select(x => Q(x.K) + ":" + Json(x.V))) + "}", string s => Q(s), System.Collections.IEnumerable l => "[" + string.Join(",", l.Cast<object>().Select(Json)) + "]", _ => Num(o) };
        static string Ser(object n, string name) => n switch { O d => string.Concat(d.Select(x => $"\"{x.K.ToUpperInvariant()}\"" + Ser(x.V, x.K))), string s => "\"" + s + "\"", System.Collections.IEnumerable l => string.Concat(l.Cast<object>().Select(x => $"\"{name.ToUpperInvariant()}\"" + Ser(x, name))), _ => "\"" + Num(n) + "\"" };
        public static string Canonical(O doc) => string.Concat(doc.Where(x => x.K != "signatures").Select(x => $"\"{x.K.ToUpperInvariant()}\"" + Ser(x.V, x.K)));
        static string Nz(params string[] v) => v.FirstOrDefault(x => x != "") ?? ""; static string Sp(params string[] v) => string.Join(" ", v.Where(x => x != ""));

        public static (O Doc, List<string> Probs, string Number) BuildDoc(long id, Acc s)
        {
            using var se = new Sess(); var i = Rs(se, "number kind date:d channel currency rate:n deliv:i name tax rtype gov addr country cc code ref_uuid", "SELECT i.number,i.kind,i.date,i.channel,i.currency,i.rate,i.delivery_id,c.name,c.tax_id,c.receiver_type,c.governorate,c.address,c.country,c.country_code,c.old_code,r.eta_uuid FROM invoices i JOIN customers c ON c.id=i.customer_id LEFT JOIN invoices r ON r.id=i.ref_invoice_id WHERE i.id=@i", ("i", id)).First();
            var lines = Rs(se, "code gs1 description size sorting color qty:n price:n disc:n vat:n", "SELECT code,gs1,description,size,sorting,color,qty,unit_price,discount_pct,vat_rate FROM invoice_lines WHERE invoice_id=@i ORDER BY line_no", ("i", id)); int dp = s.Decimals; decimal R(decimal x) => Math.Round(x, dp, MidpointRounding.AwayFromZero); string unit = Nz(s["unit_type"], "MTK"); var P = new List<string>(); var items = new List<object>(); decimal ts = 0, td = 0, tn = 0, tt = 0;
            bool ex = i.S("channel") == "export" || Nz(i.S("currency"), "EGP") != "EGP"; string cur = ex ? Nz(i.S("currency"), "USD") : "EGP"; decimal fx = Dm(i.D("rate") == 0 ? 1 : i.D("rate")); if (ex && fx <= 1) P.Add("فاتورة التصدير مالهاش سعر صرف");
            foreach (var l in lines)
            {
                decimal qty = Dm(l.D("qty")), price = Dm(l.D("price")), pct = Dm(l.D("disc")), rate = Dm(l.D("vat")), sold = price; if (ex) { price = R(sold * fx); rate = 0; } decimal sales = R(qty * price), disc = R(sales * pct / 100), net = R(sales - disc), tax = R(net * rate / 100); string gs = l.S("gs1").Trim(); if (gs == "") P.Add($"الصنف {l.S("code")} مالوش كود GS1");
                var it = new O().Add("description", Nz(Sp(l.S("description"), l.S("size"), l.S("sorting"), l.S("color")), l.S("code"))).Add("itemType", "GS1").Add("itemCode", gs).Add("unitType", unit).Add("quantity", R5(qty)).Add("internalCode", l.S("code")).Add("salesTotal", sales).Add("total", R(net + tax)).Add("valueDifference", 0).Add("totalTaxableFees", 0).Add("netTotal", net).Add("itemsDiscount", 0)
                    .Add("unitValue", ex ? new O().Add("currencySold", cur).Add("amountEGP", R(price)).Add("amountSold", R5(sold)).Add("currencyExchangeRate", R5(fx)) : new O().Add("currencySold", "EGP").Add("amountEGP", R(price))).Add("taxableItems", new List<object> { new O().Add("taxType", "T1").Add("amount", tax).Add("subType", rate != 0 ? "V009" : "V001").Add("rate", rate) });
                if (disc != 0) it.Add("discount", new O().Add("rate", pct).Add("amount", disc)); items.Add(it); ts += sales; td += disc; tn += net; tt += tax;
            }
            if (items.Count == 0) P.Add("مفيش بنود"); O rec; string A(string k) => i.S(k).Trim();
            if (ex) { string cc = Nz(i.S("cc").ToUpperInvariant(), "XX").Replace("LE", "LY"), pl = Nz(A("addr"), i.S("country"), cc); rec = new O().Add("address", new O().Add("country", cc).Add("governate", pl).Add("regionCity", pl).Add("street", pl).Add("buildingNumber", "1")).Add("type", "F").Add("id", Nz(A("tax"), i.S("code"), "1")).Add("name", i.S("name")); if (i.S("cc") == "") P.Add($"الوكيل {i.S("name")} مالوش كود دولة"); }
            else { string rt = Nz(i.S("rtype"), "B").ToUpperInvariant(), rid = A("tax"); if (rt == "B" && rid == "") P.Add($"العميل {i.S("name")} (شركة) مالوش رقم ضريبي"); if (rt == "P" && rid != "" && rid.Length != 14 && rid.Length == 9) rt = "B"; string gov = Nz(A("gov"), s["def_governate"]); rec = new O().Add("address", new O().Add("country", "EG").Add("governate", gov).Add("regionCity", Nz(gov, s["def_city"])).Add("street", Nz(A("addr"), s["def_street"])).Add("buildingNumber", "1")).Add("type", rt).Add("id", rid).Add("name", i.S("name")); }
            var issuer = Issuer(s); bool ret = i.S("kind") == "return";
            var doc = new O().Add("issuer", issuer).Add("receiver", rec).Add("documentType", ret ? "C" : "I").Add("documentTypeVersion", "1.0").Add("dateTimeIssued", $"{i.Dt("date"):yyyy-MM-dd}T00:00:00Z").Add("taxpayerActivityCode", s["activity_code"]).Add("internalID", i.S("number")).Add("invoiceLines", items).Add("totalDiscountAmount", td).Add("totalSalesAmount", ts).Add("netAmount", tn).Add("taxTotals", new List<object> { new O().Add("taxType", "T1").Add("amount", tt) }).Add("totalAmount", tn + tt).Add("extraDiscountAmount", 0).Add("totalItemsDiscountAmount", 0);
            if (i["deliv"] is long dl && se.One("SELECT number FROM deliveries WHERE id=@d", ("d", dl)) is string { Length: > 0 } po) doc.Add("purchaseOrderReference", po); if (ret) { if (i.S("ref_uuid") == "") P.Add("الفاتورة الأصلية مالهاش UUID من المصلحة"); else doc.Add("references", new List<object> { i.S("ref_uuid") }); } return (doc, P, i.S("number"));
        }
        static O Issuer(Acc s) => new O().Add("address", new O().Add("branchID", "0").Add("country", "EG").Add("governate", s["issuer_governate"]).Add("regionCity", s["issuer_city"]).Add("street", s["issuer_street"]).Add("buildingNumber", s["issuer_building"])).Add("type", "B").Add("id", s["issuer_rin"]).Add("name", s["issuer_name"]);
        /// <summary>تاريخ الإرسال: قبل دقيقتين (المصلحة بترفض وقت في المستقبل)، أو تاريخ الفاتورة لو أقدم من النهارده.</summary>
        public static O Prep(O doc, bool today) { string d = DateTime.UtcNow.AddMinutes(-2).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture); if (!today) { string day = ((string)doc["dateTimeIssued"]!)[..10]; if (string.CompareOrdinal(day, DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) < 0) d = day + "T10:00:00Z"; } var c = doc.Copy(); c["dateTimeIssued"] = d; return c; }

        // ================================================================== التوقيع CAdES-BES (cades.py)
        static byte[] Tlv(byte t, params byte[][] p) { var c = p.SelectMany(x => x).ToArray(); var h = new List<byte> { t }; if (c.Length < 0x80) h.Add((byte)c.Length); else { var b = new List<byte>(); for (int n = c.Length; n > 0; n >>= 8) b.Insert(0, (byte)n); h.Add((byte)(0x80 | b.Count)); h.AddRange(b); } h.AddRange(c); return h.ToArray(); }
        static byte[] Seq(params byte[][] p) => Tlv(0x30, p); static byte[] Oid(string s) { var a = s.Split('.').Select(int.Parse).ToArray(); var o = new List<byte> { (byte)(a[0] * 40 + a[1]) }; foreach (int v in a.Skip(2)) { var c = new List<byte> { (byte)(v & 0x7F) }; for (int n = v >> 7; n > 0; n >>= 7) c.Insert(0, (byte)(n & 0x7F | 0x80)); o.AddRange(c); } return Tlv(6, o.ToArray()); }
        static int Cmp(byte[] a, byte[] b) { for (int i = 0; i < Math.Min(a.Length, b.Length); i++) if (a[i] != b[i]) return a[i] - b[i]; return a.Length - b.Length; }
        static readonly byte[] Null = { 5, 0 };
        /// <summary>F = sha256WithRSA (الأساسي)، G = rsaEncryption (شكل البرنامج القديم).</summary>
        public static byte[] Cades(byte[] content, byte[] cert, Func<byte[], byte[]> sign, string variant, DateTime? at = null)
        {
            using var x = new X509Certificate2(cert); byte[] iss = x.IssuerName.RawData, ser = Tlv(2, x.SerialNumberBytes.ToArray()); const string dig = "1.2.840.113549.1.7.5"; var sha = Seq(Oid("2.16.840.1.101.3.4.2.1"), Null); byte[] At(string o, byte[] v) => Seq(Oid(o), Tlv(0x31, v));
            var id = Seq(Tlv(4, SHA256.HashData(cert)), Seq(Seq(Tlv(0xA4, iss)), ser)); var attrs = new List<byte[]> { At("1.2.840.113549.1.9.3", Oid(dig)), At("1.2.840.113549.1.9.4", Tlv(4, SHA256.HashData(content))), At("1.2.840.113549.1.9.16.2.47", Seq(Seq(id))), At("1.2.840.113549.1.9.5", Tlv(0x17, Encoding.ASCII.GetBytes((at ?? DateTime.UtcNow).ToString("yyMMddHHmmss", CultureInfo.InvariantCulture) + "Z"))) }; attrs.Sort(Cmp); var body = attrs.SelectMany(b => b).ToArray(); var sig = sign(Tlv(0x31, body));
            var si = Seq(Tlv(2, new byte[] { 1 }), Seq(iss, ser), sha, Tlv(0xA0, body), Seq(Oid(variant == "G" ? "1.2.840.113549.1.1.1" : "1.2.840.113549.1.1.11"), Null), Tlv(4, sig)); return Seq(Oid("1.2.840.113549.1.7.2"), Tlv(0xA0, Seq(Tlv(2, new byte[] { 1 }), Tlv(0x31, sha), Seq(Oid(dig)), Tlv(0xA0, cert), Tlv(0x31, si))));
        }
        public static O Sign(O doc, ISigner s, string variant) => doc.Copy().Add("signatures", new List<object> { new O().Add("signatureType", "I").Add("value", Convert.ToBase64String(Cades(Encoding.UTF8.GetBytes(Canonical(doc)), s.Cert, s.Sign, variant))) });

        // ================================================================== التوكن (token.py)
        public interface ISigner : IDisposable { byte[] Cert { get; } byte[] Sign(byte[] data); }
        static readonly string[] Dlls = { "eps2003csp11.dll", "eps2003csp1164.dll", "eps2003csp11v2.dll", "ShuttleCsp11_3003.dll", "eTPKCS11.dll", "ngp11v211.dll", "SignatureP11.dll", "WDPKCS.dll", "bit4xpki.dll", "asepkcs.dll", "aetpkss1.dll", "cmP11.dll" }, Vendors = { "EnterSafe", "ePass2003", "Egypt Trust", "MCDR", "Feitian", "SafeNet", "Longmai", "Gemalto", "Watchdata", "Bit4id", "Athena" };
        static int Me => IntPtr.Size * 8;
        static int PeBits(string p) { try { using var f = File.OpenRead(p); using var r = new BinaryReader(f); if (r.ReadUInt16() != 0x5A4D) return 0; f.Position = 0x3C; f.Position = r.ReadInt32(); if (r.ReadUInt32() != 0x4550) return 0; return r.ReadUInt16() switch { 0x14C => 32, 0x8664 or 0xAA64 => 64, _ => 0 }; } catch { return 0; } }
        static IEnumerable<string> Dirs()
        {
            string win = Environment.GetEnvironmentVariable("WINDIR") ?? @"C:\Windows"; if (Me == 32 && Directory.Exists(Path.Combine(win, "Sysnative"))) yield return Path.Combine(win, "Sysnative"); yield return Path.Combine(win, "System32"); yield return Path.Combine(win, "SysWOW64");
            foreach (var v in new[] { "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432" }) if (Environment.GetEnvironmentVariable(v) is { Length: > 0 } b) foreach (var n in Vendors) { string root = Path.Combine(b, n); if (!Directory.Exists(root)) continue; yield return root; foreach (var d in Directory.EnumerateDirectories(root, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true })) yield return d; }
        }
        static (string Path, int Bits) Dll(string cfg)
        {
            var o = new List<(string, int)>(); void Add(string p) { if (p != "" && File.Exists(p) && !o.Any(x => x.Item1.Equals(p, StringComparison.OrdinalIgnoreCase))) o.Add((p, PeBits(p))); } Add(cfg); if (OperatingSystem.IsWindows()) foreach (var d in Dirs()) foreach (var n in Dlls) Add(Path.Combine(d, n));
            if (o.Count == 0) throw new FinError("مش لاقي ملف التوكن (PKCS#11 DLL) على الجهاز ده.\nاتأكد إن برنامج التوكن (ePass2003 / Egypt Trust) متسطّب، وبعدين جرّب تاني."); foreach (var w in new[] { Me, 0 }) foreach (var x in o) if (x.Item2 == w) return x; return o[0];
        }
        /// <summary>توكن بنسخة 32 والبرنامج 64: بيستعمل مساعد التوقيع VeneziaSigner32.exe (اللي جنب البرنامج أو مع برنامج البايثون) بنفس البروتوكول.</summary>
        sealed class Remote : ISigner
        {
            readonly Process _p; public byte[] Cert { get; private set; } = Array.Empty<byte>();
            public Remote(int bits)
            {
                string n = $"VeneziaSigner{bits}.exe"; var c = new[] { AppContext.BaseDirectory, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Ceramica Venezia") }.Select(d => Path.Combine(d, n)).FirstOrDefault(File.Exists) ?? throw new FinError($"ملف التوكن على الجهاز ده {bits}-bit والبرنامج {Me}-bit، ومساعد التوقيع {n} مش موجود.\nسطّب نسخة {Me}-bit من برنامج التوكن، أو سطّب برنامج البايثون على الجهاز ده (المساعد جواه).");
                _p = Process.Start(new ProcessStartInfo(c) { RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true, UseShellExecute = false, StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = new UTF8Encoding(false) })!;
            }
            public JsonNode Call(JsonObject r) { _p.StandardInput.WriteLine(r.ToJsonString()); _p.StandardInput.Flush(); var l = _p.StandardOutput.ReadLine() ?? throw new FinError("مساعد التوقيع قفل فجأة"); var j = JsonNode.Parse(l)!; if (j["ok"]?.GetValue<bool>() == true) return j; string e = j["err"]?.ToString() ?? "خطأ في مساعد التوقيع"; throw j["pin"]?.GetValue<bool>() == true ? new PinError(e) : new FinError(e); }
            public Remote Open(string dll, string pin, string thumb) { Cert = Convert.FromHexString(Call(new() { ["op"] = "open", ["dll"] = dll, ["pin"] = pin, ["thumb"] = thumb })["cert"]!.ToString()); return this; }
            public byte[] Sign(byte[] d) => Convert.FromHexString(Call(new() { ["op"] = "sign", ["data"] = Convert.ToHexString(d) })["sig"]!.ToString()); public void Dispose() { try { Call(new() { ["op"] = "close" }); } catch { } try { _p.Kill(); } catch { } _p.Dispose(); }
        }
        sealed class Token : ISigner
        {
            readonly Pkcs11InteropFactories _f = new(); readonly IPkcs11Library _l; ISession? _s; IObjectHandle? _k; public byte[] Cert { get; private set; } = Array.Empty<byte>(); public Token(string dll) { _l = _f.Pkcs11LibraryFactory.LoadPkcs11Library(_f, dll, AppType.MultiThreaded); }
            ISlot Slot() => _l.GetSlotList(SlotsType.WithTokenPresent).FirstOrDefault(s => s.GetTokenInfo().TokenFlags.TokenInitialized) ?? throw new FinError("مفيش توكن متوصّل"); IObjectAttribute A(CKA t, CKO v) => _f.ObjectAttributeFactory.Create(t, v); public string Info() { var i = Slot().GetTokenInfo(); return $"الاسم: {i.Label.Trim()} — الشركة المصنّعة: {i.ManufacturerId.Trim()}"; }
            public Token Open(string pin, string thumb)
            {
                _s = Slot().OpenSession(SessionType.ReadOnly); try { _s.Login(CKU.CKU_USER, pin); } catch (Pkcs11Exception e) when (e.RV.ToString().Contains("PIN")) { throw new PinError($"باسورد التوكن غلط أو التوكن مقفول ({e.RV}). متجرّبش تاني قبل ما تتأكد من الباسورد."); } catch (Pkcs11Exception e) when (e.RV == CKR.CKR_USER_ALREADY_LOGGED_IN) { }
                foreach (var c in _s.FindAllObjects(new() { A(CKA.CKA_CLASS, CKO.CKO_CERTIFICATE) })) { var v = _s.GetAttributeValue(c, new List<CKA> { CKA.CKA_VALUE, CKA.CKA_ID }); var der = v[0].GetValueAsByteArray(); if (thumb != "" && Convert.ToHexString(SHA1.HashData(der)) != thumb) continue; var k = _s.FindAllObjects(new() { A(CKA.CKA_CLASS, CKO.CKO_PRIVATE_KEY), _f.ObjectAttributeFactory.Create(CKA.CKA_ID, v[1].GetValueAsByteArray()) }); if (k.Count > 0) { Cert = der; _k = k[0]; return this; } } throw new FinError("مش لاقي شهادة عليها مفتاح خاص في التوكن");
            }
            public byte[] Sign(byte[] d) { try { return _s!.Sign(_f.MechanismFactory.Create(CKM.CKM_SHA256_RSA_PKCS), _k, d); } catch (Pkcs11Exception) { return _s!.Sign(_f.MechanismFactory.Create(CKM.CKM_RSA_PKCS), _k, Convert.FromHexString("3031300D060960864801650304020105000420").Concat(SHA256.HashData(d)).ToArray()); } }
            public void Dispose() { try { _s?.Logout(); } catch { } try { _s?.Dispose(); } catch { } _l.Dispose(); }
        }
        public static ISigner OpenToken(Acc s, string pin) { var (p, b) = Dll(s["pkcs11_dll"]); string th = s["cert_thumbprint"].Replace(" ", "").ToUpperInvariant(); if (b != 0 && b != Me) { var r = new Remote(b); try { return r.Open(p, pin, th); } catch { r.Dispose(); throw; } } var t = new Token(p); try { return t.Open(pin, th); } catch { t.Dispose(); throw; } }
        /// <summary>من غير باسورد — مابيحاولش يدخل، فمستحيل يقفل التوكن.</summary>
        public static string CheckToken(Acc s) { var (p, b) = Dll(s["pkcs11_dll"]); if (b != 0 && b != Me) { using var r = new Remote(b); return r.Call(new() { ["op"] = "check", ["dll"] = p })["text"] + $"  [توكن {b}-bit عن طريق المساعد]"; } using var t = new Token(p); return $"التوكن متوصّل ✓  {t.Info()}  — ({Path.GetFileName(p)} · {(b == 0 ? "?" : b)}-bit)"; }

        // ================================================================== بوابة المصلحة (api.py)
        public sealed class Rs_ { public string Id = "", Status = "", Uuid = "", Sub = "", Err = ""; }
        public sealed class Api : IDisposable
        {
            readonly Acc _s; readonly HttpClient _h = new() { Timeout = TimeSpan.FromSeconds(180) }; bool _in; public Api(Acc s) { _s = s; } public void Dispose() => _h.Dispose();
            static string Errs(JsonNode? e) { var l = new List<string>(); void W(JsonNode? n) { if (n is not JsonObject o) return; if (o["message"]?.ToString() is { Length: > 0 } m) l.Add(m); if (o["details"] is JsonArray a) foreach (var d in a) W(d); } W(e); return string.Join(" | ", l.Distinct()); }
            HttpResponseMessage Call(Func<HttpRequestMessage> f) { for (int i = 0; ; i++) { HttpResponseMessage r; try { r = _h.Send(f()); } catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { throw new FinError("مش قادر أوصل لموقع المصلحة — راجع النت (" + (e.InnerException?.Message ?? e.Message) + ")"); } if ((int)r.StatusCode != 429 || i >= 7) return r; double w = r.Headers.RetryAfter?.Delta?.TotalSeconds ?? 1; r.Dispose(); Thread.Sleep((int)(w * 1000) + 500); } } static string Txt(HttpResponseMessage r) { using var s = new StreamReader(r.Content.ReadAsStream(), Encoding.UTF8); return s.ReadToEnd(); } static JsonNode? Js(string t) { try { return JsonNode.Parse(t); } catch (JsonException) { return null; } } static string Cut(string t) => t.Length > 300 ? t[..300] : t; static string Why(int c, string t) => c is 502 or 503 or 504 ? $"موقع المصلحة واقع أو بطيء دلوقتي — جرّب بعد شوية — HTTP {c}: {(c == 502 ? "Bad Gateway" : c == 503 ? "Service Unavailable" : "Gateway Time-out")}" : $"HTTP {c}: {Cut(t)}";
            HttpResponseMessage GetR(string u) => Call(() => new(HttpMethod.Get, _s.ApiUrl + u));
            public void Auth() { if (_in) return; using var r = Call(() => new(HttpMethod.Post, _s.IdUrl + "/connect/token") { Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "client_credentials", ["client_id"] = _s["client_id"], ["client_secret"] = _s.Secret, ["scope"] = "InvoicingAPI" }) }); string t = Txt(r); if ((int)r.StatusCode != 200) throw new FinError("فشل الدخول على المصلحة (راجع Client ID / Secret / البيئة): " + Cut(t)); _h.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Js(t)?["access_token"]?.ToString()); _in = true; }
            public Dictionary<string, (string Uuid, string Status, string At)> Recent(int pages = 1) { Auth(); var o = new Dictionary<string, (string, string, string)>(); for (int p = 1; p <= pages; p++) { using var r = GetR($"/api/v1/documents/recent?pageNo={p}&pageSize=100"); if ((int)r.StatusCode != 200 || Js(Txt(r))?["result"] is not JsonArray a) break; foreach (var d in a) o.TryAdd(d?["internalId"]?.ToString() ?? "", (d?["uuid"]?.ToString() ?? "", d?["status"]?.ToString() ?? "", (d?["dateTimeReceived"] ?? d?["dateTimeIssued"])?.ToString() ?? "")); if (a.Count < 100) break; } return o; }
            public List<Rs_> Submit(List<O> docs)
            {
                Auth(); string body = Json(new O().Add("documents", docs)); using var r = Call(() => new(HttpMethod.Post, _s.ApiUrl + "/api/v1/documentsubmissions") { Content = new StringContent(body, new UTF8Encoding(false), "application/json") { Headers = { ContentType = new("application/json") } } }); string t = Txt(r); var j = Js(t); if (j is not JsonObject jo || !jo.ContainsKey("acceptedDocuments") && !jo.ContainsKey("rejectedDocuments")) { string m = Nz(Errs((j as JsonObject)?["error"]), t); return docs.Select(d => new Rs_ { Id = (string)d["internalID"]!, Status = "Error", Err = $"HTTP {(int)r.StatusCode}: {m}" }).ToList(); }
                string sub = jo["submissionId"]?.ToString() ?? ""; var o = new List<Rs_>(); foreach (var a in jo["acceptedDocuments"] as JsonArray ?? new()) o.Add(new() { Id = a!["internalId"]!.ToString(), Status = "Submitted", Uuid = a["uuid"]!.ToString(), Sub = sub }); foreach (var a in jo["rejectedDocuments"] as JsonArray ?? new()) o.Add(new() { Id = a!["internalId"]!.ToString(), Status = "Rejected", Sub = sub, Err = Errs(a["error"]) }); return o;
            }
            public (string St, string Err) Status(string uuid) { Auth(); using var r = GetR($"/api/v1/documents/{Uri.EscapeDataString(uuid)}/raw"); string t = Txt(r); if (TestUrl == null) Thread.Sleep(600); if ((int)r.StatusCode != 200) return ("Error", Why((int)r.StatusCode, t)); var j = Js(t); string st = j?["status"]?.ToString() ?? ""; var e = new List<string>(); if (st == "Invalid" && j!["validationResults"]?["validationSteps"] is JsonArray a) foreach (var x in a) if (x?["status"]?.ToString() == "Invalid") e.Add($"{x["stepName"]}: {Errs(x["error"])} {(x["error"] as JsonObject)?["error"]}".Trim()); return (st, string.Join(" | ", e)); }
            public (byte[]? Pdf, string Err) Pdf(string uuid) { Auth(); using var r = GetR($"/api/v1/documents/{Uri.EscapeDataString(uuid)}/pdf"); using var m = new MemoryStream(); r.Content.ReadAsStream().CopyTo(m); var b = m.ToArray(); if (TestUrl == null) Thread.Sleep(600); return (int)r.StatusCode == 200 && b.Length > 4 && Encoding.ASCII.GetString(b, 0, 4) == "%PDF" ? (b, "") : (null, Why((int)r.StatusCode, Encoding.UTF8.GetString(b))); }
        }

        // ================================================================== الوسيط (signer_agent.py)
        public static (string Company, string Env) Target() => (Setting("eta_target_company"), Setting("eta_target_env", "preprod") is "prod" ? "prod" : "preprod");
        public static void SetTarget(string company, string env) { if (env == "prod" && !Session.Has("eta_live")) throw new FinError("مالكش صلاحية الإرسال الفعلي — اسأل مدير النظام"); if (!Session.Has("eta_live", "eta_send_local", "eta_send_export", "settings")) throw new FinError("مالكش صلاحية تغيّر الشركة أو البيئة"); SetSetting("eta_target_company", company); SetSetting("eta_target_env", env); Audit("تغيير وجهة الضرائب", company, env == "prod" ? "فعلي" : "تجريبي", Session.Name); }
        public static bool Today => Setting("eta_send_today", "0") == "1";
        static void CheckEnv(Acc s) { if (!s.HasKeys) throw new FinError("الحساب ده مالوش Client ID / Secret — كمّله من «حسابات الضرائب»"); if (s["issuer_rin"] == "" || s["activity_code"] == "") throw new FinError($"بيانات المُصدر ناقصة في الحساب «{s.Name}»: اكتب الرقم الضريبي (RIN) وكود النشاط واحفظ الحساب."); if (s.Prod && s["issuer_rin"] == TestRin) throw new FinError("إنت على الفعلي بس رقم المُصدر هو رقم حساب التجريبي (فاروق). راجع الحساب المختار."); }
        static void SaveRes(Dictionary<long, Rs_> res, string env)
        {
            using var s = new Sess(true); foreach (var (id, r) in res)
            {
                s.Exec("UPDATE invoices SET eta_status=@s,eta_error=@e WHERE id=@i", ("s", r.Status), ("e", r.Err.Length > 3900 ? r.Err[..3900] : r.Err), ("i", id)); if (r.Uuid != "") s.Exec("UPDATE invoices SET eta_uuid=@u WHERE id=@i", ("u", r.Uuid), ("i", id)); if (r.Sub != "") s.Exec("UPDATE invoices SET eta_submission=@u WHERE id=@i", ("u", r.Sub), ("i", id)); if (r.Status == Queued || r.Status == Working) continue;
                var now = DateTime.Now; if (r.Status is "Submitted" or "Valid" or "Invalid") s.Exec("UPDATE invoices SET eta_env=@e,eta_sent_at=COALESCE(eta_sent_at,@n) WHERE id=@i", ("e", env), ("n", now), ("i", id)); string er = r.Err.Length > 190 ? r.Err[..190] : r.Err; var v = Rs(s, "number kind currency total:n", "SELECT number,kind,currency,total FROM invoices WHERE id=@i", ("i", id))[0]; string k = v.S("kind") == "return" ? "return" : v.S("currency") == "USD" ? "export" : "local";
                if (s.Exec("UPDATE eta_send_log SET status=@s,kind=@k,total=@t,err=@r WHERE number=@n AND env=@e", ("r", er), ("s", r.Status), ("k", k), ("t", v.D("total")), ("n", v.S("number")), ("e", env)) == 0) s.Insert("eta_send_log", ("number", v.S("number")), ("kind", k), ("env", env), ("status", r.Status), ("total", v.D("total")), ("source", "app"), ("err", er), ("by_user", Session.Name), ("sent_at", now), ("day", DateOnly.FromDateTime(now)));
            }
            s.Commit();
        }
        /// <summary>رسايل المصلحة المعروفة: العربي وبعده النص الإنجليزي الأصلي (طلب المستخدم).</summary>
        public static string ArErr(string e)
        {
            if (e == "") return e; string h = e.Contains("Issuance date time value is out of the range", StringComparison.OrdinalIgnoreCase) ? "تاريخ الفاتورة أقدم من المدة المسموح فيها بالإرسال — شغّل «📅 إرسال بتاريخ اليوم» وابعتها تاني" : e.Contains("identical to a previous payload", StringComparison.OrdinalIgnoreCase) ? "المصلحة مابتقبلش نفس الفاتورة مرتين في 10 دقايق" : e.Contains("TaxpayerProfile", StringComparison.OrdinalIgnoreCase) ? "الرقم الضريبي للعميل مش متسجل عند المصلحة — راجعه في بيانات العميل" : ""; return h == "" || e.StartsWith(h) ? e : $"{h} — {e}";
        }
        /// <summary>الفواتير اللي المصلحة قالت «استنى» عليها: بترجع للانتظار وماتتبعتش قبل ميعادها.</summary>
        static readonly System.Collections.Concurrent.ConcurrentDictionary<long, DateTime> _hold = new();
        static bool Wait(string e, out int sec) { sec = 0; if (!e.Contains("identical to a previous payload", StringComparison.OrdinalIgnoreCase)) return false; var m = System.Text.RegularExpressions.Regex.Match(e, @"after\s+(\d+)\s+second"); sec = m.Success ? Math.Min(int.Parse(m.Groups[1].Value), 3600) : 600; return true; }
        static bool SigErr(string e) => e.Contains("signature", StringComparison.OrdinalIgnoreCase) || e.Contains("توقيع");
        /// <summary>بيحجز اللي في الانتظار، يمضي، يبعت، ويسجّل الرد. أي عطل = الفواتير ترجع «في الانتظار» وماتتعلّقش.</summary>
        public static int SendQueued(Acc s, string pin, Action<string> log, Func<Acc, string, ISigner>? open = null)
        {
            CheckEnv(s); List<long> ids; using (var w = new Sess(true)) { ids = w.All("SELECT id FROM invoices WHERE eta_status=@q ORDER BY id" + Top(400), r => r.Lng(0), ("q", Queued)).Where(i => !_hold.TryGetValue(i, out var nb) || DateTime.UtcNow >= nb).Take(40).Where(i => w.Exec("UPDATE invoices SET eta_status=@w WHERE id=@i AND eta_status=@q", ("w", Working), ("i", i), ("q", Queued)) == 1).ToList(); w.Commit(); } if (ids.Count == 0) return 0;
            var res = new Dictionary<long, Rs_>(); var docs = new Dictionary<string, (long Id, O Doc)>();
            try
            {
                bool td = Today; log("التاريخ: " + (td ? "بتاريخ اليوم (وقت الإرسال)" : "بتاريخ الفاتورة")); log($"لقيت {ids.Count} مستند في الانتظار"); foreach (long id in ids) { var (d, p, n) = BuildDoc(id, s); if (p.Count > 0) { res[id] = new() { Status = "Error", Err = string.Join(" | ", p) }; log($"{n}: {res[id].Err}"); } else docs[n] = (id, Prep(d, td)); }
                if (docs.Count > 0)
                {
                    using var api = new Api(s); if (s.Prod) { var known = api.Recent(); foreach (var n in docs.Keys.ToList()) if (known.TryGetValue(n, out var k) && k.Status is "Valid" or "Submitted") { res[docs[n].Id] = new() { Status = k.Status, Uuid = k.Uuid, Err = "كانت متبعتة قبل كده" }; docs.Remove(n); log($"{n}: موجودة عند المصلحة ({k.Status}) — متبعتتش تاني"); } }
                    if (docs.Count > 0)
                    {
                        using var sg = (open ?? OpenToken)(s, pin); string v = s["sig_profile"] == "G" ? "G" : "F", alt = v == "G" ? "F" : "G"; var o = api.Submit(docs.Values.Select(d => Sign(d.Doc, sg, v)).ToList()); void Put(IEnumerable<Rs_> l) { foreach (var r in l) if (docs.TryGetValue(r.Id, out var d)) res[d.Id] = r; } Put(o);
                        var bad = o.Where(r => r.Status == "Rejected" && SigErr(r.Err) && docs.ContainsKey(r.Id)).ToList(); if (bad.Count > 0 && s.Fallback) { log($"المصلحة رفضت التوقيع لـ {bad.Count} — بجرّب الشكل {alt}"); Put(api.Submit(bad.Select(r => Sign(docs[r.Id].Doc, sg, alt)).ToList())); } foreach (var (n, d) in docs) if (res.TryGetValue(d.Id, out var r)) { if (Wait(r.Err, out int sec)) { var at = DateTime.Now.AddSeconds(sec + 20); _hold[d.Id] = at.ToUniversalTime(); r.Status = Queued; r.Err = $"المصلحة مابتقبلش نفس الفاتورة مرتين في 10 دقايق — هتتبعت لوحدها بعد الساعة {at:HH:mm} — {r.Err}"; } else { _hold.TryRemove(d.Id, out _); r.Err = ArErr(r.Err); } log($"{n}: {r.Status} {r.Err}".Trim()); }
                    }
                }
            }
            catch (Exception e) { foreach (long i in ids) res.TryAdd(i, new() { Status = Queued, Err = "اتأجل: " + e.Message }); SaveRes(res, s.Env); throw; }
            foreach (long i in ids) res.TryAdd(i, new() { Status = "Error", Err = "المصلحة مارجّعتش رد للمستند ده" }); SaveRes(res, s.Env); return ids.Count;
        }
        public static int Refresh(Acc s, Action<string> log)
        {
            List<Row> l; using (var w = new Sess()) l = Rs(w, "id:i number uuid", "SELECT id,number,eta_uuid FROM invoices WHERE eta_status='Submitted' AND eta_env=@e AND eta_uuid<>'' ORDER BY id" + Top(50), ("e", s.Env)); if (l.Count == 0) return 0; using var api = new Api(s); var res = new Dictionary<long, Rs_>(); foreach (var r in l) { var (st, err) = api.Status(r.S("uuid")); if (st is "Valid" or "Invalid" or "Cancelled" or "Rejected") { err = ArErr(err); res[r.L("id")] = new() { Status = st, Err = err }; log($"{r.S("number")}: {st} {err}".Trim()); } } if (res.Count > 0) SaveRes(res, s.Env); return res.Count;
        }
        public static int Pending() { using var s = new Sess(); return (int)s.Num("SELECT COUNT(*) FROM invoices WHERE eta_status IN(@q,'Submitted')", ("q", Queued)); }

        // ================================================================== الطابور و GS1 (services.py)
        static void Fill(Sess s, long inv) => s.Exec("UPDATE invoice_lines SET gs1=(SELECT x.gs1 FROM items x WHERE x.id=invoice_lines.item_id) WHERE invoice_id=@i AND COALESCE(gs1,'')='' AND EXISTS(SELECT 1 FROM items x WHERE x.id=invoice_lines.item_id AND COALESCE(x.gs1,'')<>'')", ("i", inv));
        public static (int N, List<string> Errors) Queue(IEnumerable<long> ids)
        {
            int n = 0; var er = new List<string>(); using var s = new Sess(true); foreach (long i in ids)
            {
                var v = Rs(s, "number kind status eta currency ref rst ruu deliv:i", "SELECT i.number,i.kind,i.status,i.eta_status,i.currency,r.number,r.eta_status,r.eta_uuid,i.delivery_id FROM invoices i LEFT JOIN invoices r ON r.id=i.ref_invoice_id WHERE i.id=@i", ("i", i)).FirstOrDefault(); if (v == null) continue; string no = v.S("number"); if (!Session.Has(v.S("currency") == "USD" ? "eta_send_export" : "eta_send_local")) { er.Add($"{no}: مالكش صلاحية إرسال فواتير {(v.S("currency") == "USD" ? "التصدير" : "المحلي")}"); continue; }
                if (v.S("status") != "نهائية") { er.Add($"{no}: لسه مش نهائية" + (v["deliv"] != null ? " — مستنية المراجعة في المالية" : "")); continue; } if (Locked.Contains(v.S("eta"))) { er.Add($"{no}: حالتها {v.S("eta")}"); continue; } if (v.S("kind") == "return" && (v.S("rst") != "Valid" || v.S("ruu") == "")) { er.Add($"{no}: الفاتورة الأصلية {v.S("ref")} لازم تكون Valid عند المصلحة الأول"); continue; }
                Fill(s, i); var ms = s.All("SELECT code FROM invoice_lines WHERE invoice_id=@i AND COALESCE(gs1,'')=''", r => r.Str(0), ("i", i)); if (ms.Count > 0) { er.Add($"{no}: أصناف من غير كود GS1: {string.Join(", ", ms.Take(5))} — دوس «تعديل GS1» وكمّلها"); continue; } s.Exec("UPDATE invoices SET eta_status=@q,eta_error='' WHERE id=@i", ("q", Queued), ("i", i)); n++;
            }
            s.Commit(); if (n > 0) Audit("إرسال للضرائب", $"{n} مستند", "", Session.Name); return (n, er);
        }
        /// <summary>الأصناف الناقصة GS1 في الفواتير المختارة (بعد التكميل من الكتالوج).</summary>
        public static List<(string Code, string Name, string Gs1)> Gs1Lines(IEnumerable<long> ids, bool missing)
        { var o = new Dictionary<string, (string, string)>(); using var s = new Sess(true); foreach (long i in ids) { if (Locked.Contains(s.One("SELECT eta_status FROM invoices WHERE id=@i", ("i", i)) as string ?? "")) continue; if (missing) Fill(s, i); foreach (var r in Rs(s, "code d s f gs1", "SELECT code,description,size,sorting,gs1 FROM invoice_lines WHERE invoice_id=@i ORDER BY line_no", ("i", i))) if (!missing || r.S("gs1").Trim() == "") o.TryAdd(r.S("code"), (Sp(r.S("d"), r.S("s"), r.S("f")), r.S("gs1"))); } s.Commit(); return o.Select(x => (x.Key, x.Value.Item1, x.Value.Item2)).ToList(); }
        public static int SetGs1(IEnumerable<long> ids, Dictionary<string, string> m)
        { int n = 0; using var s = new Sess(true); foreach (var (c, g0) in m) { string g = g0.Trim(); if (g == "") continue; if (g.Length is not (8 or 12 or 13 or 14) || !g.All(char.IsAsciiDigit)) throw new FinError($"كود GS1 «{g}» للصنف {c} مش سليم (8 أو 12 أو 13 أو 14 رقم)"); foreach (long i in ids) n += s.Exec("UPDATE invoice_lines SET gs1=@g WHERE invoice_id=@i AND code=@c AND COALESCE(gs1,'')<>@g AND EXISTS(SELECT 1 FROM invoices v WHERE v.id=invoice_id AND v.eta_status NOT IN('Valid','Submitted',@q,@w))", ("g", g), ("i", i), ("c", c), ("q", Queued), ("w", Working)); s.Exec("UPDATE items SET gs1=@g WHERE code=@c", ("g", g), ("c", c)); } s.Commit(); if (n > 0) Audit("تعديل GS1 في فواتير", $"{n} سطر", "", Session.Name); return n; }
        /// <summary>أرقام الشاشة من سجل الإرسال الموحّد (eta_dashboard).</summary>
        public static Row Dash(string env)
        { using var s = new Sess(); var t = Rs(s, "status kind day:d total:n", "SELECT status,kind,day,total FROM eta_send_log WHERE env=@e AND status NOT IN ('Rejected','Error')", ("e", env)); var d = t.Where(r => r.Dt("day") == Fin.Today).ToList(); double N(string w, params (string, object?)[] p) => s.Num("SELECT COUNT(*) FROM invoices WHERE status=@f AND eta_status IN(" + w + ")", p.Append(("f", "نهائية")).ToArray()); return new() { ["sent"] = (double)t.Count, ["today"] = (double)d.Count, ["value"] = d.Sum(r => r.D("total")), ["local"] = (double)d.Count(r => r.S("kind") == "local"), ["export"] = (double)d.Count(r => r.S("kind") == "export"), ["submitted"] = (double)t.Count(r => r.S("status") == "Submitted"), ["valid"] = (double)t.Count(r => r.S("status") == "Valid"), ["pending"] = N("'',@q,@w", ("q", Queued), ("w", Working)), ["rejected"] = N("'Invalid','Rejected','Error'") }; }
    }
}
