using Avalonia.Controls;
using VeneziaErp.Data;
using Tr = VeneziaErp.Data.Fin.Tr;
using Wh = VeneziaErp.Data.Fin.Wh;

namespace VeneziaErp;

/// <summary>طلبات التحويل من وإلى مخزن التصدير: المخزن يطلب، والمحلي والتصدير يوافقوا.</summary>
public partial class MainWindow
{
    async Task TrList(bool news)
    {
        while (true)
        {
            var l = news ? Tr.News() : Tr.Log(); if (l.Count == 0) { if (!news) Say("مفيش طلبات تحويل"); return; } Form f = null!; bool again = false;
            f = new Form(news ? "طلبات تحويل بين المخازن" : "طلبات التحويل (آخر 60 يوم)", 1240, "✓ اطّلعت", news ? () => { Tr.Seen(l); return Task.CompletedTask; } : null, "بعدين");
            var map = new Dictionary<string[], Row>(); var t = new FilterTable(new[] { ("الطلب", 60), ("الحالة", 150), ("من ← إلى", 175), ("الوقت", 120), ("الأصناف (كرتونة)", 180), ("الإجمالي", 70), ("السبب", 130), ("طلبه", 75), ("المبيعات المحلية", 115), ("التصدير", 115) }.Select(x => new FilterTable.Col(x.Item1, x.Item2)).ToList()) { Height = Math.Min(430, 130 + 38 * l.Count), ShowSearch = !news };
            foreach (var r in l) map[new[] { r.S("number"), r.S("status") + (r.S("reason") != "" ? $": {r.S("reason")}" : ""), $"{r.S("wf").Replace("مخزن ", "")} ← {r.S("wt").Replace("مخزن ", "")}", r["at"] is DateTime d ? d.ToString("dd/MM HH:mm") : "", r.S("items"), Ui.Qty3(r.D("boxes")), r.S("notes"), r.S("user"), Tr.Side(r, "loc"), Tr.Side(r, "exp") }] = r; t.SetData(map.Keys.ToList()); f.Body.Children.Add(t);
            var er = Ui.Text("", 13, "#B91C1C", true); Row? Cur() { var r = t.SelectedRow is { } c && map.TryGetValue(c, out var x) ? x : l.Count == 1 ? l[0] : null; er.Text = r == null ? "دوس على الطلب من الجدول الأول" : ""; return r; }
            var bar = new WrapPanel(); void B(string s, string k, Func<Row, Task> a) { var b = Ui.Btn(s, k, async () => { if (Cur() is { } r) try { await a(r); } catch (FinError e) { er.Text = e.Message; } }); b.Margin = new Avalonia.Thickness(0, 0, 8, 6); bar.Children.Add(b); } void Re() { again = true; f.Close(); }
            async Task Go(Row r, bool loc) { bool go = Tr.Approve(r.L("id"), loc, Session.Name); if (go) { Say($"الطلب {r.S("number")} اتوافق عليه من القسمين والرصيد اتحوّل ✓"); Host_()?.Reload(); } Re(); await Task.CompletedTask; }
            async Task Rej(Row r, bool loc) { var x = new Fields(1); x.Text("why", "سبب الرفض *", wide: true); var w = new Form($"رفض التحويل {r.S("number")} — {(loc ? "المبيعات المحلية" : "التصدير")}", 520, "✗ رفض ورجوع للمخزن", () => { Tr.Reject(r.L("id"), loc, x.S("why"), Session.Name); return Task.CompletedTask; }, "رجوع"); w.Body.Children.Add(x); if (await w.Ask(f)) Re(); }
            B("🖨 ورقة التحويل", "", r => { Doc(() => SalesPrint.TransferReq(r.L("id"))); return Task.CompletedTask; });
            if (Tr.CanLoc) { B("✓ المبيعات المحلية: موافق", "green", r => Go(r, true)); B("✗ المحلية: رفض", "danger", r => Rej(r, true)); }
            if (Tr.CanExp) { B("✓ التصدير: موافق", "green", r => Go(r, false)); B("✗ التصدير: رفض", "danger", r => Rej(r, false)); }
            if (Tr.IsStore) { B("✎ تعديل وإعادة إرسال", "", async r => { if (r.S("status") is not (Tr.Wait or Tr.No)) throw new FinError($"الطلب حالته «{r.S("status")}» — ماينفعش يتعدّل"); if (await TrForm(r.L("id"), f)) Re(); }); B("إلغاء الطلب", "", async r => { if (await Ask($"تلغي طلب التحويل {r.S("number")}؟", "إلغاء طلب")) { Tr.Cancel(r.L("id"), Session.Name); Re(); } }); }
            f.Body.Children.Add(bar); f.Body.Children.Add(er); f.Body.Children.Add(Ui.Hint("الرصيد بيتحوّل لما المبيعات المحلية والتصدير يوافقوا الاتنين — بأي ترتيب. لو اترفض بيرجع للمخزن بالسبب.")); await ShowForm(f); Bell(); if (!again) return;
        }
    }
    /// <summary>طلب تحويل بكذا صنف (المخزن). بيرجّع true لو اتحفظ.</summary>
    async Task<bool> TrForm(long id = 0, Window? owner = null)
    {
        var whs = Wh.All(true); var names = whs.Select(w => w.S("name")).ToList(); var old = id != 0 ? Tr.Get(id) : null; var lines = old == null ? new List<Tr.Ln>() : Tr.Lines(id).Select(l => new Tr.Ln(l.L("item_id"), l.S("code"), l.S("name"), l.D("boxes"))).ToList(); long W(string n) => whs.FirstOrDefault(w => w.S("name") == n)?.L("id") ?? 0;
        var f = new Fields(2); f.Combo("from", "من مخزن *", () => names, old?.S("wf") ?? ""); f.Combo("to", "إلى مخزن *", () => names, old?.S("wt") ?? ""); ItemCombo(f); f.Money("boxes", "الكراتين", fmt: "0.###"); var why = new TextBox { Text = old?.S("notes") ?? "", Watermark = "سبب التحويل * (باقي تصدير، نقص في المحلي، ...)" };
        var bl = Ui.Text("", 13.5, "#0F766E", true); var er = Ui.Text("", 13, "#B91C1C", true); var t = new FilterTable(new[] { ("الكود", 140), ("الصنف", 330), ("الكراتين", 110), ("رصيد المصدر", 130), ("رصيد الهدف", 130) }.Select(x => new FilterTable.Col(x.Item1, x.Item2)).ToList()) { Height = 220, ShowSearch = false };
        void Show() { long a = W(f.S("from")), b = W(f.S("to")); t.SetData(lines.Select(l => new[] { l.Code, Tr.Desc(l.Item), Ui.Qty3(l.Boxes), a == 0 ? "" : Ui.Qty3(Wh.Bal(l.Item, a)), b == 0 ? "" : Ui.Qty3(Wh.Bal(l.Item, b)) }).ToList()); }
        void Bl() { er.Text = ""; try { var it = Wh.Item(f.S("item")); bl.Text = string.Join("     ·     ", new[] { f.S("from"), f.S("to") }.Where(n => W(n) != 0).Select(n => $"رصيد {n}: {Ui.Qty3(Wh.Bal(it.Id, W(n)))}")); } catch (FinError) { bl.Text = ""; } }
        void Add() { try { Ui.CheckNums(f); var it = Wh.Item(f.S("item")); double n = f.N("boxes"); if (n <= 0) throw new FinError("اكتب عدد الكراتين"); long a = W(f.S("from")); if (a == 0) throw new FinError("اختار المخزن المصدر الأول"); double b = Wh.Bal(it.Id, a); if (n > b + 1e-4) throw new FinError($"رصيد الصنف {it.Code} في {f.S("from")} {Ui.Qty3(b)} كرتونة بس"); lines.RemoveAll(l => l.Item == it.Id); lines.Add(new(it.Id, it.Code, it.Name, n)); ((Ui.Combo)f.Ctl["item"]).Value = ""; ((NumericUpDown)f.Ctl["boxes"]).Value = 0; bl.Text = ""; er.Text = ""; Show(); } catch (FinError e) { er.Text = e.Message; } }
        foreach (var k in new[] { "from", "to" }) ((Ui.Combo)f.Ctl[k]).Changed += () => { Bl(); Show(); }; ((Ui.Combo)f.Ctl["item"]).Changed += Bl; Func<string>? doc = null; string msg = "";
        var d = new Form(id == 0 ? "تحويل بين المخازن" : $"تعديل طلب التحويل {old!.S("number")}", 960, "↔ تسجيل التحويل", () =>
        {
            if (f.S("item") != "" && f.N("boxes") > 0) { Add(); if (er.Text != "") throw new FinError(er.Text!); }      // آخر صنف مكتوب ومتداسش عليه «إضافة»
            long a = W(f.S("from")), b = W(f.S("to")); if (a == 0 || b == 0) throw new FinError("اختار المخزن المصدر والهدف"); if (lines.Count == 0) throw new FinError("ضيف صنف واحد على الأقل");
            if (Tr.Needs(a, b)) { var r = Tr.Save(id, a, b, lines, why.Text ?? "", Session.Name); doc = () => SalesPrint.TransferReq(r.Id); msg = $"اتسجّل الطلب {r.Number} ✓\nالرصيد هيتحوّل لما المبيعات المحلية والتصدير يوافقوا."; }
            else { if (id != 0) throw new FinError("الطلب ده لازم يفضل فيه مخزن التصدير — لو مش محتاجه الغيه واعمل تحويل عادي"); var bf = lines.ToDictionary(l => l.Item, l => (Wh.Bal(l.Item, a), Wh.Bal(l.Item, b))); Wh.TransferAll(lines, a, b, Session.Name, why.Text ?? ""); string fn = f.S("from"), tn = f.S("to"), nt = why.Text ?? ""; doc = () => SalesPrint.Transfer(lines, fn, tn, bf, nt); msg = "اتعمل التحويل ✓"; }
            return Task.CompletedTask;
        });
        var add = Ui.Btn("➕ إضافة الصنف", "green", Add); var del = Ui.Btn("شيل السطر المحدد", "", () => { if (t.SelectedRow is { } r) { lines.RemoveAll(l => l.Code == r[0]); Show(); } }); var bar = new WrapPanel(); foreach (var x in new Control[] { add, del, bl }) { x.Margin = new Avalonia.Thickness(0, 0, 10, 0); bar.Children.Add(x); }
        d.Body.Children.Add(f); d.Body.Children.Add(bar); d.Body.Children.Add(er); d.Body.Children.Add(t); d.Body.Children.Add(why); d.Body.Children.Add(Ui.Hint("التحويل من أو إلى مخزن التصدير بيستنى موافقة المبيعات المحلية والتصدير قبل ما الرصيد يتحرك.")); Show();
        bool ok = owner == null ? await ShowForm(d) : await d.Ask(owner); if (!ok) return false; Bell(); if (doc != null && await ConfirmAsync("تم", msg + "\n\nتطبع ورقة التحويل دلوقتي؟", "طباعة", "مش دلوقتي", "#0F766E")) Doc(doc); return true;
    }
}
