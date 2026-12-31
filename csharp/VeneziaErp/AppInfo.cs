using Avalonia.Controls;
using Avalonia.Platform;

namespace VeneziaErp;

/// <summary>اسم البرنامج، رقم النسخة، حقوق الملكية (نفس نصوص sales/__init__.py)، الأيقونة، ونوع الجهاز اللي اتحدد وقت التسطيب.</summary>
public static class AppInfo
{
    public const string NameAr = "سيراميكا فينيسيا", NameEn = "Ceramica Venezia — ERP", Owner = "محمد حازم نوار", OwnerEn = "Mohamed Hazem Nawar";
    public const string Copyright = "© 2026 " + Owner + " — جميع الحقوق محفوظة", CopyrightEn = "© 2026 " + OwnerEn + " — All rights reserved";
    public const string Notice = "هذا البرنامج ومحتوياته (الكود، التصميم، الاسم، الشعار) مِلكٌ خالص للمطوّر محمد حازم نوار. لا يجوز نسخه أو تعديله أو إعادة توزيعه أو بيعه بدون إذن كتابي من المالك.";

    /// <summary>رقم النسخة = رقم البيلد (1.0.x) — ظاهر في عنوان البرنامج وشاشة الدخول والإعدادات.</summary>
    public static string Version { get; } = typeof(AppInfo).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "";
    public static string Title => $"سيراميكا فينيسيا — نظام الإدارة المتكامل — نسخة {Version}";

    static WindowIcon? _icon;
    public static WindowIcon? Icon { get { if (_icon == null) try { using var s = AssetLoader.Open(new Uri("avares://VeneziaErp/assets/venezia_v.ico")); _icon = new WindowIcon(s); } catch { } return _icon; } }
    /// <summary>حرف V على كل نوافذ البرنامج (الرئيسية والفرعية).</summary>
    public static void InstallIcon() => Window.WindowOpenedEvent.AddClassHandler<Window>((w, _) => w.Icon ??= Icon);

    /// <summary>نوع الجهاز من install_role.txt اللي التسطيب بيكتبه: server (أدمن) / client (يوزر) / فاضي — نقل dbconfig.install_role.</summary>
    public static string Role
    {
        get
        {
            foreach (var d in new[] { AppContext.BaseDirectory, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VeneziaErp") })
                try { var r = File.ReadAllText(Path.Combine(d, "install_role.txt")).Trim().ToLowerInvariant(); if (r is "server" or "client") return r; } catch { }
            return "";
        }
    }
    public static string RoleName => Role switch { "server" => "أدمن (الإعداد الأول)", "client" => "يوزر (جهاز عميل)", _ => "مش متحدد" };
}
