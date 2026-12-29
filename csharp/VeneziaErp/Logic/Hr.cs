namespace VeneziaErp.Logic;

/// <summary>
/// منطق الموارد البشرية — مطابق لـ sales/hr.py بالظبط.
/// المرتب الشهري (compute_payroll) — نفس معادلات الإكسل، صفر اختراع.
/// </summary>
public static class Hr
{
    public static double R2(double x) => Math.Round(x, 2, MidpointRounding.ToEven);

    /// <summary>إعدادات المرتب — منقولة من PAYROLL_CFG.</summary>
    public class PayrollCfg
    {
        public double MonthDays = 30;     // القسمة على 30
        public double InsRate = 0.11;     // تأمين الموظف = تامينات × 11%
        public double Tier1 = 0.25, Tier2 = 0.75, Tier3 = 1.75, Extra = 2.0;  // شرائح جزاء الغياب
        public double SickRate = 0.75;    // المرضى = أيام × تامينات × 0.75 ÷ 30
        public double DelayDiv = 4;       // التأخيرات ÷ 4 × شامل ÷ 30
        public double ClinicRate = 0.25;  // العيادة × 0.25 × شامل ÷ 30
    }

    /// <summary>مدخلات صف المرتب — نفس أعمدة الإكسل (PAYROLL_INPUTS).</summary>
    public class SalaryInput
    {
        public double Taminat, Shamel, Adaa, Arbah;                 // E, F, G, H
        public double CompanyIns, Tax, Zamala, PrevPeriod, Talafyat, Other, Salafyat;
        public double DaysAbsence, DaysSick, DaysInjury, NoPay, Delays, Clinic, AdminPenalty;
    }

    public readonly record struct PayrollResult(double InsEmp, double GrossNetIns, double AbsValue,
        double AbsPenShamel, double AbsPenAdaa, double Absence, double Sick, double Admin, double TotalDed, double Net);

    /// <summary>جزاء الغياب المتدرّج (_abs_tier): يوم 0.25، يومين 0.75، 3 أيام 1.75، أكثر +2 لكل يوم زيادة.</summary>
    public static double AbsTier(double days, double baseAmount, PayrollCfg cfg)
    {
        double md = cfg.MonthDays != 0 ? cfg.MonthDays : 30;
        double d = days;
        if (d <= 0) return 0.0;
        if (d == 1) return cfg.Tier1 * baseAmount / md;
        if (d == 2) return cfg.Tier2 * baseAmount / md;
        if (d == 3) return cfg.Tier3 * baseAmount / md;
        return cfg.Tier3 * baseAmount / md + (d - 3) * cfg.Extra * baseAmount / md;
    }

    /// <summary>
    /// حساب المرتب الشهري — منقول حرفيًا من hr.compute_payroll:
    /// تأمين الموظف = تامينات × 11٪؛ الغياب = جزاء(شامل)+جزاء(أداء)+قيمة الغياب؛
    /// المرضى/الإصابة، الجزاءات الإدارية (بدون أجر/جزاء/تأخيرات÷4/عيادة×0.25)؛
    /// إجمالي الخصومات ثم الصافي = (شامل+أداء+أرباح) − إجمالي الخصومات.
    /// </summary>
    public static PayrollResult ComputePayroll(SalaryInput e, PayrollCfg? cfg = null)
    {
        cfg ??= new PayrollCfg();
        double md = cfg.MonthDays != 0 ? cfg.MonthDays : 30;
        double F = e.Shamel, G = e.Adaa, H = e.Arbah, E = e.Taminat;
        double insEmp = E * cfg.InsRate;                               // K
        double grossNetIns = (F + G) - insEmp;                         // I
        double absValue = e.DaysAbsence * F / md;                      // AE
        double absPenShamel = AbsTier(e.DaysAbsence, F, cfg);          // AF
        double absPenAdaa = AbsTier(e.DaysAbsence, G, cfg);            // AG
        double absence = absPenShamel + absPenAdaa + absValue;         // R
        double sick = (e.DaysSick > 0 ? e.DaysSick * E * cfg.SickRate / md : 0)
                    + (e.DaysInjury > 0 ? e.DaysInjury * E / md : 0);  // S
        double admin = (e.NoPay > 0 ? e.NoPay * F / md : 0)
                     + (e.AdminPenalty > 0 ? e.AdminPenalty * F / md : 0)
                     + (e.Delays > 0 ? e.Delays / cfg.DelayDiv * F / md : 0)
                     + (e.Clinic > 0 ? e.Clinic * cfg.ClinicRate * F / md : 0);  // T
        double totalDed = e.CompanyIns + insEmp + e.Tax + e.Zamala + e.PrevPeriod
                        + e.Talafyat + e.Other + e.Salafyat + absence + sick + admin;  // U
        double net = (F + G + H) - totalDed;                           // V
        return new PayrollResult(R2(insEmp), R2(grossNetIns), R2(absValue), R2(absPenShamel), R2(absPenAdaa),
            R2(absence), R2(sick), R2(admin), R2(totalDed), R2(net));
    }
}
