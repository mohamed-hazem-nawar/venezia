using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using VeneziaErp.Data;

namespace VeneziaErp;

/// <summary>
/// نقل / دمج بيانات من قاعدة محلية — نقل DataMigrateDialog من البايثون.
/// بيدمج ملف SQLite محلي (جهاز كان شغّال لوحده) على القاعدة المتصلة حاليًا، مع دمج ذكي وإعادة ربط المفاتيح.
/// </summary>
public class MigrateDialog : Window
{
    readonly TextBox _path = new() { MinWidth = 420 };
    readonly TextBox _out = new() { AcceptsReturn = true, IsReadOnly = true, MinHeight = 240, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Stretch };
    readonly CheckBox _backup = new() { Content = "واخد نسخة احتياطية من السيرفر وعايز أكمّل الدمج" };
    readonly ProgressBar _bar = new() { IsIndeterminate = true, IsVisible = false, Height = 6, Margin = new Thickness(0, 6, 0, 0) };
    readonly Button _go;

    public MigrateDialog()
    {
        Title = "نقل / دمج بيانات من قاعدة محلية";
        Width = 680; Height = 620;
        FlowDirection = FlowDirection.RightToLeft;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        try { Background = (Application.Current!.FindResource("BgBrush") as IBrush) ?? Brushes.White; } catch { Background = Brushes.White; }

        _path.Text = Mig.DefaultLocalDb();
        _go = new Button { Content = "⬇ نقل ودمج البيانات على السيرفر", Classes = { "green" } };

        var browse = new Button { Content = "استعراض…", Margin = new Thickness(8, 0, 0, 0) };
        var preview = new Button { Content = "👁 معاينة المحتوى" };
        var close = new Button { Content = "قفل", Margin = new Thickness(8, 0, 0, 0) };
        browse.Click += async (_, _) => await Browse();
        preview.Click += async (_, _) => await Preview();
        _go.Click += async (_, _) => await Run();
        close.Click += (_, _) => Close();

        var root = new StackPanel { Margin = new Thickness(22), Spacing = 8 };
        root.Children.Add(new TextBlock { Text = "نقل / دمج بيانات من قاعدة محلية", FontSize = 17, FontWeight = FontWeight.Bold });
        root.Children.Add(new TextBlock { Text = "بينقل بيانات جهاز كان شغّال لوحده (ملف محلي) على السيرفر المتصل دلوقتي.", TextWrapping = TextWrapping.Wrap });
        root.Children.Add(new TextBlock { Text = "القاعدة المتصلة دلوقتي (الوجهة):", Foreground = Ui.C("#475569"), Margin = new Thickness(0, 6, 0, 0) });
        root.Children.Add(new Border { Background = Ui.C("#F1F5F9"), BorderBrush = Ui.C("#CBD5E1"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8), Child = new TextBlock { Text = Mig.Describe(), TextWrapping = TextWrapping.Wrap } });

        root.Children.Add(new TextBlock { Text = "ملف القاعدة المحلية:", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) });
        var pathRow = new StackPanel { Orientation = Orientation.Horizontal };
        pathRow.Children.Add(_path); pathRow.Children.Add(browse);
        root.Children.Add(pathRow);

        var actRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 6, 0, 0) };
        actRow.Children.Add(preview); actRow.Children.Add(_go);
        root.Children.Add(actRow);
        root.Children.Add(_backup);
        root.Children.Add(_bar);

        root.Children.Add(new ScrollViewer { Content = _out, Height = 240, Margin = new Thickness(0, 6, 0, 0) });
        root.Children.Add(new TextBlock
        {
            Text = "الدمج آمن: المرجعيات المكررة (الأصناف بالكود، العملاء بالاسم…) بتتعاد مش بتتكرر، والفواتير والإذون بتتضاف وبتتربط بالأرقام الجديدة. لو حصل أي خطأ مفيش حاجة بتتكتب.",
            TextWrapping = TextWrapping.Wrap, Foreground = Ui.C("#64748B"), FontSize = 12, Margin = new Thickness(0, 4, 0, 0)
        });
        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        btns.Children.Add(close);
        root.Children.Add(btns);

        Content = new ScrollViewer { Content = root }; Ui.Grow(this, root);
    }

    async Task Browse()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "اختار ملف قاعدة البيانات المحلية",
            FileTypeFilter = new[] { new FilePickerFileType("قواعد SQLite") { Patterns = new[] { "*.db", "*.sqlite", "*.sqlite3" } }, new FilePickerFileType("كل الملفات") { Patterns = new[] { "*" } } }
        });
        if (files.Count > 0) _path.Text = files[0].Path.LocalPath;
    }

    async Task Preview()
    {
        _out.Text = "بيقرأ الملف…";
        try
        {
            var path = (_path.Text ?? "").Trim();
            var counts = await Task.Run(() => Mig.Inspect(path));
            var rows = counts.Where(kv => kv.Value > 0).OrderBy(kv => kv.Key).ToList();
            if (rows.Count == 0) { _out.Text = "الملف فاضي أو مفيهوش بيانات."; return; }
            long tot = rows.Sum(kv => kv.Value);
            _out.Text = "محتوى الملف المحلي:\n" + string.Join("\n", rows.Select(kv => $"  • {kv.Key}: {kv.Value:N0} سطر"))
                      + $"\n\nإجمالي: {tot:N0} سطر.\nاضغط «نقل ودمج» عشان تضيفهم على السيرفر.";
        }
        catch (Exception e) { _out.Text = "تعذّر قراءة الملف:\n\n" + e.Message; }
    }

    async Task Run()
    {
        if (!_backup.IsChecked.GetValueOrDefault())
        {
            _out.Text = "⚠ الأفضل تاخد نسخة احتياطية من السيرفر الأول.\nعلّم على «واخد نسخة احتياطية…» تحت وبعدين اضغط «نقل ودمج».";
            return;
        }
        var path = (_path.Text ?? "").Trim();
        _go.IsEnabled = false; _bar.IsVisible = true; _out.Text = "بينقل ويدمج… استنى شوية.";
        try
        {
            var stats = await Task.Run(() => Mig.Merge(path, (name, i, total) =>
                Dispatcher.UIThread.Post(() => _out.Text = $"بيدمج… ({i}/{total}) — {name}")));
            long ins = stats.Values.Sum(s => s.Inserted), reu = stats.Values.Sum(s => s.Reused);
            var lines = stats.Where(kv => kv.Value.Total > 0).OrderBy(kv => kv.Key)
                             .Select(kv => $"  • {kv.Key}: اتضاف {kv.Value.Inserted:N0} / اتعاد {kv.Value.Reused:N0} (من {kv.Value.Total:N0})");
            _out.Text = $"تم النقل بنجاح ✓\n\nإجمالي المضاف: {ins:N0} — المدموج (المتكرر): {reu:N0}\n\n" + string.Join("\n", lines);
        }
        catch (Exception e) { _out.Text = "فشل النقل — مفيش حاجة اتكتبت:\n\n" + e.Message; }
        finally { _bar.IsVisible = false; _go.IsEnabled = true; }
    }
}
