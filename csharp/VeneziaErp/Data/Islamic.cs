using System.Globalization;

namespace VeneziaErp.Data;

/// <summary>التاريخ الهجري + باقي على رمضان + مواعيد الصلاة — نقل islamic.py (حساب فلكي من غير إنترنت، الجيزة، طريقة الهيئة المصرية للمساحة).
/// التقويم أم القرى (نفس hijridate بتاعة البايثون).</summary>
public static class Islamic
{
    const double Lat = 30.01, Lng = 31.21, FajrAngle = 19.5, IshaAngle = 17.5;
    static readonly string[] Hm = { "", "محرم", "صفر", "ربيع الأول", "ربيع الآخر", "جمادى الأولى", "جمادى الآخرة", "رجب", "شعبان", "رمضان", "شوال", "ذو القعدة", "ذو الحجة" };
    static readonly string[] Gm = { "", "يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر" };
    static readonly string[] Days = { "الأحد", "الإثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت" };
    public static readonly string[] Prayers = { "الفجر", "الظهر", "العصر", "المغرب", "العشاء" };
    static readonly UmAlQuraCalendar Uq = new();

    static (int Y, int M, int D)? Hijri(DateOnly d) { var t = d.ToDateTime(new TimeOnly(12, 0)); if (t < Uq.MinSupportedDateTime || t > Uq.MaxSupportedDateTime) return null; return (Uq.GetYear(t), Uq.GetMonth(t), Uq.GetDayOfMonth(t)); }
    public static string HijriText(DateOnly d) => Hijri(d) is { } h ? $"{h.D} {Hm[h.M]} {h.Y} هـ" : "غير متاح";
    public static string DateText(DateOnly d) => $"{Days[(int)d.DayOfWeek]} {d.Day} {Gm[d.Month]} {d.Year}";
    public static bool InRamadan(DateOnly d) => Hijri(d) is { M: 9 };
    /// <summary>كام يوم على أول رمضان — 0 لو إحنا في رمضان، null لو التاريخ بره التقويم.</summary>
    public static int? DaysToRamadan(DateOnly d) { if (Hijri(d) is not { } h) return null; if (h.M == 9) return 0; try { return DateOnly.FromDateTime(Uq.ToDateTime(h.M < 9 ? h.Y : h.Y + 1, 9, 1, 12, 0, 0, 0)).DayNumber - d.DayNumber; } catch (ArgumentOutOfRangeException) { return null; } }
    public static string RamadanText(DateOnly d) => InRamadan(d) ? "نحن في رمضان 🌙" : DaysToRamadan(d) is { } n ? $"{n} يوم" : "—";

    /// <summary>توقيت مصر: +3 من آخر جمعة في أبريل لآخر خميس في أكتوبر (التوقيت الصيفي من 2023)، وغير كده +2. البايثون كان ثابت على +2 فالصيف بيقدّم ساعة.</summary>
    static double Tz(DateOnly d) { DateOnly Last(int m, DayOfWeek w) { var x = new DateOnly(d.Year, m, DateTime.DaysInMonth(d.Year, m)); while (x.DayOfWeek != w) x = x.AddDays(-1); return x; } return d.Year >= 2023 && d >= Last(4, DayOfWeek.Friday) && d <= Last(10, DayOfWeek.Thursday) ? 3 : 2; }
    static double Rad(double x) => x * Math.PI / 180; static double Deg(double x) => x * 180 / Math.PI; static double Mod(double a, double b) { double r = a % b; return r < 0 ? r + b : r; }
    /// <summary>الفجر، الظهر، العصر، المغرب، العشاء.</summary>
    public static TimeOnly[] Times(DateOnly day, double? tz = null)
    {
        int y = day.Year, m = day.Month; if (m <= 2) { y--; m += 12; } double a = Math.Floor(y / 100.0), b = 2 - a + Math.Floor(a / 4);
        double jd = Math.Floor(365.25 * (y + 4716)) + Math.Floor(30.6001 * (m + 1)) + day.Day + b - 1524.5 + (12 - Lng / 15) / 24, d = jd - 2451545.0;
        double g = Rad(Mod(357.529 + 0.98560028 * d, 360)), q = Mod(280.459 + 0.98564736 * d, 360), lam = Rad(Mod(q + 1.915 * Math.Sin(g) + 0.020 * Math.Sin(2 * g), 360)), e = Rad(23.439 - 0.00000036 * d);
        double decl = Math.Asin(Math.Sin(e) * Math.Sin(lam)), eqt = q / 15 - Deg(Math.Atan2(Math.Cos(e) * Math.Sin(lam), Math.Cos(lam))) / 15, noon = 12 + (tz ?? Tz(day)) - Lng / 15 - eqt;
        double Ha(double ang) => Deg(Math.Acos(Math.Clamp((-Math.Sin(Rad(ang)) - Math.Sin(Rad(Lat)) * Math.Sin(decl)) / (Math.Cos(Rad(Lat)) * Math.Cos(decl)), -1, 1))) / 15;
        static TimeOnly T(double h) { int n = (int)Math.Round(Mod(h, 24) * 60) % 1440; return new(n / 60, n % 60); }
        double asr = -Deg(Math.Atan(1 / (1 + Math.Tan(Math.Abs(Rad(Lat) - decl)))));
        return new[] { T(noon - Ha(FajrAngle)), T(noon), T(noon + Ha(asr)), T(noon + Ha(0.833)), T(noon + Ha(IshaAngle)) };
    }
    public static string T12(TimeOnly t) => $"{(t.Hour % 12 == 0 ? 12 : t.Hour % 12)}:{t.Minute:00} {(t.Hour < 12 ? "ص" : "م")}";
    public static (string Name, TimeSpan Left) Next(DateTime now)
    {
        var d = DateOnly.FromDateTime(now); var l = Times(d); for (int i = 0; i < 5; i++) { var w = d.ToDateTime(l[i]); if (w > now) return (Prayers[i], w - now); }
        return (Prayers[0], d.AddDays(1).ToDateTime(Times(d.AddDays(1))[0]) - now);
    }
}
