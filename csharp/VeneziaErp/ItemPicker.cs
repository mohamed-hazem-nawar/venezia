using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace VeneziaErp;

/// <summary>
/// نافذة بحث عن صنف — نقل ItemPicker من البايثون: جدول بـ checkboxes تعلّم على كذا صنف
/// ودوس «إضافة المحدّدة (Enter)» أو دبل-كليك على صنف واحد. بترجّع PickedIds.
/// التصدير: أول وثاني بس + زرار «إظهار الفرز التجاري والرابع».
/// </summary>
public class ItemPicker : Window
{
    static IBrush B(string key) => (Application.Current!.FindResource(key) as IBrush)!;

    public List<long> PickedIds { get; private set; } = new();
    readonly FilterTable _table;
    readonly List<Data.Db.ItemInfo> _all;
    readonly bool _export;
    readonly CheckBox _showAll = new() { Content = "إظهار الفرز التجاري والرابع", VerticalAlignment = VerticalAlignment.Center };

    public ItemPicker(bool export = false, string initial = "")
    {
        _export = export;
        Title = "اختار صنف (تقدر تعلّم كذا صنف)";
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
            new FilterTable.Col("سعر المتر", 110),
        }, checkable: true);
        _table.RowActivated += r => { var it = Data.Db.ItemByCode(r[0]); if (it != null) { PickedIds = new() { it.Id }; Close(); } };

        var root = new StackPanel { Margin = new Thickness(18), Spacing = 12 };
        root.Children.Add(new TextBlock { Text = Title, FontSize = 18, FontWeight = FontWeight.Bold, Foreground = B("InkBrush") });
        root.Children.Add(new TextBlock
        {
            Text = "علّم الأصناف بالمربعات ودوس «إضافة المحدّدة» أو دبل-كليك على صنف واحد.",
            Foreground = B("MutedBrush")
        });
        _table.Height = 420;
        root.Children.Add(_table);

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (_export) { _showAll.IsCheckedChanged += (_, _) => Load(); bar.Children.Add(_showAll); }
        bar.Children.Add(new Control { Width = 0 });
        var add = new Button { Content = "✓ إضافة المحدّدة (Enter)" }; Style(add, true);
        var cancel = new Button { Content = "إلغاء" }; Style(cancel);
        add.Click += (_, _) => DoPick();
        cancel.Click += (_, _) => { PickedIds = new(); Close(); };
        var spacer = new Control { Width = 0 };
        bar.Children.Add(add); bar.Children.Add(cancel);
        var barWrap = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        if (_export) { Grid.SetColumn(_showAll, 0); }
        Grid.SetColumn(bar, 1); barWrap.Children.Add(bar);
        root.Children.Add(barWrap);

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
        // التصدير: أول وثاني بس (إلا لو اتعلّم إظهار الكل)
        if (_export && _showAll.IsChecked != true)
            items = items.Where(it => { var s = Logic.Services.CanonSorting(it.Sorting); return s == "أول" || s == "ثاني"; });
        var rows = items.Select(it => new[]
        {
            it.Code, it.Name, it.Size, it.Sorting, it.Color, it.Price.ToString("N2")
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
