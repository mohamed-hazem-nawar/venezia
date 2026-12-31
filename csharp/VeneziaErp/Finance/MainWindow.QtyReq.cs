using Avalonia.Controls;
using VeneziaErp.Data;
using Sa = VeneziaErp.Data.Fin.Sa;

namespace VeneziaErp;

/// <summary>طلب تعديل كمية بعد الخروج: نافذة الموظف، ونافذة رد المدير من الجرس.</summary>
public partial class MainWindow
{
    static FilterTable QtyTable(List<Row> l) { var t = new FilterTable(new[] { ("الكود", 120), ("الصنف", 200), ("كانت (كرتونة)", 125), ("بقت (كرتونة)", 125), ("الفرق", 90) }.Select(x => new FilterTable.Col(x.Item1, x.Item2)).ToList()) { Height = Math.Min(300, 100 + 38 * l.Count), ShowSearch = false }; t.SetData(l.Select(r => new[] { r.S("code"), r.S("name"), Ui.Qty3(r.D("old")), Ui.Qty3(r.D("new")), Ui.Qty3(r.D("new") - r.D("old")) }).ToList()); return t; }
    /// <summary>الموظف. لو هو المدير نفسه بيروح على الموافقة على طول.</summary>
    public async Task<bool> AskQtyForm(long delivery, Window owner)
    {
        var (d, L) = Sa.Delivery(delivery); string no = Sa.QtyLock(d.S("status")); if (no == "" && Sa.QtyWaiting(delivery)) no = "فيه طلب على الإذن ده مستني رد المدير."; if (no != "") { var x = new Form("تعديل الكمية", 520, "", null); x.Body.Children.Add(Ui.Text(no, 14)); await x.Ask(owner); return false; }
        var f = new Fields(2); foreach (var l in L) f.Text($"l{l.L("id")}", $"{l.S("code")} — {l.S("description")} (اتصرف {Ui.Qty3(l.D("boxes"))} كرتونة)", Ui.Qty3(l.D("boxes")).Replace(",", "")); f.Text("why", "السبب *", "", "مثال: اتحمّل 4 بس", wide: true); string b = "";
        var w = new Form($"✎ طلب تعديل كمية — إذن {d.S("number")} / فاتورة {d.S("invoice")}", 680, "إرسال الطلب للمدير", () => { b = Sa.AskQty(delivery, L.ToDictionary(l => l.L("id"), l => Num(f.S($"l{l.L("id")}"), l.S("code"))), f.S("why"), Session.Name); return Task.CompletedTask; });
        w.Body.Children.Add(Ui.Text("اكتب الكراتين اللي خرجت فعلًا. الفاتورة مش هتتغيّر ولا هتتعتمد غير بعد رد المدير.", 13.5)); w.Body.Children.Add(f); if (!await w.Ask(owner)) return false; Bell(); if (Session.Current?.IsAdmin == true) await DecideQty(b, owner); else { var x = new Form("تم", 440, "", null); x.Body.Children.Add(Ui.Text("الطلب اتبعت للمدير — هيوصلك الرد في الجرس.", 14)); await x.Ask(owner); } return true;
        static double Num(string s, string code) => s.Trim() != "" && s.All(c => char.IsDigit(c) || c is '.' or ',' or '٫') ? Fin.ToNumber(s) : throw new FinError($"الصنف {code}: اكتب عدد الكراتين بالأرقام");
    }
    async Task DecideQty(string batch, Window owner)
    {
        var l = Sa.QtyReqs(batch); if (l.Count == 0) return; var r = l[0]; bool wait = r.S("status") == Sa.QWait; Form? w = null;
        if (!wait)
        {
            w = new Form($"رد المدير: {r.S("status")}", 760, "✓ اطّلعت", () => { Sa.QtySeen(batch); return Task.CompletedTask; }, "بعدين"); w.Body.Children.Add(Ui.Text($"إذن {r.S("delivery")} / فاتورة {r.S("invoice")} — {r.S("customer")}\nالرد من: {r.S("decided_by")}{(r.S("place") != "" ? "\nالكمية الناقصة: " + r.S("place") : "")}{(r.S("note") != "" ? "\nملاحظة: " + r.S("note") : "")}", 14)); w.Body.Children.Add(QtyTable(l)); await w.Ask(owner); Bell(); return;
        }
        var f = new Fields(1); f.Select("pl", "الكمية الناقصة راحت فين؟ (للموافقة)", new[] { "— اختار —", Sa.PlStock, Sa.PlLost }, "— اختار —"); f.Text("note", "ملاحظة (إجباري لو هترفض)", wide: true);
        w = new Form($"طلب تعديل كمية — إذن {r.S("delivery")} / فاتورة {r.S("invoice")}", 760, "✓ موافق", () => { Sa.QtyDecide(batch, true, f.S("pl"), f.S("note"), Session.Name); return Task.CompletedTask; }, "أرد بعدين"); w.Body.Children.Add(Ui.Text($"العميل: {r.S("customer")}   ·   التصريح: {r.S("permit")}\nالطلب من: {r.S("user")}\nالسبب: {r.S("reason")}", 14)); w.Body.Children.Add(QtyTable(l)); w.Body.Children.Add(f); w.Body.Children.Add(Ui.Hint("لو سليمة: ترجع للرصيد. وفي الحالتين التصريح يفضل باقي له الفرق: المخزن يصرفه بإذن جديد، أو تقفلوا الباقي."));
        var er = Ui.Text("", 13, "#B91C1C", true); var no = Ui.Btn("✗ رفض الطلب", "danger", () => { try { Sa.QtyDecide(batch, false, "", f.S("note"), Session.Name); w!.Close(); } catch (FinError e) { er.Text = e.Message; } }); w.Body.Children.Add(er); w.Body.Children.Add(no); await w.Ask(owner); Bell(); Host_()?.Reload();
    }
}
