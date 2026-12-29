using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace VeneziaErp;

/// <summary>
/// تحديث تلقائي من فولدر السيرفر المحلي — من غير نت ولا جيت هاب على أجهزة الموظفين.
///
/// نفس فكرة برنامج البايثون: البرنامج بيتسطّب في Program Files عن طريق installer.
/// أول ما البرنامج يفتح بيبص على فولدر التحديث على السيرفر (عنوانه في update_source.txt جنب الـexe).
/// الفولدر بيبقى فيه:
///   • VeneziaErp_Setup.exe → أحدث installer (من الـRelease)
///   • version_erp.txt      → رقم النسخة اللي في الفولدر (زي 1.0.57)
/// لو الرقم على السيرفر مختلف عن نسخة البرنامج الحالية → بيشغّل الـinstaller بصمت،
/// الـinstaller بيقفل البرنامج، يحدّث الملفات في Program Files، وبعلامة /AUTORELAUNCH
/// بيرجع يفتح البرنامج لوحده بالنسخة الجديدة.
///
/// الأدمن بس بيحط الـSetup + version_erp.txt في فولدر السيرفر مرة واحدة،
/// وكل الأجهزة تحدّث نفسها لوحدها عند الفتح. أول تحديث بيطلب تأكيد صلاحية ويندوز (UAC) مرة.
/// </summary>
public static class AutoUpdate
{
    const string SetupName = "VeneziaErp_Setup.exe";
    const string VersionName = "version_erp.txt";
    const string SourceFile = "update_source.txt";

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    /// <summary>عنوان فولدر التحديث على السيرفر — من ملف update_source.txt جنب الـexe (فاضي = مفيش تحديث تلقائي).</summary>
    static string? Source()
    {
        try
        {
            string cfg = Path.Combine(AppContext.BaseDirectory, SourceFile);
            if (File.Exists(cfg))
            {
                var s = File.ReadAllText(cfg).Trim();
                return string.IsNullOrWhiteSpace(s) ? null : s;
            }
        }
        catch { }
        return null;
    }

    /// <summary>نسخة البرنامج الحالية (Major.Minor.Build) زي ما اتحطّت وقت البناء (-p:Version).</summary>
    static string CurrentVersion()
    {
        var v = Assembly.GetEntryAssembly()?.GetName().Version;
        return v == null ? "" : $"{v.Major}.{v.Minor}.{v.Build}";
    }

    /// <summary>بيتنده عند بداية التشغيل. لو فيه نسخة أحدث على السيرفر بيسطّبها ويعيد التشغيل.</summary>
    public static void CheckAndApply()
    {
        try
        {
            string? src = Source();
            if (src == null) return;                                    // مفيش مصدر محدّد → كمّل عادي

            string srcVer = Path.Combine(src, VersionName);
            string srcSetup = Path.Combine(src, SetupName);
            if (!File.Exists(srcVer) || !File.Exists(srcSetup)) return;  // الفولدر مش جاهز → كمّل عادي

            string serverVersion = File.ReadAllText(srcVer).Trim();
            if (string.IsNullOrWhiteSpace(serverVersion)) return;

            // نفس النسخة اللي شغّالة → مفيش تحديث. (المقارنة بنسخة البرنامج الفعلية → مفيش لفّة تحديث لا نهائية)
            if (serverVersion == CurrentVersion()) return;

            // فيه نسخة جديدة — ننسخ الـinstaller لمكان مؤقت (السيرفر ممكن يقطع وسط التسطيب)
            string tmpSetup = Path.Combine(Path.GetTempPath(), "VeneziaErp_Setup_update.exe");
            try { File.Copy(srcSetup, tmpSetup, true); }
            catch { tmpSetup = srcSetup; }                              // لو النسخ فشل نشغّل من على السيرفر

            if (OperatingSystem.IsWindows())
            {
                try
                {
                    MessageBoxW(IntPtr.Zero,
                        "فيه نسخة جديدة من البرنامج.\n" +
                        "هتتسطّب دلوقتي، وبعدها البرنامج هيفتح لوحده بالنسخة الجديدة.\n\n" +
                        "لو ويندوز سأل عن الصلاحية، اضغط Yes.",
                        "سيراميكا فينيسيا — تحديث",
                        0x40 | 0x10000 | 0x40000 | 0x100000);  // MB_ICONINFORMATION|SETFOREGROUND|TOPMOST|RTLREADING
                }
                catch { }
            }

            string log = Path.Combine(Path.GetTempPath(), "venezia_erp_update.log");
            // /SILENT صامت · /SUPPRESSMSGBOXES من غير أسئلة · /NORESTART ما يعيدش تشغيل الويندوز
            // /AUTORELAUNCH بيخلّي الـinstaller يرجع يفتح البرنامج بعد التسطيب (معرّفة في VeneziaErp.iss)
            Process.Start(new ProcessStartInfo(tmpSetup,
                "/SILENT /SUPPRESSMSGBOXES /NORESTART /AUTORELAUNCH /LOG=\"" + log + "\"")
            { UseShellExecute = true });                               // UseShellExecute عشان ترفيع UAC يشتغل

            Environment.Exit(0);                                       // اقفل عشان الـinstaller يستبدل الملفات
        }
        catch
        {
            // أي مشكلة في التحديث (الفولدر مش متاح، صلاحيات…) → تجاهل وكمّل بالنسخة الحالية
        }
    }
}
