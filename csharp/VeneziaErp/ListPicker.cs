using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace VeneziaErp;

/// <summary>
/// اختيار عنصر واحد من قائمة بالبحث — نقل PickFromList: بحث + دبل-كليك يختار.
/// rows: [0]=id, [1..]=أعمدة العرض. بيطلّع الـ id في الحدث Picked.
/// </summary>
public class ListPicker : Window
{
    static IBrush B(string key) => (Application.Current!.FindResource(key) as IBrush)!;
    public event Action<string>? Picked;

    public ListPicker(string title, string hint, IEnumerable<FilterTable.Col> cols, List<string[]> rows)
    {
        Title = title; Width = 560; Height = 540;
        FlowDirection = FlowDirection.RightToLeft; Background = B("BgBrush");

        var table = new FilterTable(cols, checkable: false) { Height = 400 };
        table.SetData(rows);
        table.RowActivated += r => { Picked?.Invoke(r[0]); Close(); };

        var root = new StackPanel { Margin = new Thickness(18), Spacing = 12 };
        root.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeight.Bold, Foreground = B("InkBrush") });
        root.Children.Add(new TextBlock { Text = hint + " — دوس مرتين على الصف للاختيار.", Foreground = B("MutedBrush") });
        root.Children.Add(table);
        var cancel = new Button { Content = "إلغاء", HorizontalAlignment = HorizontalAlignment.Left };
        cancel.Padding = new Thickness(16, 9, 16, 9); cancel.CornerRadius = new CornerRadius(9);
        cancel.Background = B("SoftBrush"); cancel.Foreground = B("InkBrush"); cancel.BorderThickness = new Thickness(0);
        cancel.Click += (_, _) => Close();
        root.Children.Add(cancel);
        Content = root;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }
}
