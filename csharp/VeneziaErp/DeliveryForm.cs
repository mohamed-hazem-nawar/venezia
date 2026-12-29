using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using VeneziaErp.Logic;

namespace VeneziaErp;

/// <summary>
/// فورمة صرف المخزن (إذن التسليم) — نقل DeliveryDialog من البايثون:
/// بتعرض سطور التصريح الباقية، كل سطر «صرف دلوقتي (كراتين)» الافتراضي = الباقي كله،
/// مع أمتار حيّة وإجمالي «هيتصرف X كرتونة · Y م2»، وحقول العربية/السائق/الملاحظات،
/// والحفظ بـ Db.CreateDelivery (المتحقّق: خصم مخزون + جزئي/كامل).
/// </summary>
public class DeliveryForm : Window
{
    static IBrush B(string key) => (Application.Current!.FindResource(key) as IBrush)!;

    readonly long _permitId;
    readonly TextBox _car = new(), _driver = new(), _phone = new(), _notes = new();
    readonly StackPanel _linesPanel = new() { Spacing = 0 };
    readonly List<(Cycle.DeliveryLineInput L, TextBox Dispense, TextBlock Meters)> _rows = new();
    readonly TextBlock _tot = new() { FontWeight = FontWeight.Bold, Foreground = B("BlueBrush"), FontSize = 16 };
    readonly TextBlock _msg = new() { FontSize = 13, Margin = new Thickness(0, 6, 0, 0) };
    List<Cycle.DeliveryLineInput> _lines = new();

    public DeliveryForm(long permitId)
    {
        _permitId = permitId;
        var (number, customer, payment, approvedBy) = Data.Db.PermitHeader(permitId);
        Title = $"صرف تصريح {number}";
        Width = 1300; Height = 760;
        FlowDirection = FlowDirection.RightToLeft; Background = B("BgBrush");

        try { _lines = Data.Db.PermitRemaining(permitId); } catch { _lines = new(); }

        Content = BuildBody(number, customer, payment, approvedBy);
        BuildRows();
        UpdateTotal();
    }

