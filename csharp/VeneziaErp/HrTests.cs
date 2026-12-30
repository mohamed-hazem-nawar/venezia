using System.Text.Encodings.Web;
using System.Text.Json;
using VeneziaErp.Data;

namespace VeneziaErp;

/// <summary>مطابقة أرقام الشؤون بالبايثون: --hrdump db out.json (نفس مفاتيح سكربت البايثون).</summary>
static class HrTests
{
    public static void Dump(string db, string path)
    {
        Db.SetDbPath(db); var T = new DateOnly(2026, 12, 30); int Y = 2026, M = 12; var o = new Dictionary<string, object?>(); var fx = Fin.Hd.Effects[..^1];
        object? G(Row r, string k) => k.StartsWith('#') ? Fin.Hd.C(r, k[1..]) : r.GetValueOrDefault(k) switch { double d => Math.Round(d, 2), DateOnly d => d.ToString("yyyy-MM-dd"), var x => x };
        List<object?[]> P(List<Row> l, string keys, params string[] srt) { var k = keys.Split(' '); var q = l.OrderBy(r => string.Join("\u0001", (srt.Length == 0 ? new[] { "code" } : srt).Select(x => G(r, x)?.ToString())), StringComparer.Ordinal); return q.Select(r => k.SelectMany(x => x == "#" ? fx.Select(f => G(r, "#" + f)) : new[] { G(r, x) }).ToArray()).ToList(); }
        List<Row> L(Row r, string k) => (List<Row>)r[k]!;
        object?[] Q(Row r, string keys) => keys.Split(' ').Select(k => G(r, k)).ToArray();
        foreach (var fac in new[] { "all", "فينيسيا 1" })
        {
            string p = "|" + fac; o["matrix" + p] = P(Fin.Hd.Matrix(Y, M, fac), "code late #"); o["dept" + p] = P(Fin.Hd.DeptSummary(Y, M, fac), "dept total #", "dept"); o["stats" + p] = Q(Fin.Hd.Stats(Y, M, fac), "employees late_total late_emps total");
            o["absence" + p] = P(Fin.Hd.Absence(Y, M, 5, fac), "code absences over days_text"); o["late" + p] = Q(Fin.Hd.LateStats(Y, M, fac), "total late clean b1 b2 b3 b4 min in15"); o["gate" + p] = P(Fin.Hd.GateAttendance(T, "", fac), "code tier status log_in shift"); o["miss" + p] = P(Fin.Hd.CardMiss(new(2026, 12, 1), T, fac), "code date me mx penalty", "code", "date");
            var c = Fin.Hd.Comprehensive(T, fac, "", ""); o["comp" + p] = Q(c.K, "total present absent missions leaves rests").Append(P(c.Rows, "code effect mission late")).ToArray(); var t = Fin.Hd.ThirdShift(Y, M, true, fac); o["third" + p] = new object[] { t.Nights, t.Excluded, t.Avg, P(t.Rows, "code nights hours"), t.Detail.Count };
            var a = Fin.Hd.Alerts(fac); o["alerts" + p] = new object[] { P(a.Pension, "code age pension_age retire_on over"), P(a.Missing, "code gaps"), P(a.Contracts, "code end left"), a.Cards.Count, a.Absence.Count };
            var x = Fin.Hd.Tasqeen(fac); o["tasq" + p] = Q(x, "total aqd bedoon males females deleted avg_age avg_svc n_depts n_jobs nid_bad ins_bad mismatch").Concat(new object[] { P(L(x, "by_factory"), "factory total pct aqd bedoon males females avg_age avg_svc", "factory"), P(L(x, "by_dept"), "dept total pct aqd males n_jobs avg_age avg_svc", "dept"), P(L(x, "by_job"), "job total pct n_depts", "job") }).Concat(new[] { "by_qual", "by_qual_raw", "by_marital", "by_specialty", "by_gov", "by_year", "age_dist", "svc_dist" }.Select(k => (object)P(L(x, k), "name count pct", "name"))).Concat(L(x, "quality").Select(r => (object)Q(r, "ok miss bad"))).ToArray();
            o["ent" + p] = P(Fin.Hd.Entitlements("", fac), "code total shahri");
        }
        var u = Fin.Hd.Turnover(); o["turn"] = Q(u, "active left overall has").Concat(new object[] { P(L(u, "by_year"), "year hired left headcount turnover", "year"), P(L(u, "lv_reason"), "name count pct", "name") }).ToArray(); o["bal"] = P(Fin.Hd.LeaveBalances(""), "code at al ct cl"); o["yb"] = P(Fin.Hd.YearBalances("all", "", Y), "code al cl years age sug reason");
        long e = Fin.Hd.Find("3005"); var sh = Fin.Hd.LeaveSheet(e, Y, true)!; o["sheet"] = Q(sh, "at al cl half").Append(L(sh, "rows").Count).ToArray(); var cy = Fin.Hd.CycleCounts(e, Y, M); o["cyc"] = Q(cy, "present absent late_days late_min exits"); o["agg"] = P(Fin.Hd.PenaltyAgg(Y, M), "code jaza rub ins days tal tz");
        Fin.Hd.ComputeLateness(Y, M); o["calc"] = Q(Fin.Hd.LateStats(Y, M, "all"), "late min"); Fin.Hd.RecomputeDerived(); Fin.Hd.RecomputeTax(); Fin.Hd.ApplyTax(); var (r, f) = Fin.Hd.Income("", "all"); o["inc"] = P(r, "code " + string.Join(" ", f.Select(k => k["key"])));
        Fin.Hd.LinkEffects(Y, M, "all"); Fin.Hd.LinkPenalties(Y, M, false); o["pay"] = P(Fin.Hd.Month(false, Y, M), "code days_absence days_sick no_pay delays admin_penalty talafyat ins_emp gross_net_ins abs_value abs_pen_shamel abs_pen_adaa absence sick admin total_ded net"); o["pay2"] = P(Fin.Hd.Month(false, 2027, 1), "code company_ins zamala net");
        Fin.Hd.EnsureMonth(true, Y, M); using (var s = new Fin.Sess(true)) { s.Exec("UPDATE tamayoz_entries SET tamayoz_fixed=500,tamayoz_prev=employee_id*3.35"); s.Commit(); } Fin.Hd.TzTax(Y, M); Fin.Hd.LinkPenalties(Y, M, true); o["tz"] = P(Fin.Hd.Month(true, Y, M), "code shamel allowance tax penalty_days penalty_amount net");
        File.WriteAllText(path, JsonSerializer.Serialize(o, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }
    /// <summary>--repdump db in.json out.json : نفس تقارير البايثون.</summary>
    public static void Reports(string db, string inp, string path)
    {
        Db.SetDbPath(db); var o = new Dictionary<string, object?>(); foreach (var k in JsonDocument.Parse(File.ReadAllText(inp)).RootElement.EnumerateObject().Select(x => x.Name).Where(x => x.Contains('|'))) { var z = k.Split('|', 2); try { var (h, l, t) = Fin.Adm.Report(z[0], new(2020, 1, 1), new(2026, 12, 31), "", z[1]); o[k] = new object?[] { h, l, t }; } catch (FinError e) { o[k] = e.Message; } }
        o["profit"] = Fin.Adm.Profit(2026).Select(x => new object[] { x.M, x.Rev, x.Cost, x.Net }).ToList(); o["ch"] = Fin.Adm.Channels(2026).Select(x => new object[] { x.Item1, x.Item2 }).ToList(); File.WriteAllText(path, JsonSerializer.Serialize(o, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }
}
