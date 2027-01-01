using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using VeneziaErp.Data;
using Rec = VeneziaErp.Data.Fin.Rec;

namespace VeneziaErp;

/// <summary>معاينة / تعديل / مسح لكل جدول — نقل sales/ui/record_ui.py: اللي مالوش صلاحية بيلاقي الزرار مكانه بس مقفول.</summary>
public partial class MainWindow
{
    static string Lock(string act, string screen) => $"مالكش صلاحية {act} في «{screen}» — المدير بيفتحها من «المستخدمين والصلاحيات»";
    /// <summary>الصف المختار: العناوين + الخلايا + رقم السجل (لو معروف) + جدوله (لو معروف).</summary>
    sealed record Pick(string[] Heads, string[] Cells, long Id, string Table);

    /// <summary>الأزرار التلاتة. perm = اسم الشاشة في الصلاحيات (المخازن: اسم المخزن).</summary>
    List<Button> RecBtns(string screen, Func<Pick?> cur, Func<string> table, Action reload)
    {
        string own = table(); if (own == "") own = Rec.TableOf(screen); var l = new List<Button> { Ui.Btn("👁 معاينة", "", () => Safe(() => RecView(screen, cur()))) };
        if (own == "" && !Rec.HasActs(screen) || own != "" && Rec.Tables.TryGetValue(own, out var sp) && sp.Group == 4) return l;
        foreach (var (text, act, kind) in new[] { ("✏️ تعديل", Rec.EditAct, ""), ("🗑 مسح", Rec.DelAct, "danger") })
        {
            bool ok = Rec.CanAct(screen, act, own); var b = Ui.Btn(ok ? text : "🔒 " + act, ok ? kind : "", () => Safe(() => RecWrite(screen, cur(), table(), act, reload)));
            if (!ok) { b.Foreground = Ui.C("#94A3B8"); b.Background = Ui.C("#F1F5F9"); ToolTip.SetTip(b, Lock(act, screen)); } l.Add(b);
        }
        return l;
    }
    async void Safe(Func<Task> f) { try { await f(); } catch (FinError e) { Say(e.Message); } catch (Exception e) { Say("حصل خطأ ومفيش حاجة اتحفظت: " + e.Message); } }

