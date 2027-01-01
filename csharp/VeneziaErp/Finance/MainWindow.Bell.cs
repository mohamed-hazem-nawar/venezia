using Avalonia.Controls;
using Avalonia.Threading;
using VeneziaErp.Data;
using Sa = VeneziaErp.Data.Fin.Sa;

namespace VeneziaErp;

/// <summary>جرس تغييرات الأصناف بين المبيعات والتصدير: بيتحدّث كل دقيقة ومع فتح أي شاشة.</summary>
public partial class MainWindow
{
    DispatcherTimer? _bellT; long _bellTop; long _bellUser;
    public void Bell()
    {
        var b = this.FindControl<Button>("BellBtn"); if (b == null) return; if (_bellT == null) { b.Click += (_, _) => Safe(BellForm); _bellT = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) }; _bellT.Tick += (_, _) => Bell(); _bellT.Start(); }
        List<Row> l, q, tr, cu; try { cu = Sa.CustNews(); tr = Fin.Tr.News(); l = Session.Current == null ? new() : Sa.ItemNews(); q = Sa.QtyNews(); } catch { return; }   // السيرفر واقف: الجرس مايوقفش الشغل
        bool can = Session.Has("export_sales", "permits", "cash_sales", "price_bulk"); int qn = q.Select(r => r.L("delivery_id")).Distinct().Count(); b.IsVisible = can || qn + tr.Count + cu.Count > 0; int cn = cu.Select(r => r.L("customer_id")).Distinct().Count(), n = l.Select(r => r.L("item_id")).Distinct().Count() + qn + tr.Count + cn; b.Content = n > 0 ? $"🔔 {n}" : "🔔"; b.Background = Ui.C(n > 0 ? "#FDE68A" : "#FFFFFF"); b.Foreground = Ui.C(n > 0 ? "#92400E" : "#64748B"); b.BorderBrush = Ui.C(n > 0 ? "#D97706" : "#E3E8EF"); ToolTip.SetTip(b, n > 0 ? string.Join(" · ", new[] { tr.Count > 0 ? $"{tr.Count} طلب تحويل بين المخازن" : "", qn > 0 ? $"{qn} إذن كميته اتعدّلت" : "", cn > 0 ? $"{cn} عميل بياناته اتعدّلت" : "", n > qn + tr.Count + cn ? $"{n - qn - tr.Count - cn} صنف اتغيّر" : "" }.Where(x => x != "")) + " — دوس تشوف" : "مفيش تغييرات جديدة");
        long ct = cu.Count > 0 ? cu[0].L("id") : 0; if (ct > _cTop && (Session.Current?.Id ?? 0) == _bellUser && _bellReady) Say($"🔔 العميل {cu[0].S("name")}\n{Sa.CustNewsText(cu[0])}"); _cTop = Math.Max((Session.Current?.Id ?? 0) == _bellUser ? _cTop : 0, ct);
        long top = l.Count > 0 ? l[0].L("id") : 0; long u = Session.Current?.Id ?? 0; if (top > _bellTop && u == _bellUser && _bellTop > 0 | _bellReady && l[0].S("user") != Session.Name) Say($"🔔 {l[0].S("code")} — {l[0].S("name")}\n{Sa.NewsText(l[0])}"); long qt = q.Count > 0 ? q.Max(r => r.L("id") * 10 + (r.S("mgr") is "ok" or "no" ? 1 : 0)) : 0; if (qt > _qTop && u == _bellUser && _bellReady && q[0] is var z && z.S("user") is var zu) Say(zu != Session.Name ? $"🔔 {zu} عدّل كمية الفاتورة {z.S("invoice")} (إذن {z.S("delivery")}): {z.S("code")} من {Ui.Qty3(z.D("old"))} لـ {Ui.Qty3(z.D("new"))}. دوس على الجرس." : $"🔔 المدير رد على تعديل الفاتورة {z.S("invoice")}: {Sa.MgrText(z)}"); _qTop = Math.Max(u == _bellUser ? _qTop : 0, qt);
        long tt = tr.Count > 0 ? tr.Max(r => r.L("id") * 10 + (r.S("status") == Fin.Tr.Wait ? 0 : 1)) : 0; if (tt > _tTop && u == _bellUser && _bellReady) { var y = tr[0]; Say(y.S("status") == Fin.Tr.Wait ? $"🔔 طلب تحويل {y.S("number")} من {y.S("wf")} لـ {y.S("wt")} مستني موافقتك. دوس على الجرس." : $"🔔 طلب التحويل {y.S("number")}: {y.S("status")}{(y.S("reason") != "" ? $" — {y.S("reason")}" : " ✓")}"); } _tTop = Math.Max(u == _bellUser ? _tTop : 0, tt);
        _bellTop = Math.Max(u == _bellUser ? _bellTop : 0, top); _bellUser = u; _bellReady = u != 0;
    }
    bool _bellReady; long _qTop, _tTop, _cTop;
    async Task BellForm()
    {
        int trn = Fin.Tr.News().Count; if (trn > 0) await TrList(true);
        var qs = Sa.QtyNews(); if (qs.Count > 0) await QtyForm(qs, true);
        int cun = Sa.CustNews().Count; if (cun > 0) await CustChanges(true);
        var l = Sa.ItemNews(); if (l.Count == 0 && qs.Count + trn + cun > 0) return; if (l.Count == 0) { Say("مفيش تغييرات جديدة"); return; } long top = l.Max(r => r.L("id"));
        var f = new Form($"🔔 تغييرات الأصناف ({l.Select(r => r.L("item_id")).Distinct().Count()} صنف)", 1080, "✓ اطّلعت — شيل التلوين", () => { Sa.NewsSeen(top); return Task.CompletedTask; }, "سيبها متلوّنة");
        var t = new FilterTable(new[] { ("الوقت", 135), ("الكود", 130), ("الصنف", 190), ("من", 85), ("المستخدم", 105), ("العملية", 80), ("الخانة", 115), ("كان", 130), ("بقى", 130) }.Select(x => new FilterTable.Col(x.Item1, x.Item2)).ToList()) { Height = Math.Min(430, 130 + 38 * l.Count), ShowSearch = false };
        t.SetData(l.Select(r => new[] { r["at"] is DateTime d ? d.ToString("dd/MM/yyyy HH:mm") : "", r.S("code"), r.S("name"), Sa.SideName(r.S("side")), r.S("user"), r.S("action"), r.S("field"), r.S("old"), r.S("new") }).ToList()); f.Body.Children.Add(t); f.Body.Children.Add(Ui.Hint("الأصناف دي صفوفها متلوّنة أصفر في دليل الأصناف لحد ما تدوس «اطّلعت»."));
        if (await ShowForm(f)) { Bell(); Host_()?.Reload(); }
    }
    /// <summary>تعديلات بيانات العملاء: الجديد للمدير (news) أو السجل كله / سجل عميل واحد.</summary>
    async Task CustChanges(bool news, long id = 0)
    {
        var l = news ? Sa.CustNews() : Sa.CustLog(id); if (l.Count == 0) { Say(id != 0 ? "العميل ده مفيش تعديلات متسجلة عليه" : "مفيش تعديلات متسجلة على العملاء"); return; } long top = l.Max(r => r.L("id"));
        var f = new Form(news ? $"🔔 تعديلات بيانات العملاء ({l.Select(r => r.L("customer_id")).Distinct().Count()} عميل)" : id != 0 ? $"🕘 سجل تعديلات: {l[0].S("name")}" : "🕘 سجل تعديلات العملاء", 1080, news ? "✓ اطّلعت" : "تمام", () => { if (news) Sa.CustSeen(top); return Task.CompletedTask; }, news ? "سيبها لبعدين" : "إغلاق");
        var t = new FilterTable(new[] { ("الوقت", 135), ("العميل", 230), ("المستخدم", 110), ("العملية", 80), ("الخانة", 150), ("كان", 165), ("بقى", 165) }.Select(x => new FilterTable.Col(x.Item1, x.Item2)).ToList()) { Height = Math.Min(430, 130 + 38 * l.Count), ShowSearch = !news };
        t.SetData(l.Select(r => new[] { r["at"] is DateTime d ? d.ToString("dd/MM/yyyy HH:mm") : "", r.S("name"), r.S("user"), r.S("action"), r.S("field"), r.S("old"), r.S("new") }).ToList()); f.Body.Children.Add(t); if (await ShowForm(f) && news) Bell();
    }
    FinPage? Host_() => this.FindControl<Panel>("TableHost")?.Children.OfType<FinPage>().FirstOrDefault();
}
