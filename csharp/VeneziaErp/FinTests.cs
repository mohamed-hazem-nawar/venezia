using System.Text.Encodings.Web;
using System.Text.Json;
using VeneziaErp.Data;

namespace VeneziaErp;

/// <summary>
/// اختبار مطابقة المالية: نفس العمليات بتتنفذ من بايثون ومن السي شارب على قاعدتين متطابقتين، ونفس التقارير بتطلع JSON من الاتنين وتتقارن.
/// --finops db ops.json  ينفّذ العمليات | --findump db out.json  يطلّع كل التقارير | --fincols schema.sql  يتأكد من أعمدة SQL Server
/// </summary>
static class FinTests
{
    /// <summary>استرجاع كل المحذوفات بالسي شارب من قاعدة كتبها بايثون (للمقارنة)، وبعدها مسح جديد يرجّعه بايثون.</summary>
    public static void TrashAll(string db)
    {
        Db.SetDbPath(db); foreach (var r in Fin.Trash.Rows()) { Fin.Trash.Preview(r.L("id")); } var ids = Fin.Trash.Rows().OrderBy(r => r.L("id")).Select(r => r.L("id")).ToList(); var (ok, bad) = Fin.Trash.RestoreMany(ids, "admin"); Console.WriteLine(JsonSerializer.Serialize(new { ok, bad }, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        var acc = Db.AccountTree().First(a => a.Subs.Count > 0); Db.DeleteAccount(acc.Id); Fin.CancelPayment(Fin.PaymentByNumber("RC-1")!.L("id"), "من السي شارب", "admin");
    }

    /// <summary>استيراد ملف فعلي + نموذج + تصدير، للمقارنة ببايثون.</summary>
    public static void Import(string db, string what, string file, string kind)
    {
        Db.SetDbPath(db); Fin.ImpResult Go(bool apply) => what == "suppliers" ? Fin.ImportSuppliers(file, apply) : what == "purchases" ? Fin.ImportPurchases(file, apply, kind) : Fin.ImportPayments(file, apply, kind == "-" ? "" : kind);
        var a = Go(false); var b = Go(true); if (a.New != b.New || a.Updated != b.Updated) throw new Exception("المعاينة غير الحفظ"); Console.WriteLine(JsonSerializer.Serialize(new { b.New, b.Updated, b.Errors }, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        Fin.ExportXlsx(file + ".out.xlsx", "كشف/تجربة", new[] { "الاسم", "المبلغ" }, new() { new[] { "أ", "1,234.50" }, new[] { "ب", "-5.00" } }, new[] { false, true }); Fin.SaveTemplate(file + ".tpl.xlsx", "تجربة", new[] { "اسم العميل", "الحالة" }, new object[] { "س", "نشط" }, new[] { "ملاحظة" }, new() { ["الحالة"] = new[] { "نشط", "معطل" } });
    }

    static DateOnly? D(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? DateOnly.Parse(v.GetString()!) : null;
    static string S(JsonElement e, string k, string def = "") => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : def;
    static double N(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
    static long I(JsonElement e, string k) => (long)N(e, k);
    static List<Fin.Route> Rt(JsonElement e) => e.TryGetProperty("routing", out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(l => new Fin.Route(S(l, "main"), S(l, "sub"), N(l, "amount"), N(l, "discount"), N(l, "net"), S(l, "notes"))).ToList() : new();

    static string Run(JsonElement o)
    {
        const string u = "admin";
        switch (S(o, "op"))
        {
            case "payment": return Fin.AddPayment(I(o, "cust"), N(o, "amount"), u, D(o, "date"), S(o, "method"), S(o, "ref"), S(o, "bank"), D(o, "due"), S(o, "notes"));
            case "cash": return Fin.AddCash(S(o, "dir"), N(o, "amount"), S(o, "reason"), u, D(o, "date"), S(o, "ref"), S(o, "account"), Rt(o));
            case "expense": return Fin.AddExpense(S(o, "category"), N(o, "amount"), u, D(o, "date"), S(o, "method"), S(o, "ref"), S(o, "notes"), S(o, "account"), Rt(o));
            case "approve": return Fin.ApproveExpense(I(o, "id"), u, N(o, "on") == 1);
            case "delete": return Fin.SoftDeleteExpense(I(o, "id"), S(o, "reason"), u);
            case "restore": return Fin.RestoreExpense(I(o, "id"), u);
            case "bank": return Fin.AddBankDeposit(S(o, "bank"), N(o, "amount"), u, D(o, "date"), S(o, "acc"), S(o, "ref"), S(o, "notes"), S(o, "dir"));
            case "check": Fin.SetCheck(I(o, "id"), S(o, "state"), u, S(o, "reason")); return "ok";
            case "journal": return Fin.AddJournalEntry(S(o, "desc"), o.GetProperty("lines").EnumerateArray().Select(l => new Fin.JLine(S(l, "account"), S(l, "sub"), N(l, "debit"), N(l, "credit"), S(l, "notes"))), u, D(o, "date"));
            case "asset": return Fin.AddAsset(S(o, "name"), N(o, "cost"), (int)N(o, "life"), D(o, "date"), N(o, "salvage"), S(o, "category"), u, S(o, "notes"));
            case "dispose": return Fin.DisposeAsset(I(o, "id"), S(o, "reason"), u);
            case "class": Fin.SetAccountClass(S(o, "name"), S(o, "cls")); return "ok";
            case "supplier": return Fin.SaveSupplier(new() { ["name"] = S(o, "name"), ["tax_id"] = S(o, "tax_id"), ["category"] = S(o, "category") }, N(o, "opening"), true, I(o, "id")).ToString();
            case "purchase": return Fin.AddPurchase(I(o, "sup"), o.GetProperty("lines").EnumerateArray().Select(l => new Fin.PLine(S(l, "code"), S(l, "name"), N(l, "qty"), N(l, "unit_cost"))).ToList(), u, D(o, "date"), S(o, "ref"), "", S(o, "kind"), S(o, "deal"), N(o, "vat"), o.TryGetProperty("wht", out var w) && w.ValueKind == JsonValueKind.Number ? w.GetDouble() : null);
            case "cancelpurchase": return Fin.CancelPurchase(I(o, "id"), S(o, "reason"), u);
            case "paysup": return Fin.PaySupplier(I(o, "sup"), N(o, "amount"), u, D(o, "date"), S(o, "method"));
            default: throw new Exception("op?");
        }
    }
    public static void Ops(string db, string file)
    {
        Db.SetDbPath(db); var cols = new Dictionary<string, string[]>(); Fin.Inserted = (t, c) => cols[t] = c; var log = new List<string>();
        foreach (var o in JsonDocument.Parse(File.ReadAllText(file)).RootElement.EnumerateArray()) { try { log.Add(Run(o)); } catch (FinError e) { log.Add("ERR " + e.Message); } }
        File.WriteAllText(file + ".cs.log", string.Join("\n", log)); File.WriteAllText(file + ".cols.json", JsonSerializer.Serialize(cols)); Console.WriteLine($"ops {log.Count}");
    }
    public static void Dump(string db, string outp)
    {
        Db.SetDbPath(db); var o = new SortedDictionary<string, object?>(StringComparer.Ordinal); var T = Fin.Today;
        object L(List<Fin.Line> x) => x.Select(l => new Row { ["account"] = l.Account, ["amount"] = l.Amount });
        var ranges = new (string, DateOnly?, DateOnly?)[] { ("all", null, null), ("m", T.AddDays(-30), T), ("d", T, T), ("old", T.AddDays(-90), T.AddDays(-31)) };
        foreach (var (k, a, b) in ranges)
        {
            foreach (var q in new[] { "", "1", "بنك" })
            {
                string x = $"{k}/{q}/"; o[x + "receipts"] = Fin.CashReceipts(a, b, q); o[x + "expenses"] = Fin.Expenses(a, b, q); o[x + "bank"] = Fin.BankReceipts(a, b, q); o[x + "credit"] = Fin.CreditCashReceipts(a, b, q); o[x + "sales"] = Fin.SalesAccountLedger(a, b, q);
                o[x + "withdraw"] = Fin.CustomerWithdrawals(a, b, q); o[x + "withdraw_all"] = Fin.CustomerWithdrawals(a, b, q, false); o[x + "items"] = Fin.CustomerInvoiceItems(a, b, q); o[x + "journal"] = Fin.JournalList(a, b, q); o[x + "checks"] = Fin.Checks("", a, b, q);
            }
            var tb = Fin.TrialBalance(a, b); o[k + "/trial"] = tb.Rows; o[k + "/trial_tot"] = tb.Totals; foreach (var n in tb.Rows.Select(r => r.S("account"))) o[$"{k}/gl/{n}"] = Fin.GeneralLedger(n, a, b);
            var i = Fin.IncomeStatement(a, b); o[k + "/income"] = new object[] { L(i.Revenues), L(i.Expenses), i.TotalRevenue, i.TotalExpense, i.NetProfit, i.Unclassified }; var s = Fin.BalanceSheet(a, b); o[k + "/sheet"] = new object[] { L(s.Assets), L(s.Liabilities), L(s.Equity), s.TotalAssets, s.TotalLiabilities, s.TotalEquity, s.TotalLiabEquity, s.Balanced, s.Unclassified };
            foreach (var kd in new[] { "خام", "زيوت", "" }) { o[$"{k}/pur/{kd}"] = Fin.Purchases(a, b, kd); var ps = Fin.PurchaseStats(a, b, kd); o[$"{k}/purstat/{kd}"] = new object[] { ps.Count, ps.Base, ps.Vat, ps.Wht, ps.Today }; }
            o[k + "/audit"] = Fin.AuditStats(a, b) is var au ? new[] { au.Total, au.Create, au.Cancel } : null;
            foreach (var sp in Fin.Suppliers()) o[$"{k}/sup/{sp.L("id")}"] = Fin.SupplierStatement(sp.L("id"), a, b);
            foreach (var c in Fin.Customers()) { var st = Fin.CustomerStatement(c.Id, a ?? new DateOnly(2020, 1, 1), b ?? T); o[$"{k}/cust/{c.Id}"] = new object[] { st.Rows, st.Final }; }
        }
        o["cash"] = Fin.CashBalance(); o["ledger"] = Fin.CashLedger(T.AddDays(-45), T); var cs = Fin.ChecksStats(); o["checkstats"] = new object[] { cs.DueAmount, cs.Overdue, cs.Soon }; o["bankbal"] = Fin.BankBalances().Select(b => new object[] { b.Bank, b.Balance }); o["bankmoves"] = Fin.BankMoves(); var cb = Fin.AllCustomerBalances(); o["custbal"] = cb.Rows; o["custbal_tot"] = cb.Totals;
        o["suppliers"] = Fin.Suppliers(); o["assets"] = Fin.Assets(); o["assets_old"] = Fin.Assets(T.AddDays(-400)); o["classes"] = Fin.AccountsWithClass().Select(x => new object[] { x.Account, x.Class, x.Custom }); foreach (var e in Fin.Expenses(includeDeleted: true)) o[$"route/{e.L("id")}"] = Fin.RoutingFor("expense", e.L("id")).Select(r => new object[] { r.Main, r.Sub, r.Amount, r.Discount, r.Net ?? 0, r.Notes });
        for (int y = T.Year - 1; y <= T.Year; y++) { for (int q = 1; q <= 4; q++) { var f = Fin.Form41(y, q); o[$"f41/{y}/{q}"] = new object[] { f.Rows, f.Totals.D("base"), f.Totals.D("tax") }; } for (int m = 1; m <= 12; m++) { var f = Fin.MonthlyPurchases(y, m); o[$"mon/{y}/{m}"] = new object[] { f.Rows, f.Totals.D("base"), f.Totals.D("vat"), f.Totals.D("wht"), f.Totals.D("net") }; } }
        File.WriteAllText(outp, JsonSerializer.Serialize(o, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping })); Console.WriteLine($"dump {o.Count}");
    }
}
