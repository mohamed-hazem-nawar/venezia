namespace VeneziaErp.Logic;

/// <summary>
/// منطق التكاليف — مطابق لـ sales/costing.py بالظبط، بشكل C#.
/// المعادلات المرجعية (طروادة): تكلفة التعبئة للمتر، المتوسط المرجّح المتحرك، تكلفة المتر للمنتج التام.
/// صفر اختراع — كل معادلة منقولة من costing.py حرفيًا، ومتحقّق منها رقم برقم بالاختبار.
/// </summary>
public static class Costing
{
    // تقريب مطابق لـ Python round (banker's rounding = ToEven، وهو الافتراضي في C# Math.Round)
    public static double R2(double x) => Math.Round(x, 2, MidpointRounding.ToEven);
    public static double R4(double x) => Math.Round(x, 4, MidpointRounding.ToEven);

    // ---------------------------------------------- تكلفة التعبئة للمتر (meter_cost_from_bom)
    /// <summary>
    /// تكلفة التعبئة للمتر = تكلفة الكرتون + تكلفة البالتة (المعادلة المرجعية من طروادة).
    /// الكرتون/م = (سعر الكرتونة × (1 + الهالك)) ÷ أمتار الكرتونة
    /// البالتة/م = سعر البالتة ÷ (أمتار الكرتونة × كراتين/بالتة)
    /// </summary>
    public static (double CartonPerM, double PalletPerM, double TotalPerM) MeterCostFromBom(
        double cartonPrice, double cartonMeters, double cartonsPerPallet, double palletPrice, double wastePct = 2)
    {
        double cm = cartonMeters, cpp = cartonsPerPallet;
        double cartonM = cm > 0 ? cartonPrice * (1 + wastePct / 100.0) / cm : 0;
        double palletM = (cm > 0 && cpp > 0) ? palletPrice / (cm * cpp) : 0;
        return (R4(cartonM), R4(palletM), R4(cartonM + palletM));
    }

    // ---------------------------------------------- كارتة الصنف بالمتوسط المرجّح المتحرك (item_card)
    /// <summary>حركة مخزن لحساب الكارتة: الكمية (+ وارد / - منصرف) وسعر الوحدة (0 = غير مسعّر).</summary>
    public readonly record struct Move(double Qty, double Cost, string Kind = "", string Ref = "", string Party = "", string Date = "");

    /// <summary>صف في كارتة الصنف بعد تطبيق المتوسط المرجّح.</summary>
    public readonly record struct CardRow(string Date, string Kind, string Permit, string Party,
        double Qty, double Price, bool Priced, double Value, double Bal, double Avg);

    /// <summary>ملخص الكارتة: الرصيد، المتوسط، القيمة.</summary>
    public readonly record struct CardHead(double Balance, double Avg, double Value);

    /// <summary>
    /// المتوسط المرجّح المتحرك — منقول حرفيًا من costing.item_card:
    /// وارد (q>0): السعر = سعر الوحدة لو موجود، وإلا المتوسط الحالي (= إذن «غير مسعّر» يدخل بالمتوسط الحالي).
    ///            المتوسط الجديد = (الرصيد×المتوسط + الكمية×السعر) ÷ (الرصيد+الكمية).
    /// منصرف (q<=0): الرصيد ينقص، القيمة بالمتوسط الحالي، والحركة تُعتبر مسعّرة.
    /// </summary>
    public static (CardHead Head, List<CardRow> Rows) ItemCard(IEnumerable<Move> moves)
    {
        double bal = 0, avg = 0;
        var rows = new List<CardRow>();
        foreach (var m in moves)
        {
            double q = m.Qty, cost = m.Cost;
            double value; bool priced;
            if (q > 0)
            {
                double p = cost != 0 ? cost : avg;
                double b0 = Math.Max(bal, 0);      // الرصيد السالب مالوش قيمة
                avg = (b0 * avg + q * p) / (b0 + q);
                bal += q;
                value = R2(q * p); priced = cost != 0;
                rows.Add(new CardRow(m.Date, m.Kind, m.Ref, m.Party, R4(q), R4(cost != 0 ? cost : 0 /*price col*/), priced, value, R4(bal), R4(avg)));
                // ملاحظة: البايثون بيعرض price = cost وقت الوارد (مش p). نلتزم بنفس العرض:
                rows[^1] = rows[^1] with { Price = R4(cost) };
            }
            else
            {
                bal += q;
                value = R2(q * avg); priced = true;
                rows.Add(new CardRow(m.Date, m.Kind, m.Ref, m.Party, R4(q), R4(avg), priced, value, R4(bal), R4(avg)));
            }
        }
        var head = new CardHead(R4(bal), R4(avg), R2(bal * avg));
        return (head, rows);
    }

    // ---------------------------------------------- تكلفة المتر للمنتج التام (product_meter_cost)
    /// <summary>
    /// تكلفة المتر المربع للمنتج التام = أحبار (بطاقة التصميم) + تعبئة (BOM المقاس).
    /// منقول من costing.product_meter_cost.
    /// </summary>
    public static (double Ink, double Packaging, double Total) ProductMeterCost(double inkCostM2, double packagingPerM)
    {
        double ink = R4(inkCostM2);
        double pack = R4(packagingPerM);
        return (ink, pack, R4(ink + pack));
    }
}
