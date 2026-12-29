namespace VeneziaErp.Logic;

/// <summary>
/// منطق المالية والمحاسبة — مطابق لـ sales/finance.py و form41.py بالظبط.
/// الإهلاك (القسط الثابت)، الخصم والتحصيل (نموذج 41)، قيد الفاتورة، تصنيف الحسابات. صفر اختراع.
/// </summary>
public static class Finance
{
    public static double R2(double x) => Math.Round(x, 2, MidpointRounding.ToEven);

    // ---------------------------------------------- الإهلاك (asset_depreciation)
    /// <summary>عدد الشهور بين تاريخين (months_between): max(0, سنوات×12 + فرق الشهور).</summary>
    public static int MonthsBetween(int y1, int m1, int y2, int m2) => Math.Max(0, (y2 - y1) * 12 + (m2 - m1));

    public readonly record struct Depreciation(double Monthly, double Accumulated, double Book, int Months);

    /// <summary>
    /// إهلاك القسط الثابت — منقول من finance.asset_depreciation:
    /// القابل للإهلاك = التكلفة − القيمة التخريدية؛ الشهري = القابل ÷ (العمر×12)؛
    /// الشهور = أقل من (العمر×12) والشهور الفعلية؛ المجمع = أقل من القابل و(الشهري×الشهور)؛ الدفترية = التكلفة − المجمع.
    /// </summary>
    public static Depreciation AssetDepreciation(double cost, double salvage, int lifeYears,
        int purchaseYear, int purchaseMonth, int untilYear, int untilMonth)
    {
        double depreciable = Math.Max(0.0, R2(cost - salvage));
        double monthly = lifeYears != 0 ? R2(depreciable / (lifeYears * 12)) : 0.0;
        int months = Math.Min(lifeYears * 12, MonthsBetween(purchaseYear, purchaseMonth, untilYear, untilMonth));
        double accumulated = Math.Min(depreciable, R2(monthly * months));
        double book = R2(cost - accumulated);
        return new Depreciation(monthly, accumulated, book, months);
    }

    // ---------------------------------------------- الخصم والتحصيل — نموذج 41 (form41.DEAL_RATES)
    /// <summary>نسب الخصم والتحصيل حسب نوع التعامل — منقولة حرفيًا من form41.DEAL_RATES (نسبة مئوية).</summary>
    public static readonly IReadOnlyDictionary<string, double> DealRates = new Dictionary<string, double>
    {
        ["توريدات"] = 1.0,
        ["مقاولات"] = 1.0,
        ["خدمات"] = 3.0,
        ["زيوت ومحروقات"] = 3.0,
        ["عمولة / سمسرة"] = 5.0,
        ["مهن حرة"] = 5.0,
        ["نقل وشحن"] = 1.0,
        ["مطبوعات ودعاية"] = 3.0,
        ["أخرى"] = 1.0,
    };

    /// <summary>نسبة الخصم لنوع تعامل (rate_for): القيمة من الجدول أو 1.0 افتراضيًا.</summary>
    public static double WhtRateFor(string dealType)
        => DealRates.TryGetValue((dealType ?? "").Trim(), out var r) ? r : 1.0;

    /// <summary>مبلغ الخصم = الأساس × النسبة ÷ 100.</summary>
    public static double WhtAmount(double baseAmount, string dealType) => R2(baseAmount * WhtRateFor(dealType) / 100.0);

    // ---------------------------------------------- قيد الفاتورة (invoice posting)
    public readonly record struct JournalPost(double DebitCustomer, double CreditSales, double CreditVat);

    /// <summary>
    /// قيد فاتورة البيع النهائية — منقول من finance:
    /// مدين «حساب العملاء» = الإجمالي (شامل الضريبة)؛ دائن «حساب المبيعات» = الصافي (قبل الضريبة)؛
    /// دائن «ض.ق.م المستحقة» = الضريبة. (مدين = دائن: الإجمالي = الصافي + الضريبة).
    /// </summary>
    public static JournalPost InvoicePosting(double net, double vat, double total)
        => new(R2(total), R2(net), R2(vat));

    // ---------------------------------------------- تصنيف الحسابات للقوائم المالية
    public const string AccAsset = "أصل";
    public const string AccLiability = "خصم";
    public const string AccEquity = "حقوق ملكية";
    public const string AccRevenue = "إيراد";
    public const string AccExpense = "مصروف";
}
