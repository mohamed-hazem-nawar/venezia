using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace VeneziaErp;

/// <summary>نص خلية بيتقص صح في العربي: القص الجاهز في Avalonia بيسيب «…» بس لما النص عربي أو مخلوط بأرقام. النص الكامل بيظهر لما تقف عليه بالماوس.</summary>
public class CellText : TextBlock
{
    protected override Type StyleKeyOverride => typeof(TextBlock);
    string? _cut;   // null = النص كامل
    double Wide(string s) { using var l = new TextLayout(s, new Typeface(FontFamily, FontStyle, FontWeight, FontStretch), FontSize, Foreground, flowDirection: FlowDirection); return l.WidthIncludingTrailingWhitespace; }
    protected override TextLayout CreateTextLayout(string? text) => base.CreateTextLayout(_cut ?? text);
    protected override Size MeasureOverride(Size size)
    {
        string s = Text ?? ""; _cut = null;
        if (s.Length > 1 && !double.IsInfinity(size.Width) && size.Width > 0)
        {
            string one = s.Length > 400 ? s[..400] : s;
            if (Wide(one) > size.Width + .5) { int lo = 0, hi = one.Length - 1; while (lo < hi) { int m = (lo + hi + 1) / 2; if (Wide(one[..m].TrimEnd() + "…") <= size.Width) lo = m; else hi = m - 1; } _cut = one[..lo].TrimEnd() + "…"; }
        }
        ToolTip.SetTip(this, _cut == null ? null : s); return base.MeasureOverride(size);
    }
}