    Control BuildBody(string number, string customer, string payment, string approvedBy)
    {
        var dock = new DockPanel { LastChildFill = true, Margin = new Thickness(22) };

        // بانر
        var banner = new Border
        {
            Background = B("SoftBrush"), CornerRadius = new CornerRadius(12), Padding = new Thickness(16),
            Margin = new Thickness(0, 0, 0, 14)
        };
        var bsp = new StackPanel { Spacing = 4 };
        bsp.Children.Add(new TextBlock { Text = $"صرف تصريح {number} — {customer}", FontSize = 18, FontWeight = FontWeight.Bold, Foreground = B("InkBrush") });
        bsp.Children.Add(new TextBlock { Text = $"الدفع: {payment}  ·  اعتمده: {approvedBy}  —  اكتب الكراتين اللي هتتحمل على العربية دي (الافتراضي = الباقي كله)", Foreground = B("MutedBrush") });
        banner.Child = bsp;
        DockPanel.SetDock(banner, Dock.Top); dock.Children.Add(banner);

        // حقول العربية/السائق
        var hdrCard = Card(HeaderGrid()); hdrCard.Margin = new Thickness(0, 0, 0, 14);
        DockPanel.SetDock(hdrCard, Dock.Top); dock.Children.Add(hdrCard);

        // الإجمالي + الأزرار (تحت)
        _msg.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(_msg, Dock.Bottom); dock.Children.Add(_msg);
        var foot = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 14, 0, 0) };
        var totWrap = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        totWrap.Children.Add(new TextBlock { Text = "هيتصرف:", Foreground = B("MutedBrush"), VerticalAlignment = VerticalAlignment.Center });
        totWrap.Children.Add(_tot);
        Grid.SetColumn(totWrap, 1); foot.Children.Add(totWrap);
        var save = new Button { Content = "🏭 صرف وإصدار إذن التسليم" }; Style(save, true);
        save.Click += (_, _) => Save();
        Grid.SetColumn(save, 0); save.HorizontalAlignment = HorizontalAlignment.Left; foot.Children.Add(save);
        var footCard = Card(foot);
        DockPanel.SetDock(footCard, Dock.Bottom); dock.Children.Add(footCard);

        // جدول السطور (بيملأ المساحة)
        var linesDock = new DockPanel { LastChildFill = true };
        var hdr = LinesHeader(); DockPanel.SetDock(hdr, Dock.Top); linesDock.Children.Add(hdr);
        linesDock.Children.Add(new ScrollViewer { Content = _linesPanel, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        dock.Children.Add(Card(linesDock));
        return dock;
    }

    Border Card(Control inner) => new()
    {
        Background = B("CardBrush"), CornerRadius = new CornerRadius(14), Padding = new Thickness(16),
        BorderBrush = B("LineBrush"), BorderThickness = new Thickness(1), Child = inner
    };

    Control HeaderGrid()
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,16,*,16,*,16,*") };
        _notes.Watermark = "ملاحظات…";
        void Put(string label, Control f, int col) { var lbl = new TextBlock { Text = label, FontWeight = FontWeight.SemiBold, Foreground = B("MutedBrush"), Margin = new Thickness(0, 0, 0, 4) }; var sp = new StackPanel(); sp.Children.Add(lbl); sp.Children.Add(f); Grid.SetColumn(sp, col); g.Children.Add(sp); }
        Put("رقم العربية", _car, 0); Put("السائق", _driver, 2); Put("تليفون السائق", _phone, 4); Put("ملاحظات", _notes, 6);
        return g;
    }

    static Grid GridCols() => new() { ColumnDefinitions = new ColumnDefinitions("110,*,80,70,90,90,90,80,130,100") };

    Control LinesHeader()
    {
        var g = GridCols();
        string[] h = { "الكود", "الصنف", "المقاس", "الفرز", "م/كرتونة", "المطلوب", "اتصرف قبل", "الباقي", "صرف دلوقتي", "أمتار م²" };
        for (int i = 0; i < h.Length; i++) { var t = new TextBlock { Text = h[i], FontWeight = FontWeight.Bold, Foreground = B("InkBrush"), Margin = new Thickness(6, 8, 6, 8) }; Grid.SetColumn(t, i); g.Children.Add(t); }
        return new Border { Background = B("SoftBrush"), CornerRadius = new CornerRadius(8, 8, 0, 0), Child = g };
    }

    void BuildRows()
    {
        _linesPanel.Children.Clear(); _rows.Clear();
        foreach (var l in _lines)
        {
            double rem = Services.R2(l.Boxes - l.DeliveredBoxes);
            var g = GridCols(); g.Margin = new Thickness(0, 2, 0, 2);
            void Txt(string s, int col, bool strong = false) { var t = new TextBlock { Text = s, Margin = new Thickness(6, 7, 6, 7), Foreground = B(strong ? "InkBrush" : "MutedBrush"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }; if (strong) t.FontWeight = FontWeight.SemiBold; Grid.SetColumn(t, col); g.Children.Add(t); }
            Txt(l.Code, 0, true); Txt(l.Description, 1); Txt(l.Size, 2); Txt(l.Sorting, 3);
            Txt(l.MPerBox.ToString("0.###"), 4); Txt(l.Boxes.ToString("0.##"), 5);
            Txt(Services.R2(l.DeliveredBoxes).ToString("0.##"), 6); Txt(rem.ToString("0.##"), 7);

            var disp = new TextBox { Text = rem.ToString("0.##"), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(disp, 8); g.Children.Add(disp);
            var meters = new TextBlock { Margin = new Thickness(6, 7, 6, 7), Foreground = B("InkBrush"), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(meters, 9); g.Children.Add(meters);

            disp.GetObservable(TextBox.TextProperty).Subscribe(new Obs(_ => UpdateTotal()));
            _rows.Add((l, disp, meters));
            _linesPanel.Children.Add(new Border { Child = g, BorderBrush = B("LineBrush"), BorderThickness = new Thickness(0, 0, 0, 1) });
        }
    }

    static double Num(string? s) => double.TryParse((s ?? "").Trim(), out var v) ? v : 0;

    void UpdateTotal()
    {
        double tb = 0, tm = 0;
        foreach (var (l, disp, meters) in _rows)
        {
            double b = Num(disp.Text);
            double rem = Services.R2(l.Boxes - l.DeliveredBoxes);
            // نفس منطق البايثون للعرض: لو بيصرف كل الباقي الكمية = الأمتار الباقية بالظبط
            double m = Math.Abs(b - rem) < 1e-6 ? Services.R2(l.Qty - l.DeliveredQty) : Cycle.M2(b, l.MPerBox);
            meters.Text = b > 0 ? m.ToString("N2") : "";
            tb += b; tm += b > 0 ? m : 0;
        }
        _tot.Text = $"{Services.R2(tb):0.##} كرتونة  ·  {Services.R2(tm):N2} م²";
    }

    void Save()
    {
        try
        {
            var boxesPerLine = new Dictionary<long, double>();
            foreach (var (l, disp, _) in _rows) boxesPerLine[l.LineId] = Num(disp.Text);
            var (_, number) = Data.Db.CreateDelivery(_permitId, boxesPerLine,
                _car.Text ?? "", _driver.Text ?? "", _phone.Text ?? "", _notes.Text ?? "", "أمين مخزن");
            _msg.Foreground = Brushes.SeaGreen;
            _msg.Text = $"تم الصرف ✓ — إذن التسليم {number}. (يروح للمبيعات تطلّع الفاتورة)";
            // اقفل بعد ثانية؟ سيبها مفتوحة عشان يشوف الرسالة
        }
        catch (Cycle.CycleError e) { _msg.Foreground = Brushes.Crimson; _msg.Text = e.Message; }
        catch (Exception e) { _msg.Foreground = Brushes.Crimson; _msg.Text = "خطأ: " + e.Message; }
    }

    static void Style(Button b, bool primary)
    {
        b.Padding = new Thickness(16, 10, 16, 10); b.CornerRadius = new CornerRadius(10); b.FontWeight = FontWeight.SemiBold;
        b.Foreground = primary ? Brushes.White : B("InkBrush"); b.Background = primary ? B("BlueBrush") : B("SoftBrush"); b.BorderThickness = new Thickness(0);
    }

    sealed class Obs : IObserver<string?>
    {
        readonly Action<string?> _a; public Obs(Action<string?> a) => _a = a;
        public void OnCompleted() { } public void OnError(Exception e) { } public void OnNext(string? v) => _a(v);
    }

    /// <summary>ملء تجريبي (للمعاينة): يحطّ قيمة صرف جزئية في أول سطر.</summary>
    public void DemoPartial() { if (_rows.Count > 0) { _rows[0].Dispense.Text = "60"; UpdateTotal(); } }
}
