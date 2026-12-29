using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace VeneziaErp;

/// <summary>
/// فورمة صنف (إضافة/تعديل/تعديل GS1) — منقولة حرفيًا من ItemDialog في بايثون (sales/ui/items_page.py):
/// RTL، هيدر كحلي + سطر توضيحي، فورمة عمودين (العنوان يمين والخانة شمال)، أيقونة جنب كل حقل.
/// الحقول بالترتيب: الكود، الاسم، المقاس، النوع، الفرز، اللون، م²/كرتونة، سعر المتر، مواصفات التسعير، GS1، نشط.
/// </summary>
public class ItemDialog : Window
{
    static IBrush B(string key) => (Application.Current!.FindResource(key) as IBrush)!;
    static Color C(string hex) => Color.Parse(hex);

    readonly long _itemId;
    readonly bool _gs1Only;
    readonly Dictionary<string, TextBox> _text = new();
    readonly Dictionary<string, TextBox> _num = new();
    readonly CheckBox _active = new() { Content = "نشط", IsChecked = true };
    readonly TextBlock _err = new() { Foreground = Brushes.Crimson, Margin = new Thickness(0, 4, 0, 0) };
    public bool Saved { get; private set; }

    public ItemDialog(long itemId = 0, bool gs1Only = false, bool readOnly = false)
    {
        _itemId = itemId; _gs1Only = gs1Only;
        string ttl = readOnly ? "معاينة الصنف" : gs1Only ? "تعديل باركود GS1" : (itemId == 0 ? "إضافة صنف جديد" : "تعديل صنف");
        Title = ttl;
        Width = 580; Height = 700;
        FlowDirection = FlowDirection.RightToLeft;
        Background = new SolidColorBrush(C("#F3F6FB"));

        // فوكس أزرق على الحقول (زي بايثون: border 1.5px #2B6CFF عند التركيز)
        var fs = new Style(x => x.OfType<TextBox>().Class(":focus").Template().OfType<Border>().Name("PART_BorderElement"));
        fs.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(C("#2B6CFF"))));
        fs.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1.5)));
        Styles.Add(fs);

        // ===== الهيدر الكحلي =====
        var hTitle = new TextBlock { Text = ttl, FontSize = 19, FontWeight = FontWeight.Bold, Foreground = Brushes.White };
        var hSub = new TextBlock { Text = "اكتب بيانات الصنف — الكود مطلوب، والباقي زيّ ما في جدول الأصناف",
                                   FontSize = 12, Foreground = new SolidColorBrush(C("#94A3B8")), Margin = new Thickness(0, 3, 0, 0) };
        var hInner = new StackPanel { Spacing = 0 };
        hInner.Children.Add(hTitle); hInner.Children.Add(hSub);
        var header = new Border { Background = new SolidColorBrush(C("#0B1B2B")), Padding = new Thickness(22, 16, 22, 13), Child = hInner };

        // ===== الفورمة (Grid عمودين: عنوان | خانة) =====
        var form = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        int r = 0;
        void AddRow(string label, Control field)
        {
            form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var lbl = new TextBlock { Text = label, FontWeight = FontWeight.SemiBold, FontSize = 13,
                                      Foreground = new SolidColorBrush(C("#334155")),
                                      VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right,
                                      Margin = new Thickness(0, 0, 16, 13) };   // 16 فاصل عن الخانة، 13 فاصل بين الصفوف
            field.Margin = new Thickness(0, 0, 0, 13);
            Grid.SetRow(lbl, r); Grid.SetColumn(lbl, 0);
            Grid.SetRow(field, r); Grid.SetColumn(field, 1);
            form.Children.Add(lbl); form.Children.Add(field);
            r++;
        }
        TextBox MkInput()
        {
            var tb = new TextBox
            {
                CornerRadius = new CornerRadius(9), Padding = new Thickness(11, 9, 11, 9),
                MinHeight = 38, FontSize = 14, Background = Brushes.White,
                BorderBrush = new SolidColorBrush(C("#CBD5E1")), BorderThickness = new Thickness(1),
            };
            return tb;
        }
        void T(string key, string label) { var tb = MkInput(); _text[key] = tb; AddRow(label, tb); }
        void N(string key, string label) { var tb = MkInput(); tb.Watermark = "0"; _num[key] = tb; AddRow(label, tb); }

        // نفس ترتيب جدول الأصناف وأيقونات بايثون
        T("code", "🏷️  الكود"); T("name", "📝  الاسم"); T("size", "📐  المقاس");
        T("kind", "🧱  النوع (أرضيات/حوائط/ديكور)"); T("sorting", "⭐  الفرز (أول/ثاني/تجاري/رابع)"); T("color", "🎨  اللون");
        N("meters_per_box", "📦  المتر المربع في الكرتونة"); N("price", "💵  سعر المتر (ج.م)");
        T("pricing_spec", "📋  مواصفات التسعير"); T("gs1", "🔖  باركود GS1");

        // صف «نشط» (خانة في العمود الشمال، العمود اليمين فاضي)
        form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Grid.SetRow(_active, r); Grid.SetColumn(_active, 1);
        _active.FontWeight = FontWeight.SemiBold; _active.Foreground = new SolidColorBrush(C("#334155"));
        form.Children.Add(_active);

        var scroll = new ScrollViewer
        {
            Content = new StackPanel { Margin = new Thickness(22, 18, 22, 6), Children = { form } },
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };

        // ===== التذييل: رسالة الخطأ + الأزرار =====
        var save = new Button { Content = "حفظ" }; Style(save, true);
        var cancel = new Button { Content = "إلغاء" }; Style(cancel, false);
        save.Click += (_, _) => Save();
        cancel.Click += (_, _) => Close();
        if (readOnly) { save.IsVisible = false; cancel.Content = "إغلاق"; }
        var btns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        btns.Children.Add(save); btns.Children.Add(cancel);
        var footer = new StackPanel { Margin = new Thickness(22, 6, 22, 16), Spacing = 8 };
        footer.Children.Add(_err); footer.Children.Add(btns);

        var root = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        root.Children.Add(scroll);
        Content = root;

        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

        if (itemId != 0) LoadItem(itemId);

        if (gs1Only)   // صفحة GS1: الـ GS1 بس يتعدّل، الباقي مقفول (زي بايثون)
        {
            foreach (var (k, w) in _text) if (k != "gs1") w.IsEnabled = false;
            foreach (var w in _num.Values) w.IsEnabled = false;
            _active.IsEnabled = false;
            _text["gs1"].Focus();
        }

        if (readOnly)   // معاينة: كل الحقول مقفولة للقراءة بس
        {
            foreach (var w in _text.Values) w.IsEnabled = false;
            foreach (var w in _num.Values) w.IsEnabled = false;
            _active.IsEnabled = false;
        }
    }

    void LoadItem(long id)
    {
        var it = Data.Db.ItemFullById(id);
        if (it == null) return;
        _text["code"].Text = it.Code; _text["gs1"].Text = it.Gs1; _text["name"].Text = it.Name; _text["size"].Text = it.Size;
        _text["kind"].Text = it.Kind; _text["sorting"].Text = it.Sorting;
        _text["pricing_spec"].Text = it.PricingSpec; _text["color"].Text = it.Color;
        _num["meters_per_box"].Text = it.MetersPerBox.ToString("0.###");
        _num["price"].Text = it.Price.ToString("0.##");
        _active.IsChecked = it.Active;
    }

    static double Num(string? s) => double.TryParse((s ?? "").Trim(), out var v) ? v : 0;

    void Save()
    {
        var it = new Data.Db.ItemFull
        {
            Id = _itemId,
            Code = (_text["code"].Text ?? "").Trim(), Gs1 = (_text["gs1"].Text ?? "").Trim(), Name = (_text["name"].Text ?? "").Trim(),
            Size = (_text["size"].Text ?? "").Trim(), Kind = (_text["kind"].Text ?? "").Trim(),
            Sorting = (_text["sorting"].Text ?? "").Trim(), PricingSpec = (_text["pricing_spec"].Text ?? "").Trim(), Color = (_text["color"].Text ?? "").Trim(),
            MetersPerBox = Num(_num["meters_per_box"].Text), Price = Num(_num["price"].Text),
            Active = _active.IsChecked == true,
        };
        string? err = Data.Db.SaveItem(it);
        if (err != null) { _err.Text = err; return; }
        Saved = true; Close();
    }

    static void Style(Button b, bool primary)
    {
        b.Padding = new Thickness(18, 9, 18, 9); b.CornerRadius = new CornerRadius(9); b.FontWeight = FontWeight.SemiBold;
        b.Foreground = primary ? Brushes.White : B("InkBrush"); b.Background = primary ? B("BlueBrush") : B("SoftBrush"); b.BorderThickness = new Thickness(0);
    }
}
