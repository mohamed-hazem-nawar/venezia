using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace VeneziaErp;

/// <summary>الأسماء اللي دخلت من الجهاز ده (الاسم بس — كلمة المرور عمرها ما بتتحفظ). نفس الملف اللي بيكتبه برنامج البايثون على نفس الجهاز.</summary>
public static class Logins
{
    const int Max = 15;
    public static string File_ { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VeneziaSales", "logins.txt");
    /// <summary>آخر اسم دخل هو الأول.</summary>
    public static List<string> Names() { try { return File.ReadAllLines(File_, Encoding.UTF8).Select(x => x.Trim()).Where(x => x != "").Distinct().Take(Max).ToList(); } catch { return new(); } }
    static void Save(IEnumerable<string> l) { try { Directory.CreateDirectory(Path.GetDirectoryName(File_)!); File.WriteAllLines(File_, l.Take(Max), new UTF8Encoding(false)); } catch { /* الحفظ رفاهية — ماينفعش يمنع الدخول */ } }
    static bool Same(string a, string b) => string.Equals(a, b.Trim(), StringComparison.OrdinalIgnoreCase);
    public static void Remember(string n) { if (n.Trim() != "") Save(Names().Where(x => !Same(x, n)).Prepend(n.Trim())); }
    public static void Forget(string n) => Save(Names().Where(x => !Same(x, n)));
}
