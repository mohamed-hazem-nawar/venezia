namespace VeneziaErp.Logic;

/// <summary>
/// الدورة المستندية للمبيعات — مطابقة لـ sales/cycle.py بالظبط.
/// حالات التصريح والتسليم وانتقالاتها وفحص حد الائتمان — صفر اختراع.
/// </summary>
public static class Cycle
{
    // حالات التصريح (Permit) — نفس النصوص من cycle.py
    public const string P_DRAFT = "مسودة";
    public const string P_PENDING = "بانتظار الاعتماد";
    public const string P_APPROVED = "معتمد";
    public const string P_REJECTED = "مرفوض";
    public const string P_PARTIAL = "مصروف جزئي";
    public const string P_DONE = "مصروف بالكامل";
    public const string P_CANCEL = "ملغى";

    // حالات إذن التسليم (Delivery)
    public const string D_WAIT = "بانتظار الخروج";
    public const string D_OUT = "خرجت";
    public const string D_APPROVED = "معتمد للفوترة";
    public const string D_INVOICED = "تمت الفوترة";
    public const string D_CANCEL = "ملغى";
    public const string D_ISSUED = "بانتظار إذن التسليم والفاتورة";
    public const string D_FIX = "مرتجع للمبيعات للتعديل";

    public class CycleError : Exception { public CycleError(string m) : base(m) { } }

    // ---------------------------------------------- انتقالات التصريح (منقولة من cycle.py)
    /// <summary>تقديم للاعتماد (submit_permits): مسودة/مرفوض → بانتظار الاعتماد.</summary>
    public static string Submit(string status)
    {
        if (status != P_DRAFT && status != P_REJECTED)
            throw new CycleError($"التصريح حالته «{status}» — مينفعش يتقدّم");
        return P_PENDING;
    }

    /// <summary>اعتماد (approve_permits): بانتظار الاعتماد → معتمد.</summary>
    public static string Approve(string status)
    {
        if (status != P_PENDING)
            throw new CycleError($"التصريح حالته «{status}» — لازم يكون بانتظار الاعتماد");
        return P_APPROVED;
    }

    /// <summary>رفض (reject_permit): بانتظار الاعتماد/معتمد → مرفوض.</summary>
    public static string Reject(string status)
    {
        if (status != P_PENDING && status != P_APPROVED)
            throw new CycleError($"التصريح حالته «{status}»");
        return P_REJECTED;
    }

    /// <summary>توجيه إذن الصرف للمخزن (release_to_warehouse): لازم يكون معتمد/مصروف جزئي.</summary>
    public static void EnsureReleasable(string status)
    {
        if (status != P_APPROVED && status != P_PARTIAL)
            throw new CycleError($"التصريح حالته «{status}» — لازم يكون معتمد من الحسابات");
    }

    // ---------------------------------------------- انتقالات إذن التسليم
    /// <summary>خروج من بوابة الأمن (gate exit): بانتظار الخروج → خرجت.</summary>
    public static string GateExit(string status)
    {
        if (status != D_WAIT)
            throw new CycleError($"الإذن حالته «{status}» — لازم يكون بانتظار الخروج");
        return D_OUT;
    }

    /// <summary>مراجعة المالية (review): خرجت → معتمد للفوترة.</summary>
    public static string Review(string status)
    {
        if (status != D_OUT)
            throw new CycleError($"الإذن حالته «{status}» — لازم يكون خرج من الأمن");
        return D_APPROVED;
    }

    /// <summary>الفوترة (issue): معتمد للفوترة → تمت الفوترة.</summary>
    public static string Invoice(string deliveryStatus)
    {
        if (deliveryStatus != D_APPROVED)
            throw new CycleError($"الإذن حالته «{deliveryStatus}» — لازم يكون معتمد للفوترة");
        return D_INVOICED;
    }

    // ---------------------------------------------- فحص حد الائتمان (over_credit)
    /// <summary>
    /// فحص تجاوز حد الائتمان — منقول من cycle.over_credit:
    /// الرصيد بعد الاعتماد = رصيد العميل + مجموع المعتمد غير المفوتر + إجمالي التصريح.
    /// بيتجاوز لو الرصيد بعده > الحد + 0.01 (الحد 0 = مفيش حد).
    /// </summary>
    public static bool OverCredit(double balance, double approvedUninvoiced, double permitTotal, double limit)
    {
        if (limit <= 0) return false;
        double after = balance + approvedUninvoiced + permitTotal;
        return after > limit + 0.01;
    }

