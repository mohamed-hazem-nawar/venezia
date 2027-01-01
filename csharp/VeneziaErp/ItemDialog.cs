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
    readonly Dictionary<string, TextBox> _cft = new(); readonly Dictionary<string, ComboBox> _cfl = new();   // الحقول الإضافية
    readonly CheckBox _active = new() { Content = "نشط", IsChecked = true };
    readonly TextBlock _err = new() { Foreground = Brushes.Crimson, Margin = new Thickness(0, 4, 0, 0) };
    public bool Saved { get; private set; }

    string _seen = "";
    public ItemDialog(long itemId = 0, bool gs1Only = false, bool readOnly = false, bool export = false)
    {
        _itemId = itemId; _seen = Data.Fin.Seen("items", itemId); _gs1Only = gs1Only;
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
        var hSub = new TextBlock { Text = readOnly ? "عرض بس — للتعديل استخدم زرار ✎ من الجدول" : gs1Only ? "تعديل الباركود بس" : "اكتب بيانات الصنف — الكود مطلوب، والباقي زيّ ما في جدول الأصناف",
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
        // النوع والفرز: قايمة اختيار + زرار «جديد» — مفيش كتابة حرة تتغلط
        void P(string key, string label, List<string> opts, bool grade)
        {
            var tb = new TextBox(); _text[key] = tb; var c = new ComboBox { ItemsSource = opts, MinHeight = 38, CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = "اختار من القايمة" };
            void Pick(string v) { if (v != "" && !opts.Contains(v)) { opts = opts.Append(v).ToList(); c.ItemsSource = opts; } c.SelectedItem = v == "" ? null : v; }
            c.SelectionChanged += (_, _) => { var v = c.SelectedItem as string ?? ""; if (tb.Text != v) tb.Text = v; }; tb.TextChanged += (_, _) => { if ((c.SelectedItem as string ?? "") != (tb.Text ?? "")) Pick(tb.Text ?? ""); };
            var add = new Button { Content = "＋ جديد", MinHeight = 38, CornerRadius = new CornerRadius(9), Margin = new Thickness(8, 0, 0, 0) }; add.Click += async (_, _) =>
            {
                var x = new TextBox { Watermark = grade ? "مثلاً: خامس" : "مثلاً: سلالم" }; string got = ""; var f = new Form(grade ? "إضافة فرز جديد" : "إضافة نوع جديد", 420, "إضافة", () => { got = Data.Fin.Sa.NewPick(grade, x.Text ?? "", opts); return Task.CompletedTask; }); f.Body.Children.Add(x); f.Body.Children.Add(Ui.Hint("هيظهر في القايمة والفلاتر بعد حفظ الصنف.")); if (await f.Ask(this)) Pick(got);
            };
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") }; g.Children.Add(c); Grid.SetColumn(add, 1); g.Children.Add(add); if (readOnly || gs1Only) { add.IsVisible = false; c.IsEnabled = false; } AddRow(label, g);
        }
        void N(string key, string label) { var tb = MkInput(); tb.Watermark = "0"; _num[key] = tb; AddRow(label, tb); }

        // نفس ترتيب جدول الأصناف وأيقونات بايثون
        T("code", "🏷️  الكود"); T("name", "📝  الاسم"); T("size", "📐  المقاس");
        P("kind", "🧱  النوع", Data.Fin.Sa.Kinds(), false); P("sorting", "⭐  الفرز", Data.Fin.Sa.Grades(), true); T("color", "🎨  اللون");
        N("meters_per_box", "📦  المتر المربع في الكرتونة"); N("price", export ? "💵  سعر المتر المحلي (ج.م)" : "💵  سعر المتر (ج.م)"); if (export) N("price_usd", "💲  سعر المتر تصدير ($)");
        T("pricing_spec", "📋  مواصفات التسعير"); T("gs1", "🔖  باركود GS1");

        foreach (var d in Data.Fin.CfDefs("item")) { if (d.IsList) { var c = new ComboBox { ItemsSource = d.Choices.Prepend("").ToList(), SelectedIndex = 0, MinHeight = 38, HorizontalAlignment = HorizontalAlignment.Stretch }; _cfl[d.Label] = c; AddRow(d.Label, c); } else { var tb = MkInput(); _cft[d.Label] = tb; AddRow(d.Label, tb); } }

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
        if (export && itemId != 0 && !readOnly) { _num["price"].IsEnabled = false; ToolTip.SetTip(_num["price"], "السعر المحلي بيتغيّر من المبيعات"); }

        if (gs1Only)   // صفحة GS1: الـ GS1 بس يتعدّل، الباقي مقفول (زي بايثون)
        {
            foreach (var (k, w) in _text) if (k != "gs1") w.IsEnabled = false;
            foreach (var w in _num.Values) w.IsEnabled = false;
            _active.IsEnabled = false; foreach (var w in _cft.Values) w.IsEnabled = false; foreach (var w in _cfl.Values) w.IsEnabled = false;
            _text["gs1"].Focus();
        }

        if (readOnly)   // معاينة: كل الحقول مقفولة للقراءة بس
        {
            foreach (var w in _text.Values.Concat(_num.Values).Concat(_cft.Values)) { w.IsReadOnly = true; w.Foreground = new SolidColorBrush(C("#0F172A")); w.Background = new SolidColorBrush(C("#F8FAFC")); w.Watermark = "—"; }
            _active.IsHitTestVisible = false; _active.Focusable = false; foreach (var w in _cfl.Values) w.IsHitTestVisible = false; return;
        }
    }

    void LoadItem(long id)
    {
        var it = Data.Fin.Sa.Item(id); foreach (var (k, c) in new[] { ("code", "code"), ("gs1", "gs1"), ("name", "name"), ("size", "size"), ("kind", "kind"), ("sorting", "sorting"), ("pricing_spec", "spec"), ("color", "color") }) _text[k].Text = it.S(c);
        var inv = System.Globalization.CultureInfo.InvariantCulture; _num["meters_per_box"].Text = it.D("mpb").ToString("0.###", inv); _num["price"].Text = it.D("price").ToString("0.##", inv); if (_num.TryGetValue("price_usd", out var ud)) ud.Text = it.D("price_usd").ToString("0.####", inv); _active.IsChecked = it.B("active"); var x = Data.Fin.Sa.Extra(it.S("extra")); string V(string l) => x.TryGetValue("item:" + l, out var v) ? v : x.GetValueOrDefault(l, "");
        foreach (var (l, w) in _cft) w.Text = V(l); foreach (var (l, w) in _cfl) { var o = ((List<string>)w.ItemsSource!); if (V(l) != "" && !o.Contains(V(l))) w.ItemsSource = o = o.Append(V(l)).ToList(); w.SelectedItem = V(l); }
    }
    void Save()
    {
        try
        {
            var v = _text.ToDictionary(k => k.Key, k => (object?)(k.Value.Text ?? "")); foreach (var (k, w) in _num) { string nt = (w.Text ?? "").Trim(); if (nt != "" && (!nt.Any(char.IsDigit) || nt.Any(char.IsLetter))) throw new Data.FinError($"«{nt}» مش رقم — راجع المتر/الكرتونة والسعر"); double d = Data.Fin.ToNumber(nt); if (d < 0) throw new Data.FinError("الأرقام ماينفعش بالسالب"); v[k] = d; } v["active"] = _active.IsChecked == true;
            var cf = _cft.ToDictionary(k => "item:" + k.Key, k => (k.Value.Text ?? "").Trim()); foreach (var (l, w) in _cfl) cf["item:" + l] = w.SelectedItem as string ?? ""; Data.Fin.Sa.SaveItem(_itemId, v, cf, Session.Name, _seen); Saved = true; Close();
        }
        catch (Data.FinError e) { _err.Text = e.Message; }
        catch (Exception e) { _err.Text = "حصل خطأ ومفيش حاجة اتحفظت: " + e.Message; }
    }

    static void Style(Button b, bool primary)
    {
        b.Padding = new Thickness(18, 9, 18, 9); b.CornerRadius = new CornerRadius(9); b.FontWeight = FontWeight.SemiBold;
        b.Foreground = primary ? Brushes.White : B("InkBrush"); b.Background = primary ? B("BlueBrush") : B("SoftBrush"); b.BorderThickness = new Thickness(0);
    }
}
