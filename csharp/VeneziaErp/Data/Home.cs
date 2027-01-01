namespace VeneziaErp.Data;

/// <summary>أرقام صفحة «الرئيسية» والشغل المستني — نقل services.dashboard_stats/sales_series/user_activity_series/recent_invoices و cycle.alerts.</summary>
public static partial class Fin
{
    public static class Home
    {
        const string Done = "نهائية";
        // التصدير بالدولار × سعر صرف فاتورته عشان الأرقام كلها جنيه (البايثون كان بيجمع الدولار على الجنيه)
        const string Egp = "total*CASE WHEN currency='USD' AND rate>0 THEN rate ELSE 1 END";
        public sealed record Stats(double Today, double? Pct, int Inv, int Sent, int Pending, int Cust, int CustDiff, int Low, int LowLimit);
        public static Stats Load()
        {
            var t = Fin.Today; var mon = new DateOnly(t.Year, t.Month, 1); var pm = mon.AddMonths(-1); using var s = new Sess();
            double Tot(DateOnly d) => s.Num($"SELECT COALESCE(SUM({Egp}),0) FROM invoices WHERE status=@s AND kind=@k AND date=@d", ("s", Done), ("k", "sale"), ("d", d)); double a = Tot(t), b = Tot(t.AddDays(-1));
            int Cu(DateOnly x, DateOnly y) => (int)s.Num("SELECT COUNT(DISTINCT customer_id) FROM invoices WHERE status=@s AND kind=@k AND date>=@a AND date<@b", ("s", Done), ("k", "sale"), ("a", x), ("b", y)); int c = Cu(mon, mon.AddMonths(1)), p = Cu(pm, mon);
            int lim = (int)(double.TryParse(Fin.Setting("low_stock", "50"), System.Globalization.CultureInfo.InvariantCulture, out var l) ? l : 50);
            return new(R(a), b != 0 ? (a - b) / b * 100 : null, (int)s.Num("SELECT COUNT(*) FROM invoices WHERE status=@s AND kind=@k AND date=@d", ("s", Done), ("k", "sale"), ("d", t)), (int)s.Num("SELECT COUNT(*) FROM invoices WHERE status=@s AND kind=@k AND date=@d AND eta_status IN ('Valid','Submitted')", ("s", Done), ("k", "sale"), ("d", t)),
                (int)s.Num("SELECT COUNT(*) FROM invoices WHERE eta_status IN (@a,@b)", ("a", Eta.Queued), ("b", Eta.Working)), c, c - p, (int)s.Num("SELECT COUNT(*) FROM (SELECT item_id,warehouse_id FROM stock_moves GROUP BY item_id,warehouse_id HAVING SUM(qty)<@l) x", ("l", lim)), lim);
        }
        /// <summary>سنوي: شهور السنة / ربع سنوي: الأرباع / شهري: أيام الشهر — بعد المرتجعات.</summary>
        public static (string, double)[] Series(string mode)
        {
            var t = Fin.Today; using var s = new Sess(); var l = Rs(s, "d:d kind v:n", $"SELECT date,kind,{Egp} FROM invoices WHERE status=@s AND date>=@a AND date<=@b", ("s", Done), ("a", new DateOnly(t.Year, 1, 1)), ("b", new DateOnly(t.Year, 12, 31)));
            double Sum(Func<DateOnly, bool> w) => R(l.Where(r => w(r.Dt("d")!.Value)).Sum(r => r.S("kind") == "sale" ? r.D("v") : -r.D("v")));
            return mode == "شهري" ? Enumerable.Range(1, DateTime.DaysInMonth(t.Year, t.Month)).Select(d => (d.ToString(), Sum(x => x.Month == t.Month && x.Day == d))).ToArray() : mode == "ربع سنوي" ? Enumerable.Range(1, 4).Select(q => ($"الربع {q}", Sum(x => (x.Month - 1) / 3 + 1 == q))).ToArray() : Enumerable.Range(1, 12).Select(m => (Hd.ArMonths[m], Sum(x => x.Month == m))).ToArray();
        }
        public static List<Row> Recent(int n = 6) { using var s = new Sess(); return Rs(s, "id:i number cust date:d kind pay total:n status eta cur", "SELECT i.id,i.number,c.name,i.date,i.kind,i.payment,i.total,i.status,i.eta_status,i.currency FROM invoices i LEFT JOIN customers c ON c.id=i.customer_id WHERE i.status<>@d ORDER BY i.date DESC,i.id DESC" + Top(n), ("d", "مسودة")); }
        /// <summary>عدد حركات المستخدم آخر 14 يوم.</summary>
        public static (string, double)[] Activity(string user, int days = 14)
        {
            var a = Fin.Today.AddDays(1 - days); using var s = new Sess(); var l = Rs(s, "at:t", "SELECT at FROM audit_log WHERE username=@u AND at>=@a", ("u", user), ("a", a.ToDateTime(TimeOnly.MinValue)));
            return Enumerable.Range(0, days).Select(i => a.AddDays(i)).Select(d => (d.ToString("MM-dd"), (double)l.Count(r => r["at"] is DateTime t && DateOnly.FromDateTime(t) == d))).ToArray();
        }