    // ================================================ بناء التصريح (save_permit)
    /// <summary>متر² = round(كراتين × متر/كرتونة, 2) — نفس cycle.m2.</summary>
    public static double M2(double boxes, double mPerBox) => Services.R3(boxes * mPerBox);

    /// <summary>سطر إدخال التصريح — القيم اللي الموظف بيكتبها + بيانات الصنف المحلولة من الدليل.</summary>
    public sealed class PermitLineInput
    {
        public string Code = "";
        public double MPerBox;           // متر/كرتونة (من السطر أو من الصنف)
        public double Boxes;             // عدد الكراتين
        public double? Qty;              // أمتار (لو فاضية بتتحسب من الكراتين)
        public double? UnitPrice;        // سعر المتر (لو فاضي بياخد سعر الصنف)
        public double DiscountPct;       // خصم %
        public double VatRate = 14;      // نسبة الضريبة
        public string Tone = "";         // اللون/التون
        public double ItemPrice;         // سعر الصنف من الدليل (fallback)
        public string ItemSorting = "";  // فرز الصنف (للتحقق في التصدير)
        public string Description = "";
        public string Size = "";
        public string Color = "";
    }

    /// <summary>سطر تصريح مبني بأرقامه النهائية.</summary>
    public readonly record struct BuiltLine(int LineNo, string Code, string Description, string Size,
        string Sorting, string Color, string Tone, double MPerBox, double Boxes, double Qty,
        double UnitPrice, double DiscountPct, double Net, double VatRate, double Vat, double Total);

    /// <summary>نتيجة بناء التصريح: السطور + الإجماليات + مجاميع الكراتين والأمتار.</summary>
    public readonly record struct PermitBuild(IReadOnlyList<BuiltLine> Lines, double Subtotal,
        double Discount, double Vat, double Total, double Boxes, double Meters);

    /// <summary>
    /// بناء التصريح من سطور الإدخال — منقول حرفيًا من cycle.save_permit:
    /// تنظيف السطور (تجاهل الفاضي أو qty≤0)، تحقق فرز التصدير (أول/ثاني بس)،
    /// حساب كل سطر بـ calc_line، والإجماليات بـ calc_totals، ومجاميع الكراتين/الأمتار.
    /// </summary>
    public static PermitBuild BuildPermit(IEnumerable<PermitLineInput> lines, string channel = "local")
    {
        // 1) تنظيف السطور (زي الـ clean loop)
        var clean = new List<(PermitLineInput L, double Mpb, double Boxes, double Qty)>();
        foreach (var l in lines)
        {
            string code = (l.Code ?? "").Trim();
            if (code.Length == 0) continue;
            double mpb = l.MPerBox;
            double boxes = l.Boxes;
            double qty = (l.Qty is double q && q != 0) ? q : M2(boxes, mpb);
            if (qty <= 0) continue;
            clean.Add((l, mpb, boxes, Services.R3(qty)));
        }
        if (clean.Count == 0) throw new CycleError("التصريح فاضي — ضيف صنف بعدد كراتين");

        // 2) تحقق فرز التصدير (أول وثاني بس)
        if (channel == "export")
        {
            var bad = clean.Where(x => { var s = Services.CanonSorting(x.L.ItemSorting); return s != "أول" && s != "ثاني"; })
                           .Select(x => x.L.Code).ToList();
            if (bad.Count > 0)
                throw new CycleError($"التصدير فرز أول وثاني بس — الأصناف دي مينفعش: {string.Join("، ", bad.Take(8))}");
        }

        // 3) حساب السطور + الإجماليات
        var built = new List<BuiltLine>();
        var calcs = new List<Services.LineCalc>();
        int i = 1;
        foreach (var (l, mpb, boxes, qty) in clean)
        {
            double price = (l.UnitPrice is double up) ? up : l.ItemPrice;
            double vr = l.VatRate;
            var c = Services.CalcLine(qty, price, l.DiscountPct, vr);
            calcs.Add(c);
            built.Add(new BuiltLine(i++, l.Code, l.Description, l.Size, Services.CanonSorting(l.ItemSorting),
                l.Color, l.Tone, mpb, boxes, qty, price, l.DiscountPct, c.Net, vr, c.Vat, c.Total));
        }
        var t = Services.CalcTotals(calcs);
        double boxesTot = Services.R2(clean.Sum(x => x.Boxes));
        double metersTot = Services.R3(clean.Sum(x => x.Qty));
        return new PermitBuild(built, t.Subtotal, t.Discount, t.Vat, t.Total, boxesTot, metersTot);
    }

