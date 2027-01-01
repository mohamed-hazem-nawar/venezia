using Avalonia.Controls;
using VeneziaErp.Data;
using Sa = VeneziaErp.Data.Fin.Sa;

namespace VeneziaErp;

/// <summary>تعديلات كميات الفواتير: كشف واحد للمخزن والمراجع والمدير، ونافذة «راحت فين» قبل الاعتماد.</summary>
public partial class MainWindow
{
    Button QtyBtn() => Ui.Btn("🔁 تعديلات الكميات", "", () => Safe(() => QtyForm(Sa.QtyLog(), false)));
    /// <summary>news: مفتوحة من الجرس — زرار «اطّلعت» بيشيل التنبيه.</summary>
    async Task QtyForm(List<Row> l, bool news)
    {
        if (l.Count == 0) { Say("مفيش كميات اتعدّلت في آخر 60 يوم"); return; } bool adm = Session.Current?.IsAdmin == true, st = Session.Has("warehouse_issue", "delivery_review"); Form f = null!; Row? again = null;
        f = new Form(news ? "🔔 كميات اتعدّلت في فواتير" : "🔁 تعديلات كميات الفواتير (آخر 60 يوم)", 1240, "✓ اطّلعت", news ? () => { Sa.QtySeen(l); return Task.CompletedTask; } : null, "بعدين");
        var map = new Dictionary<string[], Row>(); var t = new FilterTable(new[] { ("الوقت", 125), ("الإذن", 75), ("الفاتورة", 75), ("العميل", 150), ("الكود", 115), ("كانت", 65), ("بقت", 65), ("الفرق", 65), ("مين عدّل", 90), ("السبب", 150), ("المخزن", 150), ("المدير", 130) }.Select(x => new FilterTable.Col(x.Item1, x.Item2)).ToList()) { Height = Math.Min(430, 130 + 38 * l.Count), ShowSearch = !news };
        foreach (var r in l) map[new[] { r["at"] is DateTime d ? d.ToString("dd/MM/yyyy HH:mm") : "", r.S("delivery"), r.S("invoice"), r.S("customer"), r.S("code"), Ui.Qty3(r.D("old")), Ui.Qty3(r.D("new")), (r.D("new") > r.D("old") ? "+" : "") + Ui.Qty3(r.D("new") - r.D("old")), r.S("user"), r.S("reason"), Sa.StText(r), Sa.MgrText(r) }] = r; t.SetData(map.Keys.ToList()); f.Body.Children.Add(t);
        var er = Ui.Text("", 13, "#B91C1C", true); Row? Cur() { var r = t.SelectedRow is { } c && map.TryGetValue(c, out var x) ? x : l.Select(z => z.L("delivery_id")).Distinct().Count() == 1 ? l[0] : null; er.Text = r == null ? "دوس على سطر من الجدول الأول" : ""; return r; } var bar = new WrapPanel(); void B(string s, string k, Func<Row, Task> a) { var b = Ui.Btn(s, k, async () => { if (Cur() is { } r) try { await a(r); } catch (FinError e) { er.Text = e.Message; } }); b.Margin = new Avalonia.Thickness(0, 0, 8, 6); bar.Children.Add(b); }
        B("🖨 ورقة التعديل", "", r => { Doc(() => SalesPrint.QtyPaper(r.L("delivery_id"))); return Task.CompletedTask; });
        if (st) B("📦 تأكيد الكمية (المخزن — اختياري)", "amber", async r => { if (Sa.QtyPending(new[] { r.L("delivery_id") }).Count == 0) throw new FinError("التعديل ده متأكد خلاص"); if (await SettleForm(new() { r.L("delivery_id") }, f)) { again = r; f.Close(); } });
        if (adm) { B("✓ المدير: موافق", "green", r => { Sa.QtyManager(new[] { r.L("delivery_id") }, true, "", Session.Name); again = r; f.Close(); return Task.CompletedTask; }); B("✗ المدير: رفض", "danger", async r => { var x = new Fields(1); x.Text("why", "سبب الرفض *", wide: true); var w = new Form($"رفض تعديل الكمية — إذن {r.S("delivery")}", 520, "✗ رفض ورجوع للمبيعات", () => { Sa.QtyManager(new[] { r.L("delivery_id") }, false, x.S("why"), Session.Name); return Task.CompletedTask; }, "رجوع"); w.Body.Children.Add(x); if (await w.Ask(f)) { again = r; f.Close(); } }); }
        f.Body.Children.Add(bar); f.Body.Children.Add(er); f.Body.Children.Add(Ui.Hint("الفاتورة اللي كميتها اتعدّلت بتبقى نهائية لما المراجع والمدير يوافقوا الاتنين — بأي ترتيب. رد المخزن اختياري: لو ماردش، المراجع بيحدد وهو بيعتمد.")); await ShowForm(f); Bell(); if (again == null) return; Host_()?.Reload(); var n = news ? Sa.QtyNews() : Sa.QtyLog(); if (n.Count > 0) await QtyForm(n, news);
    }
    /// <summary>كل كمية اتعدّلت في الإذون دي: الناقص راح فين. true = اتأكدت كلها.</summary>
    async Task<bool> SettleForm(List<long> ids, Window owner)
    {
        var l = Sa.QtyPending(ids); if (l.Count == 0) return true; var f = new Fields(1); const string no = "— اختار الناقص راح فين —";
        foreach (var r in l) { string h = $"إذن {r.S("delivery")} — {r.S("code")} {r.S("name")}: كانت {Ui.Qty3(r.D("old"))} بقت {Ui.Qty3(r.D("new"))} كرتونة  ({r.S("user")}: {r.S("reason")})"; if (r.D("new") < r.D("old")) f.Select($"p{r.L("id")}", h, new[] { no, Sa.PlStock, Sa.PlLost }, no); else f.Add($"p{r.L("id")}", h, Ui.Text($"زيادة {Ui.Qty3(r.D("new") - r.D("old"))} كرتونة — هتتخصم من الرصيد", 13.5, "#B45309", true), () => ""); }
        var w = new Form("كميات اتعدّلت بعد الصرف", 760, "✓ تأكيد", () => { Sa.QtySettle(ids, l.Where(r => r.D("new") < r.D("old")).ToDictionary(r => r.L("id"), r => f.S($"p{r.L("id")}")), Session.Name); return Task.CompletedTask; }, "رجوع"); w.Body.Children.Add(f); w.Body.Children.Add(Ui.Hint("سليمة: ترجع للرصيد. ضاعت: الرصيد مايزيدش. وفي الحالتين الناقص بيفضل باقي في التصريح: يتصرف بإذن جديد أو يتقفل.")); return await w.Ask(owner);
    }
}
