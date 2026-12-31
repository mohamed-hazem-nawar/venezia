using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace VeneziaErp;

/// <summary>
/// نافذة بحث عن صنف — نقل ItemPicker من البايثون: جدول بـ checkboxes تعلّم على كذا صنف
/// ودوس «إضافة المحدّدة (Enter)» أو دبل-كليك على صنف واحد. بترجّع PickedIds.
/// التصدير: البحث العادي أول وثاني، وزرار لوحده للتجاري والرابع والخامس (others).
/// </summary>
public class ItemPicker : Window
{
    static IBrush B(string key) => (Application.Current!.FindResource(key) as IBrush)!;

    public List<long> PickedIds { get; private set; } = new();
    readonly FilterTable _table;
    readonly List<Data.Db.ItemInfo> _all;
    readonly bool _export;
    readonly bool _others;   // التصدير: بحث لوحده للتجاري والرابع وأي فرز جديد

    public ItemPicker(bool export = false, string initial = "", bool others = false)
    {
        _export = export; _others = others;
        Title = others ? "أصناف الفرز التالت والرابع والخامس (تقدر تعلّم كذا صنف)" : "اختار صنف (تقدر تعلّم كذا صنف)";
        Width = 980; Height = 620;
        FlowDirection = FlowDirection.RightToLeft;
        Background = B("BgBrush");

        try { _all = Data.Db.AllItems(); } catch { _all = new(); }

        _table = new FilterTable(new[]
        {
            new FilterTable.Col("كود الصنف", 150),
            new FilterTable.Col("الاسم", 300),
            new FilterTable.Col("المقاس", 110),
            new FilterTable.Col("الفرز", 90),
            new FilterTable.Col("اللون", 110),
            new FilterTable.Col(export ? "سعر المتر ($)" : "سعر المتر", 110),
        }, checkable: true);
        _table.RowActivated += r => { var it = Data.Db.ItemByCode(r[0]); if (it != null) { PickedIds = new() { it.Id }; Close(); } };

        var root = new DockPanel { Margin = new Thickness(18), LastChildFill = true };
        void Top(Control c) { c.Margin = new Thickness(0, 0, 0, 10); DockPanel.SetDock(c, Dock.Top); root.Children.Add(c); }
        Top(new TextBlock { Text = Title, FontSize = 18, FontWeight = FontWeight.Bold, Foreground = B("InkBrush") });
        Top(new TextBlock
        {
            Text = "علّم الأصناف بالمربعات ودوس «إضافة المحدّدة» أو دبل-كليك على صنف واحد.",
            Foreground = B("MutedBrush")
        });

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        bar.Children.Add(new Control { Width = 0 });
        var add = new Button { Content = "✓ إضافة المحدّدة (Enter)" }; Style(add, true);
        var cancel = new Button { Content = "إلغاء" }; Style(cancel);
        add.Click += (_, _) => DoPick();
        cancel.Click += (_, _) => { PickedIds = new(); Close(); };
        var spacer = new Control { Width = 0 };
        bar.Children.Add(add); bar.Children.Add(cancel);
        var barWrap = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(bar, 1); barWrap.Children.Add(bar);
        barWrap.Margin = new Thickness(0, 12, 0, 0); DockPanel.SetDock(barWrap, Dock.Bottom); root.Children.Add(barWrap); root.Children.Add(_table);

        Content = root;
        KeyDown += (_, e) => { if (e.Key == Key.Enter) DoPick(); else if (e.Key == Key.Escape) { PickedIds = new(); Close(); } };
        Load(); if (initial != "") _table.Find(initial);
    }

    void DoPick()
    {
        // المفتاح كود — نحوّله لـ id
        PickedIds = _table.CheckedIds.Select(code => Data.Db.ItemByCode(code)?.Id ?? 0).Where(x => x != 0).ToList();
        Close();
    }

    void Load()
    {
        IEnumerable<Data.Db.ItemInfo> items = _all;
        // التصدير: البحث العادي أول وثاني بس، والزرار التاني باقي الفروز بس
        if (_export) items = items.Where(it => (Logic.Services.CanonSorting(it.Sorting) is "أول" or "ثاني") != _others);
        // التصدير بيشوف السعر بالدولار: سعر الصنف نفسه، وإلا قايمة أسعار التصدير
        var usd = new Dictionary<long, double>(); if (_export) { var rl = Data.Fin.Sa.Rules(); var ad = Data.Fin.Sa.AddsNow(); foreach (var x in Data.Fin.Sa.Items(true)) usd[x.L("id")] = x.D("price_usd") != 0 ? x.D("price_usd") : Data.Fin.Sa.UsdPrice(x, rl, ad); }
        var rows = items.Select(it => new[]
        {
            it.Code, it.Name, it.Size, it.Sorting, it.Color, _export ? usd.GetValueOrDefault(it.Id) is > 0 and var u ? u.ToString("N2") : "—" : it.Price.ToString("N2")
        }).ToList();
        _table.SetData(rows);
    }

    static void Style(Button b, bool primary = false)
    {
        b.Padding = new Thickness(16, 9, 16, 9); b.CornerRadius = new CornerRadius(9);
        b.FontWeight = FontWeight.SemiBold; b.BorderThickness = new Thickness(0);
        b.Foreground = primary ? Brushes.White : B("InkBrush");
        b.Background = primary ? B("BlueBrush") : B("SoftBrush");
    }
}
