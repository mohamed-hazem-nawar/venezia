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
        List<Row> l, q; try { l = Session.Current == null ? new() : Sa.ItemNews(); q = Sa.QtyNews(); } catch { return; }   // السيرفر واقف: الجرس مايوقفش الشغل
        bool can = Session.Has("export_sales", "permits", "cash_sales", "price_bulk"); int qn = q.Select(r => r.S("batch")).Distinct().Count(); b.IsVisible = can || qn > 0; int n = l.Select(r => r.L("item_id")).Distinct().Count() + qn; b.Content = n > 0 ? $"🔔 {n}" : "🔔"; b.Background = Ui.C(n > 0 ? "#FDE68A" : "#FFFFFF"); b.Foreground = Ui.C(n > 0 ? "#92400E" : "#64748B"); b.BorderBrush = Ui.C(n > 0 ? "#D97706" : "#E3E8EF"); ToolTip.SetTip(b, n > 0 ? (qn > 0 ? $"{qn} طلب/رد تعديل كمية" : "") + (qn > 0 && n > qn ? " · " : "") + (n > qn ? $"{n - qn} صنف اتغيّر" : "") + " — دوس تشوف" : "مفيش تغييرات جديدة في الأصناف");
        long top = l.Count > 0 ? l[0].L("id") : 0; long u = Session.Current?.Id ?? 0; if (top > _bellTop && u == _bellUser && _bellTop > 0 | _bellReady && l[0].S("user") != Session.Name) Say($"🔔 {l[0].S("code")} — {l[0].S("name")}\n{Sa.NewsText(l[0])}"); long qt = q.Count > 0 ? q.Max(r => r.L("id") * 10 + (r.S("status") == Sa.QWait ? 0 : 1)) : 0; if (qt > _qTop && u == _bellUser && _bellReady && q[0].S("status") is var qs && !(qs == Sa.QWait && q[0].S("user") == Session.Name)) Say(qs == Sa.QWait ? $"🔔 طلب تعديل كمية من {q[0].S("user")} — إذن {q[0].S("delivery")}. دوس على الجرس للرد." : $"🔔 المدير رد على طلب إذن {q[0].S("delivery")}: {qs}"); _qTop = Math.Max(u == _bellUser ? _qTop : 0, qt);
        _bellTop = Math.Max(u == _bellUser ? _bellTop : 0, top); _bellUser = u; _bellReady = u != 0;
    }
    bool _bellReady; long _qTop;
    async Task BellForm()
    {
        var qs = Sa.QtyNews().Select(r => r.S("batch")).Distinct().ToList(); foreach (var q in qs) await DecideQty(q, this);
        var l = Sa.ItemNews(); if (l.Count == 0 && qs.Count > 0) return; if (l.Count == 0) { Say("مفيش تغييرات جديدة في الأصناف"); return; } long top = l.Max(r => r.L("id"));
        var f = new Form($"🔔 تغييرات الأصناف ({l.Select(r => r.L("item_id")).Distinct().Count()} صنف)", 1080, "✓ اطّلعت — شيل التلوين", () => { Sa.NewsSeen(top); return Task.CompletedTask; }, "سيبها متلوّنة");
        var t = new FilterTable(new[] { ("الوقت", 135), ("الكود", 130), ("الصنف", 190), ("من", 85), ("المستخدم", 105), ("العملية", 80), ("الخانة", 115), ("كان", 130), ("بقى", 130) }.Select(x => new FilterTable.Col(x.Item1, x.Item2)).ToList()) { Height = Math.Min(430, 130 + 38 * l.Count), ShowSearch = false };
        t.SetData(l.Select(r => new[] { r["at"] is DateTime d ? d.ToString("yyyy-MM-dd HH:mm") : "", r.S("code"), r.S("name"), Sa.SideName(r.S("side")), r.S("user"), r.S("action"), r.S("field"), r.S("old"), r.S("new") }).ToList()); f.Body.Children.Add(t); f.Body.Children.Add(Ui.Hint("الأصناف دي صفوفها متلوّنة أصفر في دليل الأصناف لحد ما تدوس «اطّلعت»."));
        if (await ShowForm(f)) { Bell(); Host_()?.Reload(); }
    }
    FinPage? Host_() => this.FindControl<Panel>("TableHost")?.Children.OfType<FinPage>().FirstOrDefault();
}
