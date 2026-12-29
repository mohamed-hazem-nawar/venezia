using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace VeneziaErp;

/// <summary>
/// كشف الفروق — تصريح مقابل منصرف المخزن (مطابق DiffDialog في البايثون).
/// عرض للقراءة بس: كل صنف بكمياته من التصريح والمنصرف والفرق + تنبيه لو فيه فروق.
/// </summary>
public class DiffWindow : Window
{
    static IBrush B(string key) => (Application.Current!.FindResource(key) as IBrush)!;

    public DiffWindow(string deliveryNumber, List<string[]> rows)
    {
        Title = $"كشف الفروق — إذن {deliveryNumber}"; Width = 820; Height = 560;
        FlowDirection = FlowDirection.RightToLeft; Background = B("BgBrush");

        var cols = new[]
        {
            new FilterTable.Col("الكود", 110), new FilterTable.Col("مقاس/لون/فرز", 220),
            new FilterTable.Col("تصريح كراتين", 110), new FilterTable.Col("تصريح م²", 100),
            new FilterTable.Col("منصرف كراتين", 110), new FilterTable.Col("منصرف م²", 100),
            new FilterTable.Col("فرق كراتين", 100), new FilterTable.Col("فرق م²", 100),
            new FilterTable.Col("الحالة", 110),
        };
        var table = new FilterTable(cols, checkable: false) { Height = 400 };
        table.SetData(rows);

        bool hasDiff = rows.Exists(r => r.Length >= 9 && r[8] != "مطابق");
        var banner = new Border
        {
            CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9),
            Background = new SolidColorBrush(Color.Parse(hasDiff ? "#FEF3C7" : "#DCFCE7")),
            Child = new TextBlock
            {
                Text = hasDiff ? "⚠ فيه فروقات بين التصريح والمنصرف الفعلي — راجعها قبل الاعتماد النهائي."
                               : "✓ كل الأصناف مطابقة — مفيش فروق بين التصريح والمنصرف.",
                Foreground = new SolidColorBrush(Color.Parse(hasDiff ? "#92400E" : "#166534")), FontWeight = FontWeight.Bold
            }
        };

        var root = new StackPanel { Margin = new Thickness(18), Spacing = 12 };
        root.Children.Add(new TextBlock { Text = Title, FontSize = 17, FontWeight = FontWeight.Bold, Foreground = B("InkBrush") });
        root.Children.Add(banner);
        root.Children.Add(table);
        var close = new Button { Content = "إغلاق", HorizontalAlignment = HorizontalAlignment.Left };
        close.Padding = new Thickness(16, 9, 16, 9); close.CornerRadius = new CornerRadius(9);
        close.Background = B("SoftBrush"); close.Foreground = B("InkBrush"); close.BorderThickness = new Thickness(0);
        close.Click += (_, _) => Close();
        root.Children.Add(close);
        Content = root;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }
}
