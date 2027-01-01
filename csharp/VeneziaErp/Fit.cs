using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace VeneziaErp;

/// <summary>العرض على أي مقاس شاشة: سكرول رأسي وأفقي لما المساحة تقل عن اللي الشاشة محتاجاه، ونوافذ على قد الشاشة.</summary>
public static class Fit
{
    /// <summary>المحتوى بيملا المساحة، ولو أصغر من (minW × minH) يفضل بمقاسه المقروء ويطلع سكرول.</summary>
    public static ScrollViewer Scroll(Control body, double minW, double minH)
    {
        var sv = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, AllowAutoHide = false, Content = body };
        void Set(Size s)
        {
            if (s.Width < 10 || s.Height < 10) return;
            var m = body.Margin; bool vs = s.Height < minH, hs = s.Width - (vs ? 18 : 0) < minW; if (hs && !vs) vs = s.Height - 18 < minH;
            sv.VerticalScrollBarVisibility = vs ? ScrollBarVisibility.Visible : ScrollBarVisibility.Disabled; sv.HorizontalScrollBarVisibility = hs ? ScrollBarVisibility.Visible : ScrollBarVisibility.Disabled;
            body.Width = hs ? minW - m.Left - m.Right : double.NaN; body.Height = vs ? minH - m.Top - m.Bottom : double.NaN;
        }
        sv.SizeChanged += (_, e) => Set(e.NewSize);
        return sv;
    }

    /// <summary>أقصى ارتفاع على محتوى النافذة مش على النافذة نفسها: ويندوز بيطبّق MaxHeight على التكبير كمان، فالنافذة ماكانتش بتملى الشاشة.</summary>
    public static void Cap(Window w, double h)
    {
        if (w.Content is not Control c) return; h = Math.Min(h, c.MaxHeight); void Set() => c.MaxHeight = w.SizeToContent == SizeToContent.Manual || w.WindowState == WindowState.Maximized ? double.PositiveInfinity : h;
        var st = w.SizeToContent; Set(); w.PropertyChanged += (_, e) => { if (e.Property == Window.WindowStateProperty) w.SizeToContent = w.WindowState == WindowState.Maximized ? SizeToContent.Manual : st; if (e.Property == Window.SizeToContentProperty || e.Property == Window.WindowStateProperty) Set(); };
    }

    /// <summary>مرة واحدة عند بدء البرنامج: أي نافذة ماتزيدش عن الشاشة، والعجلة فوق قايمة ماتغيّرش الاختيار بالغلط.</summary>
    public static void Install()
    {
        Control.LoadedEvent.AddClassHandler<Window>((w, _) =>
        {
            // شباك واحد بس تحت في شريط ويندوز: الفورمات تبع شباكها، ولو اتصغّرت بيتصغّر البرنامج كله معاها
            if (w.Owner is Window own) { w.ShowInTaskbar = false; w.PropertyChanged += (_, e) => { if (e.Property == Window.WindowStateProperty && w.WindowState == WindowState.Minimized) { w.WindowState = WindowState.Normal; own.WindowState = WindowState.Minimized; } }; }
            try
            {
                if (w.Screens.ScreenFromWindow(w) is not { } s) return; double k = s.Scaling <= 0 ? 1 : s.Scaling, sw = s.WorkingArea.Width / k, sh = s.WorkingArea.Height / k - 34;
                if (w is MainWindow) { if (w.Width > sw || w.Height > sh || sw < 1500) w.WindowState = WindowState.Maximized; return; }
                bool big = w.Bounds.Width > sw || w.Bounds.Height > sh; Cap(w, sh);
                if (big) { if (w.Width > sw) w.Width = sw; if (w.Height > sh) w.Height = sh; w.Position = new PixelPoint(s.WorkingArea.X + 4, s.WorkingArea.Y + 4); }
                else { var a = s.WorkingArea; int pw = (int)(w.Bounds.Width * k), ph = (int)((w.Bounds.Height + 34) * k), x = Math.Max(a.X, Math.Min(w.Position.X, a.Right - pw)), y = Math.Max(a.Y, Math.Min(w.Position.Y, a.Bottom - ph)); if (x != w.Position.X || y != w.Position.Y) w.Position = new PixelPoint(x, y); }   // نافذة صغيرة نازلة تحت الشاشة
            }
            catch { /* شاشة من غير بيانات */ }
        });
        InputElement.PointerWheelChangedEvent.AddClassHandler<ComboBox>((c, e) =>
        {
            if (c.IsDropDownOpen || c.Parent is not Interactive p) return;
            e.Handled = true; for (Avalonia.Visual? v = Avalonia.VisualTree.VisualExtensions.GetVisualParent(c); v != null; v = Avalonia.VisualTree.VisualExtensions.GetVisualParent(v))
                if (v is ScrollViewer sv && sv.Extent.Height > sv.Viewport.Height + 1) { sv.Offset = new Vector(sv.Offset.X, sv.Offset.Y - e.Delta.Y * 60); break; }
        }, RoutingStrategies.Tunnel);
    }
}
