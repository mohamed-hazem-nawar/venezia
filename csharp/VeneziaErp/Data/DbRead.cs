using System;
using System.Data.Common;
using System.Globalization;

namespace VeneziaErp.Data;

/// <summary>
/// دوال قراءة موحّدة من الـreader — تشتغل زي بعض على SQLite و SQL Server.
///
/// المشكلة: كود البرنامج بيقرا أعمدة التاريخ كنص (GetString)، والأرقام بأنواع محدّدة.
/// في SQLite ده ماشي (كله ديناميكي)، لكن في SQL Server أعمدة DATE/DATETIME بترجع DateTime
/// (مش نص)، وعمود INT بيرجع Int32 (مش Int64)، فـ GetString/GetInt64 بترمي خطأ.
///
/// الحل: نقرا بـ GetValue ونحوّل بـ Convert (متسامح مع النوعين). التواريخ بتترجّع كنص ISO
/// بنفس صيغة البرنامج: "yyyy-MM-dd" للتاريخ، و"yyyy-MM-dd HH:mm:ss" للتاريخ بالوقت.
/// على SQLite السلوك نفسه بالظبط (القيمة نص أصلاً → بترجع زي ما هي).
/// </summary>
public static class DbRead
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static string FromDate(DateTime d) =>
        d.TimeOfDay == TimeSpan.Zero ? d.ToString("yyyy-MM-dd", Inv) : d.ToString("yyyy-MM-dd HH:mm:ss", Inv);

    /// <summary>نص — بيحوّل DateTime لنص ISO، وأي حاجة تانية لنصها. NULL → "".</summary>
    public static string Str(this DbDataReader r, int i)
    {
        if (r.IsDBNull(i)) return "";
        var v = r.GetValue(i);
        return v is DateTime d ? FromDate(d) : (Convert.ToString(v, Inv) ?? "");
    }

    /// <summary>عدد صحيح طويل (long). NULL → 0.</summary>
    public static long Lng(this DbDataReader r, int i) =>
        r.IsDBNull(i) ? 0L : Convert.ToInt64(r.GetValue(i), Inv);

    /// <summary>عدد صحيح (int). NULL → 0.</summary>
    public static int Int(this DbDataReader r, int i) =>
        r.IsDBNull(i) ? 0 : Convert.ToInt32(r.GetValue(i), Inv);

    /// <summary>عدد عشري (double). NULL → 0.</summary>
    public static double Dbl(this DbDataReader r, int i) =>
        r.IsDBNull(i) ? 0.0 : Convert.ToDouble(r.GetValue(i), Inv);
}