        public sealed record Alert(string Title, string Page, string Color, string Icon, int Count);
        /// <summary>الشغل المستني في كل مرحلة — للشاشات اللي المستخدم شايفها بس.</summary>
        public static List<Alert> Alerts(Func<string, bool> sees)
        {
            using var s = new Sess(); int N(string q, params (string, object?)[] p) => (int)s.Num(q, p);
            int P(string ch, string st) => N("SELECT COUNT(*) FROM permits WHERE channel=@c AND status=@s", ("c", ch), ("s", st));
            int D(string ch, string st) => N("SELECT COUNT(*) FROM deliveries d JOIN permits p ON p.id=d.permit_id WHERE p.channel=@c AND d.status=@s", ("c", ch), ("s", st));
            const string Ok = "معتمد", Part = "مصروف جزئي", Wait = "بانتظار الخروج", Out = "خرجت", Iss = "بانتظار إذن التسليم والفاتورة", Fix = "مرتجع للمبيعات للتعديل", Appr = "معتمد للفوترة", Review = "مراجعة إذون تسليم المبيعات آجل", Issue = "إصدار إذن التسليم والفاتورة";
            var l = new (string T, string Pg, string C, string I, Func<int> F)[]
            {
                ("تصاريح آجل مستنية اعتماد الحسابات", "اعتماد تصاريح البيع المحلي", "#D97706", "✔", () => P("local", "بانتظار الاعتماد")),
                ("تصاريح اترفضت ومحتاجة تعديل", "تصاريح مبيعات آجل", "#DC2626", "📝", () => P("local", "مرفوض")),
                ("تصاريح معتمدة مستنية صرف من المخزن", "إذون تسليم مبيعات محلي", "#0D9488", "🚚", () => P("local", Ok) + P("local", Part) + P("cash", Ok) + P("cash", Part)),
                ("إذون صرف مستنية المبيعات تطلّع إذن التسليم والفاتورة", Issue, "#0F766E", "🧾", () => D("local", Iss)),
                ("إذون صرف نقدي مستنية إذن التسليم والفاتورة", Issue + " نقدي", "#16A34A", "🧾", () => D("cash", Iss)),
                ("فواتير راجعة من المراجعة للتعديل", Issue, "#DC2626", "✏️", () => D("local", Fix) + D("cash", Fix)),
                ("تصاريح تصدير مستنية إذن CPS", "إذون مخزن التصدير (CPS)", "#2563EB", "🌍", () => P("export", Ok) + P("export", Part)),
                ("عربيات مستنية خروج من البوابة", "اعتماد خروج الشحنات", "#B91C1C", "🚧", () => D("local", Wait) + D("cash", Wait) + D("export", Wait)),
                ("إذون آجل خرجت ومستنية مراجعة", Review, "#7C3AED", "🔍", () => D("local", Out)),
                ("إذون نقدي خرجت ومستنية مراجعة", "مراجعة وفوترة النقدي", "#16A34A", "🔍", () => D("cash", Out)),
                ("إذون معتمدة مستنية إصدار فاتورة", Review, "#3730A3", "🧾", () => D("local", Appr) + D("cash", Appr)),
                ("شحنات تصدير مستنية إذن التسليم والفاتورة", "مراجعة وفوترة التصدير", "#1D4ED8", "🧾", () => D("export", Iss)),
                ("أصناف ناقصة باركود GS1", "دليل أصناف المبيعات (GS1)", "#DC2626", "🏷", () => N("SELECT COUNT(*) FROM items WHERE active=1 AND (gs1 IS NULL OR " + (Db.IsMssql ? "LEN" : "LENGTH") + "(gs1)<8)")),
                ("أصناف رصيدها قل عن حد الطلب", "مخزن الإنتاج التام", "#EA580C", "📦", () => N("SELECT COUNT(*) FROM items i LEFT JOIN (SELECT item_id,SUM(qty) q FROM stock_moves GROUP BY item_id) m ON m.item_id=i.id WHERE i.active=1 AND i.min_stock>0 AND COALESCE(m.q,0)<i.min_stock")),
                ("شيكات قرّب ميعاد استحقاقها", "وارد الشيكات (أوراق القبض)", "#7C3AED", "💳", () => N("SELECT COUNT(*) FROM payments WHERE method=@m AND status=@s AND (check_state IS NULL OR check_state='' OR check_state=@c) AND due_date<=@d", ("m", "شيك"), ("s", "مسجل"), ("c", "تحت التحصيل"), ("d", Fin.Today.AddDays(7)))),
                ("فواتير اترفضت من الضرائب — شوف «ملاحظات الرد» وابعتها تاني", "الفواتير الإلكترونية", "#DC2626", "⛔", () => N("SELECT COUNT(*) FROM invoices WHERE status=@s AND eta_status IN ('Rejected','Invalid','Error')", ("s", Done))),
                ("فواتير نهائية من أيام فاتت لسه متبعتتش للضرائب", "الفواتير الإلكترونية", "#DC2626", "📤", () => N("SELECT COUNT(*) FROM invoices WHERE status=@s AND date<@d AND (eta_status IS NULL OR eta_status='')", ("s", Done), ("d", Fin.Today))),
                ("فواتير تصدير خرجت ومستنية مراجعة المالية", "مراجعة التصدير (المالية)", "#0E7490", "🔍", () => N("SELECT COUNT(*) FROM deliveries d JOIN permits p ON p.id=d.permit_id WHERE p.channel='export' AND d.status=@s AND (d.reviewed_by IS NULL OR d.reviewed_by='')", ("s", "تمت الفوترة"))),
            };
            AlertPages = l.Select(x => x.Pg).ToArray(); return l.Where(x => sees(x.Pg)).Select(x => new Alert(x.T, x.Pg, x.C, x.I, x.F())).Where(x => x.Count > 0).ToList();
        }
        public static string[] AlertPages = Array.Empty<string>();
    }
}