    Form RecWindow(string kind, string title, List<(string, string)> pairs, List<string> heads, List<string[]> lines, List<string> hist)
    {
        var f = new Form($"معاينة — {kind}", lines.Count > 0 ? 860 : 620, "", null); f.Body.Children.Add(Ui.Banner(kind, title, "#7A1026", Array.Empty<Button>()));
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") }; int i = 0;
        foreach (var (a, b) in pairs) { g.RowDefinitions.Add(new RowDefinition(GridLength.Auto)); var k = Ui.Text(a, 13, "#64748B"); k.Margin = new Thickness(0, 4, 0, 4); var v = new SelectableTextBlock { Text = b, FontSize = 13.5, FontWeight = FontWeight.SemiBold, Foreground = Ui.C("#1C2635"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(24, 4, 0, 4) }; Grid.SetRow(k, i); Grid.SetRow(v, i++); Grid.SetColumn(v, 1); g.Children.Add(k); g.Children.Add(v); }
        f.Body.Children.Add(g); if (lines.Count > 0) { var t = new FilterTable(heads.Select(h => new FilterTable.Col(h, 130)).ToList()) { Height = Math.Min(330, 110 + 38 * lines.Count), ShowSearch = false }; t.SetData(lines); f.Body.Children.Add(t); }
        if (hist.Count > 0) { f.Body.Children.Add(Ui.Text("سجل التعديلات", 14.5, bold: true)); foreach (var h in hist) f.Body.Children.Add(Ui.Text(h, 12.5, "#92400E")); }
        f.Body.Children.Add(Ui.Btn("🖨 طباعة", "", () => Doc(() => FinPrint.Table($"{kind} {title}", "", heads.Count > 0 ? heads.ToArray() : new[] { "البيان", "القيمة" }, heads.Count > 0 ? lines : pairs.Select(p => new[] { p.Item1, p.Item2 }).ToList(), heads.Count > 0 ? pairs : null)))); return f;
    }
    (string Table, long Id)? RecOf(string screen, Pick p) => Rec.Resolve(screen, p.Heads, p.Cells, p.Id, p.Table);
    async Task RecView(string screen, Pick? p)
    {
        if (p == null) { Say("اختار سطر من الجدول الأول."); return; }
        if (RecOf(screen, p) is not { } r) { var pr = p.Heads.Zip(p.Cells, (h, c) => (h, c.Replace("\u200E", ""))).Where(x => x.Item2 != "").ToList(); await ShowForm(RecWindow(screen, pr.FirstOrDefault().Item2 ?? "", pr, new(), new(), new())); return; }
        var i = Rec.Get(r.Table, r.Id); await ShowForm(RecWindow(i.Kind, i.Title, i.Pairs, i.Heads, i.Lines, i.History));
    }
    async Task RecWrite(string screen, Pick? p, string table, string act, Action reload)
    {
        if (table == "-") { Say("السطر ده محسوب من رصيد السنة — عدّله من «✏️ تعديل الرصيد» أو بدوسة دوبل عليه."); return; } if (p == null) { Say("اختار سطر من الجدول الأول."); return; } if (RecOf(screen, p) is not { } r) { Say("الصف ده مجموع أو تقرير — معاينة بس."); return; }
        var i = Rec.Get(r.Table, r.Id); if (!Rec.Writable(screen, r.Table) && r.Table != table) { Say($"السجل ده بيتعدّل ويتمسح من شاشته الأصلية — هنا معاينة بس.\n{i.Kind}: {i.Title}"); return; }
        if (!Rec.CanAct(screen, act, r.Table)) { Say(Lock(act, screen)); return; } string no = act == Rec.EditAct ? i.NoEdit : i.NoRemove; if (no != "") { Say(no); return; }
        if (Rec.NeedPw(r.Table)) { var pf = new Fields(1); pf.Text("p", r.Table == "items" ? "باسورد تعديل الصنف (أو باسوردك)" : "الباسورد", pass: true); var pw = new Form($"{act} {i.Kind} — باسورد", 400, "متابعة", () => Rec.PwOk(r.Table, ((TextBox)pf.Ctl["p"]).Text ?? "") ? Task.CompletedTask : throw new FinError("الباسورد غلط.")); pw.Body.Children.Add(pf); if (!await ShowForm(pw)) return; }
        string msg = "";
        if (act == Rec.EditAct)
        {
            var f = new Fields(i.Fields.Count > 6 ? 2 : 1);
            foreach (var (x, v) in i.Fields)
            {
                string lb = x.Label + (x.Need ? " *" : "");
                if (x.Kind == "bool") f.Check(x.Key, x.Label, v == "1"); else if (x.Kind is "num" or "int") f.Text(x.Key, lb, v); else if (x.Kind == "date") f.Text(x.Key, lb, v, "سنة-شهر-يوم  مثلاً 2026-12-29");
                else if (x.Kind == "long") { var t = f.Text(x.Key, lb, v, wide: true); t.AcceptsReturn = true; t.Height = 70; t.TextWrapping = TextWrapping.Wrap; }
                else if (r.Table == "items" && x.Key is "kind" or "sorting") f.Select(x.Key, lb, (x.Key == "kind" ? Fin.Sa.Kinds() : Fin.Sa.Grades()).Append(v).Where(o => o != "").Distinct(), v);   // النوع والفرز من القايمة — الجديد من فورمة الصنف
                else if (x.Options != null && x.Strict) f.Select(x.Key, lb, x.Options, v); else if (x.Options != null) f.Combo(x.Key, lb, () => x.Options, v); else f.Text(x.Key, lb, v);
            }
            var d = new Form($"✏️ تعديل {i.Kind}", i.Fields.Count > 6 ? 720 : 520, "💾 حفظ التعديل", () => { int n = Rec.Update(r.Table, r.Id, i.Fields.ToDictionary(x => x.F.Key, x => x.F.Kind == "bool" ? f.B(x.F.Key) ? "1" : "0" : f.S(x.F.Key)), Session.Name); msg = n > 0 ? $"اتعدّل {n} خانة ✓" : "مفيش حاجة اتغيّرت"; return Task.CompletedTask; });
            d.Body.Children.Add(Ui.Text(i.Title, 14, "#B45309", true)); d.Body.Children.Add(f); if (i.Group == 3) d.Body.Children.Add(Ui.Hint("المبلغ والكمية مقفولين هنا: مستند متسجّل. لو فيهم غلط ألغي المستند (بينزل «المحذوفات») واعمل واحد صح.")); if (!await ShowForm(d)) return;
        }
        else
        {
            var f = new Fields(1); f.Text("why", "السبب" + (i.Group == 3 ? " *" : ""), wide: true); var d = new Form($"{i.Verb} — {i.Kind}", 520, i.Verb == "إلغاء" ? "✗ إلغاء المستند" : i.Verb, () => { msg = Rec.Remove(r.Table, r.Id, f.S("why"), Session.Name); return Task.CompletedTask; }, "رجوع");
            d.Body.Children.Add(Ui.Text($"{i.Verb} «{i.Title}»؟ هينزل في «المحذوفات» وتقدر ترجّعه.", 14, bold: true)); d.Body.Children.Add(f); if (!await ShowForm(d)) return;
        }
        reload(); Say(msg);
    }

    /// <summary>بيتركّب على أي شاشة FinPage فيها جدول سجلات — أول شريط الأدوات.</summary>
    void AttachRec(FinPage p, string screen)
    {
        if (p.Tables.Count == 0 || p.Tools.Children.Count == 0 || p.NoRec) return;
        Pick? Cur() { var t = p.Active; var c = t.T.CheckedRows.Count == 1 ? t.T.CheckedRows[0] : t.T.SelectedRow; return c != null && t.Map.TryGetValue(c, out var r) ? new(t.Cols.Select(x => x.Title).ToArray(), c.Take(t.Cols.Length).ToArray(), FinPage.IdOf(r), t.RecTable) : null; }
        int i = 0; var mine = p.Tools.Children.OfType<Button>().FirstOrDefault(b => (b.Content as string)?.Trim() == "✏️ تعديل");      // الشاشة ليها نموذج تعديل كامل: هو اللي بيفضل
        foreach (var b in RecBtns(screen, Cur, () => p.Active.RecTable, p.Reload))
        {
            if (mine != null && b.Content is string t && (t.StartsWith("✏️") || t == "🔒 " + Rec.EditAct)) { p.Tools.Children.Remove(mine); if (t.StartsWith("🔒")) { p.Tools.Children.Insert(i++, b); continue; } p.Tools.Children.Insert(i++, mine); continue; }
            if (b.Content is string dl && dl.StartsWith("🗑") && p.Tools.Children.OfType<Button>().Any(x => x.Content is string c && c.StartsWith("🗑") && c != "🗑 مسح")) continue;      // الشاشة ليها حذف جماعي: المسح المفرد على الصف نفسه
            if (b.Content is "👁 معاينة") { var vb = Ui.Btn("👁 معاينة", "", () => { var t = p.Active; var c = t.T.CheckedRows.Count == 1 ? t.T.CheckedRows[0] : t.T.SelectedRow; if (c == null) { Say("اختار سطر من الجدول الأول."); return; } int k = t.T.RowButtons?.FindIndex(x => x.Glyph == "👁") ?? -1; if (k >= 0) t.T.RowButtons![k].Run(c); else Safe(() => RecView(screen, Cur())); }); p.Tools.Children.Insert(i++, vb); continue; }   // نفس نافذة 👁 اللي على الصف
            p.Tools.Children.Insert(i++, b);
        }
        foreach (var t in p.Tables) RowActs(p, t, screen, mine);
    }
    /// <summary>عمود «إجراءات» على كل صف: معاينة، جنبها تعديل، جنبها مسح (وبعدهم أي زرار خاص بالشاشة زي الطباعة).</summary>
    void RowActs(FinPage p, FinPage.Tbl t, string screen, Button? mine)
    {
        string own = t.RecTable != "" ? t.RecTable : t == p.Tables[0] ? Rec.TableOf(screen) : ""; bool main = t == p.Tables[0];
        bool write = own == "-" ? false /* جدول محسوب: سطوره مش سجلات */ : own != "" ? !(Rec.Tables.TryGetValue(own, out var sp) && sp.Group == 4) : main && Rec.HasActs(screen);
        Pick P(string[] c) => new(t.Cols.Select(x => x.Title).ToArray(), c.Take(t.Cols.Length).ToArray(), t.Map.TryGetValue(c, out var r) ? FinPage.IdOf(r) : 0, t.RecTable);
        var l = t.T.RowButtons?.ToList() ?? new(); int v = l.FindIndex(x => x.Glyph == "👁"); if (v < 0) l.Insert(0, ("👁", "#0284C7", "معاينة", c => Safe(() => RecView(screen, P(c))))); else if (v > 0) { var x = l[v]; l.RemoveAt(v); l.Insert(0, x); }
        if (write)
        {
            int at = 1; bool e = Rec.CanAct(screen, Rec.EditAct, own), d = Rec.CanAct(screen, Rec.DelAct, own); const string off = "#CBD5E1";
            l.RemoveAll(x => x.Glyph is "✎" or "🗑");
            l.Insert(at, ("✎", e ? "#2B6CFF" : off, e ? "تعديل" : Lock(Rec.EditAct, screen), c => { if (!e) { Say(Lock(Rec.EditAct, screen)); return; } if (mine != null && main) { if (!t.Map.TryGetValue(c, out var fr)) return; p.Forced = fr; try { mine.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); } finally { p.Forced = null; } } else Safe(() => RecWrite(screen, P(c), t.RecTable, Rec.EditAct, p.Reload)); }));
            l.Insert(at + 1, ("🗑", d ? "#DC2626" : off, d ? "مسح" : Lock(Rec.DelAct, screen), c => { if (!d) { Say(Lock(Rec.DelAct, screen)); return; } Safe(() => RecWrite(screen, P(c), t.RecTable, Rec.DelAct, p.Reload)); }));
        }
        t.T.SetActions(l);
    }
    /// <summary>شاشات المبيعات (FilterTable عادي): في شريط الأفعال فوق.</summary>
    void AttachRec(FilterTable t, string screen, Panel bar, Action reload)
    {
        Pick? Cur() { var c = t.CheckedRows.Count == 1 ? t.CheckedRows[0] : t.SelectedRow; return c == null ? null : new(t.Titles.ToArray(), c, 0, ""); }
        foreach (var b in RecBtns(screen, Cur, () => "", reload)) { b.Margin = new Thickness(0); bar.Children.Add(b); }
    }
}