    // ================================================ إذن التسليم (create_delivery)
    /// <summary>سطر تصريح جاهز للصرف — القيم المحفوظة في السطر + الكمية المطلوب صرفها.</summary>
    public sealed class DeliveryLineInput
    {
        public long LineId;
        public long ItemId;
        public string Code = "";
        public double Boxes;             // كراتين السطر في التصريح
        public double DeliveredBoxes;    // المصروف قبل كده
        public double Qty;               // أمتار السطر في التصريح
        public double DeliveredQty;      // الأمتار المصروفة قبل كده
        public double MPerBox;
        public double UnitPrice;
        public double DiscountPct;
        public double VatRate = 14;
        public double DispenseBoxes;     // المطلوب صرفه دلوقتي
        public string Tone = "";
        public string Description = "", Size = "", Sorting = "", Color = "";
    }

    /// <summary>سطر إذن تسليم مبني + حركة مخزون (خصم).</summary>
    public readonly record struct BuiltDeliveryLine(long PermitLineId, long ItemId, string Code, string Description,
        string Size, string Sorting, string Color, string Tone, double MPerBox, double Boxes, double Qty,
        double UnitPrice, double DiscountPct, double Net, double VatRate, double Vat, double Total,
        double NewDeliveredBoxes, double NewDeliveredQty, double StockBoxes, double StockQty);

    public readonly record struct DeliveryBuild(IReadOnlyList<BuiltDeliveryLine> Lines, double Subtotal,
        double Discount, double Vat, double Total, double Boxes, double Meters, string PermitStatus);

    /// <summary>
    /// بناء إذن تسليم — منقول حرفيًا من cycle.create_delivery:
    /// لكل سطر: الباقي rem=r2(boxes-delivered)؛ لو المطلوب أكتر من الباقي → خطأ؛
    /// الكمية q = (الأمتار الباقية بالظبط) لو بيصرف كل الباقي، وإلا m2(b, mpb) — عشان مافيش انحراف تقريب؛
    /// حساب calc_line، تحديث المصروف، حركة مخزون سالبة، والإجماليات calc_totals.
    /// حالة التصريح = مصروف بالكامل لو كل السطور خلصت، وإلا مصروف جزئي.
    /// </summary>
    public static DeliveryBuild BuildDelivery(IEnumerable<DeliveryLineInput> permitLines)
    {
        var all = permitLines.ToList();
        var built = new List<BuiltDeliveryLine>();
        var calcs = new List<Services.LineCalc>();
        double tb = 0, tq = 0; int i = 0;
        foreach (var l in all)
        {
            double b = l.DispenseBoxes;
            if (b <= 0) continue;
            double rem = Services.R2(l.Boxes - l.DeliveredBoxes);
            if (b > rem + 1e-6)
                throw new CycleError($"الصنف {l.Code}: المطلوب {b:g} كرتونة والباقي في التصريح {rem:g} بس");
            double q = Math.Abs(b - rem) < 1e-6 ? (l.Qty - l.DeliveredQty) : M2(b, l.MPerBox);
            q = Services.R3(q);
            i++;
            var c = Services.CalcLine(q, l.UnitPrice, l.DiscountPct, l.VatRate);
            calcs.Add(c);
            double newDb = Services.R2(l.DeliveredBoxes + b);
            double newDq = Services.R3(l.DeliveredQty + q);
            built.Add(new BuiltDeliveryLine(l.LineId, l.ItemId, l.Code, l.Description, l.Size, l.Sorting, l.Color,
                l.Tone, l.MPerBox, b, q, l.UnitPrice, l.DiscountPct, c.Net, l.VatRate, c.Vat, c.Total,
                newDb, newDq, -b, -q));
            tb += b; tq += q;
        }
        if (built.Count == 0) throw new CycleError("مفيش كميات للصرف");
        var t = Services.CalcTotals(calcs);

        // حالة التصريح: مصروف بالكامل لو كل السطور وصلت كراتينها (باستخدام المصروف الجديد)
        var newDelivered = new Dictionary<long, double>();
        foreach (var bl in built) newDelivered[bl.PermitLineId] = bl.NewDeliveredBoxes;
        bool done = all.All(l =>
        {
            double del = newDelivered.TryGetValue(l.LineId, out var d) ? d : l.DeliveredBoxes;
            return del >= l.Boxes - 1e-6;
        });
        string status = done ? P_DONE : P_PARTIAL;
        return new DeliveryBuild(built, t.Subtotal, t.Discount, t.Vat, t.Total,
            Services.R2(tb), Services.R3(tq), status);
    }
}
