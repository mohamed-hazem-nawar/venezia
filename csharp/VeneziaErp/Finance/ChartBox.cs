using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace VeneziaErp;

/// <summary>
/// كارت رسم بياني لكل البرنامج: نفس البيانات بأي شكل (أعمدة / متجمعة / خطوط / مساحة / تراكمي / أفقي / دايرة)، والتفاصيل بتظهر لما تقف عليه،
/// والدوس على اسم السلسلة بيخفيها، و«تكبير» بيفتحه في نافذة لوحده. الاتجاه من اليمين للشمال زي رسوم البايثون.
/// </summary>
public sealed class ChartBox : Border
{
    public enum Kind { Column, Stacked, Line, Area, Cumulative, Bar, Donut }
    /// <summary>القيمة NaN = مفيش بيانات للنقطة دي (مش صفر).</summary>
    public sealed record Series(string Name, string Color, double[] Values);
    // ترتيب الألوان ثابت ومفحوص لعمى الألوان — اللون بيتبع الاسم مش الترتيب
    public static readonly string[] Pal = { "#257DE0", "#F47230", "#00B894", "#F2A600", "#EE7FAC", "#008A17", "#6A4CE2", "#EC4647" };
    public const string Blue = "#257DE0", Orange = "#F47230", Aqua = "#00B894", Past = "#94A3B8";
    static readonly (Kind K, string T)[] Names = { (Kind.Column, "أعمدة"), (Kind.Stacked, "متجمعة"), (Kind.Line, "خطوط"), (Kind.Area, "مساحة"), (Kind.Cumulative, "تراكمي"), (Kind.Bar, "أفقي"), (Kind.Donut, "دايرة") };

    readonly Plot _p = new(); readonly WrapPanel _kinds = new() { HorizontalAlignment = HorizontalAlignment.Left }, _legend = new() { Margin = new Thickness(0, 6, 0, 0) }; readonly Kind[] _allow; readonly string _title, _hint; readonly double _h;
    public Kind Shape { get => _p.K; set { _p.K = value; Heads(); Legend(); _p.Start(); } }
    public double PlotHeight { get => _p.Height; set => _p.Height = value; }

    /// <param name="byCat">بيانات تصنيفات (قناة، صنف، محافظة…): سلسلة واحدة، ومع «دايرة» كل تصنيف لون.</param>
    public ChartBox(string title, string hint, Kind[] allow, double h = 270, Func<double, string>? fmt = null, bool byCat = false, string unit = "")
    {
        _title = title; _hint = hint; _allow = allow; _h = h; _p.K = allow[0]; _p.Height = h; _p.Fmt = fmt ?? Ui.Money; _p.ByCat = byCat; _p.Unit = unit;
        Background = Brushes.White; BorderBrush = Ui.C("#E3E8EF"); BorderThickness = new Thickness(1); CornerRadius = new CornerRadius(14); Padding = new Thickness(18, 14); Margin = new Thickness(6); BoxShadow = BoxShadows.Parse("0 4 14 0 #0F172A0D");
        var tt = new StackPanel { Spacing = 1, Children = { Ui.Text(title, 15.5, "#0F172A", true) } }; if (hint != "") tt.Children.Add(Ui.Text(hint, 12, "#64748B")); var head = new DockPanel(); DockPanel.SetDock(_kinds, Dock.Right); head.Children.Add(_kinds); head.Children.Add(tt); _kinds.MaxWidth = 430;
        Child = new StackPanel { Spacing = 8, Children = { head, _p, _legend } }; Heads();
    }
    public ChartBox Set(string[] labels, params Series[] s) { _p.Labels = labels; _p.S = s; _p.Off.Clear(); Heads(); Legend(); _p.Start(); return this; }
    public ChartBox Set((string L, double V)[] d, string color = Blue, string name = "القيمة") => Set(d.Select(x => x.L).ToArray(), new Series(name, color, d.Select(x => x.V).ToArray()));

