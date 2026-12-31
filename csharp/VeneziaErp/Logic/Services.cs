using System.Globalization;

namespace VeneziaErp.Logic;

/// <summary>
/// منطق المبيعات والفواتير — مطابق لـ sales/services.py بالظبط.
/// حساب سطر الفاتورة والإجماليات (calc_line / calc_totals) — صفر اختراع.
/// </summary>
public static class Services
{
    /// <summary>
    /// تقريب خانتين — مطابق لـ services.r2 في البايثون: Decimal(str(x)).quantize(0.01, ROUND_HALF_UP).
    /// مهم: البايثون بيحوّل الـ float لأقصر نص راجع (str)، فـ 2.675 → "2.675" → 2.68 (تقريب النص لأعلى)،
    /// مش 2.67 اللي بيطلع من تقريب الـ binary. بنعمل نفس الحاجة: ToString("R") ثم decimal ثم AwayFromZero.
    /// </summary>
    public static double R2(double x)
    {
        if (x == 0) return 0;
        decimal d = decimal.Parse(x.ToString("R", CultureInfo.InvariantCulture),
                                  NumberStyles.Float, CultureInfo.InvariantCulture);
        return (double)Math.Round(d, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>تقريب الأمتار المربعة لـ3 خانات (القيمة الدقيقة) — #204، مطابق لـ r3 في بايثون.</summary>
    public static double R3(double x)
    {
        if (x == 0) return 0;
        decimal d = decimal.Parse(x.ToString("R", CultureInfo.InvariantCulture),
                                  NumberStyles.Float, CultureInfo.InvariantCulture);
        return (double)Math.Round(d, 3, MidpointRounding.AwayFromZero);
    }

    /// <summary>تقريب 3 خانات (زي round(x,3) في بايثون — banker's) للكمية المحسوبة من الكراتين.</summary>
    public static double R3Round(double x) => Math.Round(x, 3, MidpointRounding.ToEven);

    public readonly record struct LineCalc(double Gross, double Net, double Vat, double Total);
    public readonly record struct Totals(double Subtotal, double Discount, double Net, double Vat, double Total);

    /// <summary>
    /// حساب سطر فاتورة (calc_line): الإجمالي = الكمية×السعر، الصافي = الإجمالي×(1−خصم٪)،
    /// الضريبة = الصافي×نسبة٪، المستحق = الصافي+الضريبة. كل خطوة بتقريب r2.
    /// </summary>
    public static LineCalc CalcLine(double qty, double price, double discountPct = 0, double vatRate = 14)
    {
        double gross = R2(qty * price);
        double net = R2(gross * (1 - discountPct / 100));
        double vat = R2(net * vatRate / 100);
        return new LineCalc(gross, net, vat, R2(net + vat));
    }

    /// <summary>
    /// إجماليات الفاتورة (calc_totals): الإجمالي قبل الخصم = مجموع gross، الصافي = مجموع net،
    /// الضريبة = مجموع vat، الخصم = الإجمالي − الصافي، المستحق = الصافي + الضريبة.
    /// </summary>
    public static Totals CalcTotals(IEnumerable<LineCalc> lines)
    {
        double sub = R2(lines.Sum(l => l.Gross));
        double net = R2(lines.Sum(l => l.Net));
        double vat = R2(lines.Sum(l => l.Vat));
        return new Totals(sub, R2(sub - net), net, vat, R2(net + vat));
    }

    /// <summary>
    /// توحيد كتابة الفرز (canon_sorting): اول/أول/1/A → أول، ثاني/تاني/2/B → ثاني،
    /// تجاري/3/C → تجاري، رابع/4/D → رابع — واللي مش معروف بيفضل زي ما هو.
    /// </summary>
    public static string CanonSorting(string? v)
    {
        string t = (v ?? "").Trim();
        if (t.Length == 0) return "";
        string u = t.Replace("ى", "ي").Replace("أ", "ا").Replace("إ", "ا");
        if (u is "1" or "A" || u.Contains("اول")) return "أول";
        if (u is "2" or "B" || u.Contains("ثاني") || u.Contains("تاني")) return "ثاني";
        if (u is "3" or "C" || u.Contains("تجار")) return "تجاري";
        if (u is "4" or "D" || u.Contains("رابع")) return "رابع";
        return t;
    }
}
