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

        var table = new FilterTable(cols, checkable: false);
        table.SetData(rows);
        table.RowActivated += r => { Picked?.Invoke(r[0]); Close(); };

        var root = new DockPanel { Margin = new Thickness(18) }; var top = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 0, 10) }; DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        top.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeight.Bold, Foreground = B("InkBrush") });
        top.Children.Add(new TextBlock { Text = hint + " — دوس مرتين على الصف للاختيار.", Foreground = B("MutedBrush") });
        var cancel = new Button { Content = "إلغاء", HorizontalAlignment = HorizontalAlignment.Left };
        cancel.Padding = new Thickness(16, 9, 16, 9); cancel.CornerRadius = new CornerRadius(9);
        cancel.Background = B("SoftBrush"); cancel.Foreground = B("InkBrush"); cancel.BorderThickness = new Thickness(0);
        cancel.Click += (_, _) => Close();
        cancel.Margin = new Thickness(0, 10, 0, 0); DockPanel.SetDock(cancel, Dock.Bottom); root.Children.Add(cancel); root.Children.Add(table);
        Content = root;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }
}