    /// <summary>كروت الرسوم جنب بعض، ولما الشاشة تضيق كل كارت في سطر لوحده. wide: الكارت واخد السطر كله.</summary>
    public static Grid Wall(params (ChartBox C, bool Wide)[] l)
    {
        var g = new Grid { Margin = new Thickness(-6, 4, -6, 4) }; bool? two = null; foreach (var (c, _) in l) g.Children.Add(c); void Lay(bool t) { if (two == t) return; two = t; g.ColumnDefinitions = new ColumnDefinitions(t ? "*,*" : "*"); g.RowDefinitions.Clear(); int r = 0, k = 0; foreach (var (c, w) in l) { if (w && k == 1) { r++; k = 0; } Grid.SetRow(c, r); Grid.SetColumn(c, t ? k : 0); Grid.SetColumnSpan(c, t && w ? 2 : 1); if (!t || w || k == 1) { r++; k = 0; } else k = 1; } for (int i = 0; i <= r; i++) g.RowDefinitions.Add(new RowDefinition(GridLength.Auto)); }
        Lay(true); g.SizeChanged += (_, e) => Lay(e.NewSize.Width >= 980); return g;
    }
    void Heads()
    {
        _kinds.Children.Clear(); foreach (var (k, t) in Names.Where(n => _allow.Contains(n.K))) { bool on = k == _p.K, ok = k != Kind.Donut || _p.CanDonut; var b = new Button { Content = t, FontSize = 12, FontWeight = on ? FontWeight.Bold : FontWeight.Normal, Padding = new Thickness(10, 4), Margin = new Thickness(0, 0, 4, 4), CornerRadius = new CornerRadius(8), Background = Ui.C(on ? "#0F172A" : "#F1F5F9"), Foreground = Ui.C(on ? "#FFFFFF" : ok ? "#334155" : "#A8B3C2"), BorderThickness = new Thickness(0), IsEnabled = ok }; if (!ok) ToolTip.SetTip(b, "الدايرة للقيم الموجبة بس"); b.Click += (_, _) => Shape = k; _kinds.Children.Add(b); }
        var z = new Button { Content = "⛶ تكبير", FontSize = 12, Padding = new Thickness(10, 4), Margin = new Thickness(0, 0, 4, 4), CornerRadius = new CornerRadius(8), Background = Brushes.White, BorderBrush = Ui.C("#CBD5E1"), BorderThickness = new Thickness(1) }; z.Click += (_, _) => Big(); if (!_big) _kinds.Children.Add(z);
    }
    bool _big;
    void Big()
    {
        if (TopLevel.GetTopLevel(this) is not Window w) return; var c = new ChartBox(_title, _hint, _allow, 470, _p.Fmt, _p.ByCat, _p.Unit) { _big = true, Margin = new Thickness(0) }; c._p.K = _p.K; c.Set(_p.Labels, _p.S); var f = new Form(_title, 1180, "", null); f.Body.Children.Add(c); _ = f.ShowDialog(w);
    }
    void Legend()
    {
        _legend.Children.Clear(); if (_p.ByCat || _p.S.Length < 2) return; foreach (var s in _p.S)
        {
            bool off = _p.Off.Contains(s.Name); var b = new Button { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(4, 2), Margin = new Thickness(0, 0, 14, 0), Cursor = new Cursor(StandardCursorType.Hand), Opacity = off ? .4 : 1, Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = Ui.C(s.Color), VerticalAlignment = VerticalAlignment.Center }, Ui.Text(s.Name, 12.5, "#334155") } } };
            ToolTip.SetTip(b, off ? "دوس تظهرها" : "دوس تخفيها"); b.Click += (_, _) => { if (!_p.Off.Remove(s.Name) && _p.S.Length - _p.Off.Count > 1) _p.Off.Add(s.Name); Legend(); _p.Start(); }; _legend.Children.Add(b);
        }
    }

    /// <summary>الرسم نفسه.</summary>
    public sealed class Plot : Control
    {
        public string[] Labels = Array.Empty<string>(); public Series[] S = Array.Empty<Series>(); public readonly HashSet<string> Off = new(); public Kind K; public bool ByCat; public string Unit = ""; public Func<double, string> Fmt = Ui.Money;
        public static bool Animate = true; int _hot = -1; Point _at; double _t = 1; DateTime _t0; DispatcherTimer? _tm; static readonly Typeface F = new("Cairo, Tahoma, Segoe UI"), FB = new(new FontFamily("Cairo, Tahoma, Segoe UI"), FontStyle.Normal, FontWeight.Bold);
        public Plot() { FlowDirection = FlowDirection.LeftToRight; ClipToBounds = true; PointerMoved += (_, e) => { _at = e.GetPosition(this); int h = Hit(_at); _hot = h; InvalidateVisual(); }; PointerExited += (_, _) => { _hot = -1; InvalidateVisual(); }; }
        public bool CanDonut => S.Length > 0 && S[0].Values.Any(v => v > 0) && S[0].Values.All(v => !(v < 0));
        /// <summary>الأعمدة بتطلع من تحت في أقل من نص ثانية.</summary>
        public void Start() { _hot = -1; _tm?.Stop(); if (!Animate) { _t = 1; InvalidateVisual(); return; } _t = 0; _t0 = DateTime.Now; _tm = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) }; _tm.Tick += (_, _) => { double x = Math.Min(1, (DateTime.Now - _t0).TotalMilliseconds / 420); _t = 1 - Math.Pow(1 - x, 3); if (x >= 1) _tm!.Stop(); InvalidateVisual(); }; _tm.Start(); InvalidateVisual(); }

        Series[] On => S.Where(s => !Off.Contains(s.Name)).ToArray();
        static double[] Cum(double[] v) { double a = 0; int last = Array.FindLastIndex(v, x => !double.IsNaN(x) && x != 0); return v.Select((x, i) => i > last ? double.NaN : a += double.IsNaN(x) ? 0 : x).ToArray(); }
        double[] Vals(Series s) => K == Kind.Cumulative ? Cum(s.Values) : s.Values;
        /// <summary>التصنيفات الكتير في الدايرة: أكبر 6 والباقي مع بعض.</summary>
        List<(string L, double V, string C)> Slices() { var a = Labels.Select((l, i) => (l, V: S[0].Values[i], C: Pal[i % Pal.Length])).Where(x => x.V > 0).ToList(); if (a.Count <= 7) return a.Select(x => (x.l, x.V, x.C)).ToList(); var o = a.OrderByDescending(x => x.V).ToList(); var r = o.Take(6).Select((x, i) => (x.l, x.V, Pal[i])).ToList(); r.Add(($"الباقي ({o.Count - 6})", o.Skip(6).Sum(x => x.V), Past)); return r; }

        static string Short(double v) { double a = Math.Abs(v); string N(double x) => x.ToString("0.##", CultureInfo.InvariantCulture); return a >= 1e9 ? N(v / 1e9) + " مليار" : a >= 1e6 ? N(v / 1e6) + " مليون" : a >= 1e4 ? N(v / 1e3) + " ألف" : a >= 1000 ? v.ToString("#,##0", CultureInfo.InvariantCulture) : N(v); }
        FormattedText T(string t, double sz, string c, bool b = false) => new(t, CultureInfo.InvariantCulture, FlowDirection.RightToLeft, b ? FB : F, sz, Ui.C(c));
        static void Put(DrawingContext g, FormattedText t, double x, double y, double ax = 0) => g.DrawText(t, new Point(x - t.Width * ax, y));
        string Fit(string s, double sz, double w) { if (T(s, sz, "#000000").Width <= w) return s; int n = s.Length; while (n > 1 && T(s[..n] + "…", sz, "#000000").Width > w) n--; return s[..n] + "…"; }
        static (double Lo, double Hi, double Step) Scale(double lo, double hi) { if (hi <= 0 && lo >= 0) return (0, 1, .5); lo = Math.Min(0, lo); hi = Math.Max(0, hi); double raw = (hi - lo) / 5, m = Math.Pow(10, Math.Floor(Math.Log10(raw))), f = raw / m, st = (f <= 1 ? 1 : f <= 2 ? 2 : f <= 2.5 ? 2.5 : f <= 5 ? 5 : 10) * m; return (Math.Floor(lo / st) * st, Math.Ceiling(hi / st) * st, st); }
        IBrush Fill(string c, bool dim, bool vertical = true) { var a = Color.Parse(c); byte o = (byte)(dim ? 80 : 255); return new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = vertical ? new RelativePoint(0, 1, RelativeUnit.Relative) : new RelativePoint(1, 0, RelativeUnit.Relative), GradientStops = { new GradientStop(Color.FromArgb(o, (byte)(a.R + (255 - a.R) * .12), (byte)(a.G + (255 - a.G) * .12), (byte)(a.B + (255 - a.B) * .12)), 0), new GradientStop(Color.FromArgb(o, a.R, a.G, a.B), 1) } }; }

        const double Top = 14, Bot = 30, Rt = 66, Lf = 12; Rect Area => new(Lf, Top, Math.Max(10, Bounds.Width - Lf - Rt), Math.Max(10, Bounds.Height - Top - Bot));
        double Cx(int i) { var a = Area; return a.Right - a.Width * (i + .5) / Math.Max(1, Labels.Length); }
        double RowH => Math.Max(10, (Bounds.Height - 8) / Math.Max(1, Labels.Length));
        int Hit(Point p)
        {
            if (S.Length == 0 || Labels.Length == 0) return -1; if (K == Kind.Bar) { int r = (int)((p.Y - 4) / RowH); return r >= 0 && r < Labels.Length ? r : -1; }
            if (K == Kind.Donut) { var (c, ro, ri) = Ring(); double dx = p.X - c.X, dy = p.Y - c.Y, d = Math.Sqrt(dx * dx + dy * dy); var sl = Slices(); if (d > ri - 4 && d < ro + 8) { double an = (Math.Atan2(dy, dx) * 180 / Math.PI + 450) % 360, sum = sl.Sum(x => x.V), a = 0; for (int i = 0; i < sl.Count; i++) { a += sl[i].V / sum * 360; if (an <= a) return i; } } for (int i = 0; i < sl.Count; i++) if (LegendRow(i).Contains(p)) return i; return -1; }
            var ar = Area; if (p.X < ar.X || p.X > ar.Right) return -1; return Math.Clamp((int)((ar.Right - p.X) / (ar.Width / Labels.Length)), 0, Labels.Length - 1);
        }
        (Point C, double Ro, double Ri) Ring() { double r = Math.Min(Bounds.Height / 2 - 14, Bounds.Width * .24); r = Math.Max(20, r); return (new Point(Bounds.Width - r - 20, Bounds.Height / 2), r, r * .64); }
        Rect LegendRow(int i) { var (c, r, _) = Ring(); int n = Math.Max(1, Slices().Count); double h = Math.Min(32, (Bounds.Height - 10) / n), y = Bounds.Height / 2 - h * n / 2 + i * h; return new Rect(6, y, Math.Max(20, c.X - r - 30), h); }

        public override void Render(DrawingContext g)
        {
            g.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size)); if (S.Length == 0 || Labels.Length == 0 || S.All(s => s.Values.All(v => double.IsNaN(v) || v == 0))) { var e = T("لسه مفيش بيانات في الفترة دي", 14, "#94A3B8", true); Put(g, e, Bounds.Width / 2, Bounds.Height / 2 - e.Height / 2, .5); return; }
            if (K == Kind.Donut && CanDonut) Donut(g); else if (K == Kind.Bar) BarsH(g); else Axis(g);
        }
        void Axis(DrawingContext g)
        {
            var a = Area; var on = On; var v = on.Select(Vals).ToArray(); int n = Labels.Length; double lo = 0, hi = 0;
            if (K == Kind.Stacked) for (int i = 0; i < n; i++) { hi = Math.Max(hi, v.Sum(x => Math.Max(0, Z(x[i])))); lo = Math.Min(lo, v.Sum(x => Math.Min(0, Z(x[i])))); } else foreach (var x in v.SelectMany(x => x)) if (!double.IsNaN(x)) { hi = Math.Max(hi, x); lo = Math.Min(lo, x); }
            var (l, h, st) = Scale(lo, hi); double Y(double x) => a.Bottom - a.Height * (x - l) / (h - l); double y0 = Y(0); var grid = new Pen(Ui.C("#EEF2F6"), 1);
            for (double t = l; t <= h + st / 2; t += st) { double y = Math.Round(Y(t)) + .5; if (Math.Abs(t) > st / 1000) g.DrawLine(grid, new Point(a.X, y), new Point(a.Right, y)); var tx = T(Short(Math.Abs(t) < st / 1000 ? 0 : t) + Unit, 11, "#64748B"); Put(g, tx, a.Right + 8, y - tx.Height / 2); }
            double slot = a.Width / n; if (_hot >= 0) g.DrawRectangle(Ui.C("#F1F5F9"), null, new Rect(Cx(_hot) - slot / 2 + 1, a.Y, Math.Max(1, slot - 2), a.Height), 6, 6);
            if (K is Kind.Column or Kind.Stacked)
            {
                double bw = Math.Clamp(slot * .68 / (K == Kind.Stacked ? 1 : on.Length) - 2, 3, 28); for (int i = 0; i < n; i++)
                {
                    bool dim = _hot >= 0 && _hot != i; double up = 0, dn = 0, x0 = Cx(i) + (bw + 2) * on.Length / 2; for (int k = 0; k < on.Length; k++)
                    {
                        double q = Z(v[k][i]) * _t; if (q == 0) continue; if (K == Kind.Column) { double x = x0 - (bw + 2) * (k + 1) + 1; Col(g, x, y0, Y(q), bw, Fill(on[k].Color, dim), true); }
                        else { double b0 = q > 0 ? up : dn, b1 = b0 + q; if (q > 0) up = b1; else dn = b1; bool end = !Enumerable.Range(k + 1, on.Length - k - 1).Any(j => Math.Sign(Z(v[j][i])) == Math.Sign(q)); double gap = b0 != 0 ? 2 * Math.Sign(q) : 0; Col(g, Cx(i) - bw / 2, Y(b0) - gap, Y(b1), bw, Fill(on[k].Color, dim), end); }
                    }
                }
            }
            else for (int k = 0; k < on.Length; k++) Path(g, v[k], on[k].Color, Y, y0, K == Kind.Area || K == Kind.Cumulative && on.Length == 1);
            g.DrawLine(new Pen(Ui.C("#CBD5E1"), 1), new Point(a.X, Math.Round(y0) + .5), new Point(a.Right, Math.Round(y0) + .5)); double need = Labels.Max(x => T(x, 11.5, "#000000").Width) + 1; int step = Math.Max(1, (int)Math.Ceiling(Math.Min(need, 110) / slot));
            for (int i = 0; i < n; i += step) { var t = T(Fit(Labels[i], 11.5, slot * step - 1), 11.5, i == _hot ? "#0F172A" : "#64748B", i == _hot); Put(g, t, Cx(i), a.Bottom + 7, .5); }
            if (_hot < 0) return; double cx = Cx(_hot); if (K is not (Kind.Column or Kind.Stacked)) { g.DrawLine(new Pen(Ui.C("#94A3B8"), 1, new DashStyle(new double[] { 3, 3 }, 0)), new Point(cx, a.Y), new Point(cx, a.Bottom)); for (int k = 0; k < on.Length; k++) if (!double.IsNaN(v[k][_hot])) g.DrawEllipse(Ui.C(on[k].Color), new Pen(Brushes.White, 2), new Point(cx, Y(v[k][_hot])), 5.5, 5.5); }
            var tip = on.Select((s, k) => (s.Name, double.IsNaN(v[k][_hot]) ? "—" : Fmt(v[k][_hot]) + Unit, s.Color)).ToList(); if (K == Kind.Stacked && on.Length > 1) tip.Add(("الإجمالي", Fmt(v.Sum(x => Z(x[_hot]))) + Unit, "")); Tip(g, Labels[_hot], tip, cx);
        }
        static double Z(double x) => double.IsNaN(x) ? 0 : x;
        /// <summary>عمود طرفه البعيد مدوّر وقاعدته مربعة.</summary>
        static void Col(DrawingContext g, double x, double yb, double ye, double w, IBrush f, bool round) { double t = Math.Min(yb, ye), h = Math.Abs(yb - ye); if (h < .4) return; double r = round ? Math.Min(4, Math.Min(h, w / 2)) : 0; bool up = ye < yb; g.DrawRectangle(f, null, new RoundedRect(new Rect(x, t, w, h), up ? r : 0, up ? r : 0, up ? 0 : r, up ? 0 : r)); }
        void Path(DrawingContext g, double[] v, string color, Func<double, double> Y, double y0, bool area)
        {
            var seg = new List<List<Point>>(); List<Point>? c = null; for (int i = 0; i < v.Length; i++) { if (double.IsNaN(v[i])) { c = null; continue; } if (c == null) seg.Add(c = new()); double y = Y(v[i]); c.Add(new Point(Cx(i), y0 + (y - y0) * _t)); }
            foreach (var p in seg)
            {
                if (p.Count == 1) { g.DrawEllipse(Ui.C(color), new Pen(Brushes.White, 2), p[0], 5, 5); continue; } StreamGeometry Geo(bool close) { var o = new StreamGeometry(); using var x = o.Open(); x.BeginFigure(p[0], close); var m = Slopes(p); for (int i = 1; i < p.Count; i++) { double dx = (p[i].X - p[i - 1].X) / 3; x.CubicBezierTo(new Point(p[i - 1].X + dx, p[i - 1].Y + m[i - 1] * dx), new Point(p[i].X - dx, p[i].Y - m[i] * dx), p[i]); } if (close) { x.LineTo(new Point(p[^1].X, y0)); x.LineTo(new Point(p[0].X, y0)); } x.EndFigure(close); return o; }
                var a = Color.Parse(color); if (area) g.DrawGeometry(new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative), GradientStops = { new GradientStop(Color.FromArgb(70, a.R, a.G, a.B), 0), new GradientStop(Color.FromArgb(6, a.R, a.G, a.B), 1) } }, null, Geo(true)); g.DrawGeometry(null, new Pen(Ui.C(color), 2.4, lineCap: PenLineCap.Round), Geo(false));
            }
        }
        /// <summary>منحنى ناعم مابيطلعش فوق أعلى نقطة ولا تحت أقل نقطة (monotone).</summary>
        static double[] Slopes(List<Point> p) { int n = p.Count; var d = new double[n - 1]; for (int i = 0; i < n - 1; i++) d[i] = (p[i + 1].Y - p[i].Y) / (p[i + 1].X - p[i].X); var m = new double[n]; m[0] = d[0]; m[n - 1] = d[n - 2]; for (int i = 1; i < n - 1; i++) m[i] = d[i - 1] * d[i] <= 0 ? 0 : 2 * d[i - 1] * d[i] / (d[i - 1] + d[i]); return m; }
        void BarsH(DrawingContext g)
        {
            var on = On; int n = Labels.Length; double lw = Math.Min(Bounds.Width * .34, Labels.Max(x => T(x, 12.5, "#000000").Width) + 14), vw = on.SelectMany(s => s.Values).Where(x => !double.IsNaN(x)).Select(x => T(Fmt(x) + Unit, 12, "#000000", true).Width).DefaultIfEmpty(40).Max() + 14, w = Math.Max(20, Bounds.Width - lw - vw - 8), mx = Math.Max(1e-9, on.SelectMany(s => s.Values).Where(x => !double.IsNaN(x)).Select(Math.Abs).DefaultIfEmpty(1).Max()), bh = Math.Clamp(RowH * .62 / on.Length - 2, 3, 20), xr = Bounds.Width - lw;
            for (int i = 0; i < n; i++)
            {
                double y = 4 + RowH * i, cy = y + RowH / 2; bool dim = _hot >= 0 && _hot != i; if (_hot == i) g.DrawRectangle(Ui.C("#F1F5F9"), null, new Rect(2, y, Bounds.Width - 4, RowH), 6, 6); if (RowH >= 13) { var t = T(Fit(Labels[i], 12.5, lw - 12), 12.5, dim ? "#94A3B8" : "#334155", _hot == i); Put(g, t, Bounds.Width - 6, cy - t.Height / 2, 1); }
                for (int k = 0; k < on.Length; k++) { double q = Z(on[k].Values[i]); double yy = cy - (bh + 2) * on.Length / 2 + (bh + 2) * k + 1; g.DrawRectangle(Ui.C("#F1F5F9"), null, new Rect(xr - w, yy, w, bh), 4, 4); double bw = w * Math.Abs(q) / mx * _t; if (bw > .5) { double r = Math.Min(4, Math.Min(bw, bh / 2)); g.DrawRectangle(Fill(q < 0 ? "#EC4647" : on[k].Color, dim, false), null, new RoundedRect(new Rect(xr - bw, yy, bw, bh), r, 0, 0, r)); } if (bh >= 9) { var vt = T(Fmt(q) + Unit, 12, dim ? "#94A3B8" : "#0F172A", true); Put(g, vt, xr - w - 8, yy + bh / 2 - vt.Height / 2, 1); } }
            }
            if (_hot >= 0 && (bh < 9 || on.Length > 1)) Tip(g, Labels[_hot], on.Select(s => (s.Name, Fmt(Z(s.Values[_hot])) + Unit, s.Color)).ToList(), Bounds.Width / 2);
        }
        void Donut(DrawingContext g)
        {
            var sl = Slices(); double sum = sl.Sum(x => x.V), a = -90; var (c, ro, ri) = Ring(); for (int i = 0; i < sl.Count; i++)
            {
                double sw = sl[i].V / sum * 360 * _t, gap = sl.Count > 1 ? Math.Min(sw * .3, 2 / ro * 180 / Math.PI) : 0, r = ro + (_hot == i ? 6 : 0); if (sw >= 359.9) g.DrawEllipse(null, new Pen(Ui.C(sl[i].C), r - ri), c, (r + ri) / 2, (r + ri) / 2); else if (sw > .05) { Point P(double an, double rr) => new(c.X + rr * Math.Cos(an * Math.PI / 180), c.Y + rr * Math.Sin(an * Math.PI / 180)); double s0 = a + gap / 2, s1 = a + sw - gap / 2; var o = new StreamGeometry(); using (var x = o.Open()) { x.BeginFigure(P(s0, r), true); x.ArcTo(P(s1, r), new Size(r, r), 0, s1 - s0 > 180, SweepDirection.Clockwise); x.LineTo(P(s1, ri)); x.ArcTo(P(s0, ri), new Size(ri, ri), 0, s1 - s0 > 180, SweepDirection.CounterClockwise); x.EndFigure(true); } g.DrawGeometry(new SolidColorBrush(Color.Parse(sl[i].C), _hot >= 0 && _hot != i ? .35 : 1), null, o); } a += sw;
            }
            var h = _hot >= 0 && _hot < sl.Count ? sl[_hot] : ("الإجمالي", sum, ""); var t1 = T(Fit(h.Item1, 12, ri * 1.7), 12, "#64748B"); var t2 = T(Fmt(h.Item2), 20, "#0F172A", true); if (t2.Width > ri * 1.75) t2 = T(Short(h.Item2), 20, "#0F172A", true); Put(g, t1, c.X, c.Y - t2.Height / 2 - t1.Height + 2, .5); Put(g, t2, c.X, c.Y - t2.Height / 2 + 4, .5); if (_hot >= 0) { var t3 = T($"{h.Item2 / sum * 100:0.#}%", 12.5, "#334155", true); Put(g, t3, c.X, c.Y + t2.Height / 2 + 2, .5); }
            for (int i = 0; i < sl.Count; i++) { var r = LegendRow(i); bool dim = _hot >= 0 && _hot != i; if (_hot == i) g.DrawRectangle(Ui.C("#F1F5F9"), null, r, 6, 6); double cy = r.Center.Y; g.DrawRectangle(Ui.C(sl[i].C), null, new Rect(r.Right - 20, cy - 6, 12, 12), 3, 3); var p = T($"{sl[i].V / sum * 100:0.#}%", 12.5, dim ? "#94A3B8" : "#0F172A", true); var v = T(Fmt(sl[i].V) + Unit, 12, dim ? "#94A3B8" : "#64748B"); double x = r.X + 8; Put(g, p, x, cy - p.Height / 2); bool wide = r.Width > 260; if (wide) Put(g, v, x + 54, cy - v.Height / 2); double nw = r.Width - 90 - (wide ? v.Width + 14 : 0); var nm = T(Fit(sl[i].L, 12.5, Math.Max(20, nw)), 12.5, dim ? "#94A3B8" : "#334155"); Put(g, nm, r.Right - 28, cy - nm.Height / 2, 1); }
        }
        void Tip(DrawingContext g, string head, List<(string N, string V, string C)> l, double cx)
        {
            var h = T(head, 12.5, "#FFFFFF", true); var ns = l.Select(x => T(x.N, 12, "#CBD5E1")).ToList(); var vs = l.Select(x => T(x.V, 12.5, "#FFFFFF", true)).ToList(); double nw = ns.Max(x => x.Width), vw = vs.Max(x => x.Width), w = Math.Max(h.Width, nw + vw + 40) + 24, hh = 34 + l.Count * 21, x0 = cx + 16; if (x0 + w > Bounds.Width - 4) x0 = cx - w - 16; x0 = Math.Clamp(x0, 4, Math.Max(4, Bounds.Width - w - 4)); double y0 = Math.Clamp(_at.Y - hh - 10, 4, Math.Max(4, Bounds.Height - hh - 4));
            g.DrawRectangle(Ui.C("#0F172A"), null, new RoundedRect(new Rect(x0, y0, w, hh), 9), BoxShadows.Parse("0 6 18 0 #0F172A40")); Put(g, h, x0 + w - 12, y0 + 7, 1); for (int i = 0; i < l.Count; i++) { double y = y0 + 30 + i * 21; if (l[i].C != "") g.DrawRectangle(Ui.C(l[i].C), null, new Rect(x0 + w - 22, y + 4, 10, 10), 3, 3); Put(g, ns[i], x0 + w - 28, y, 1); Put(g, vs[i], x0 + 12, y); }
        }
    }
}
