using System.Security.Cryptography;
using System.Text;
using VeneziaErp.Data;

namespace VeneziaErp;

/// <summary>المستخدم الداخل وصلاحياته — نقل services.login/has_perm + screen_perms.can_see + security.py (نفس جدول users ونفس تشفير الباسورد).</summary>
public static class Session
{
    public sealed record User(long Id, string Username, string FullName, bool IsAdmin, string[] Perms, HashSet<string> Screens);
    public static User? Current { get; set; }
    public static string Name => Current?.Username ?? "";
    public static bool Has(params string[] perms) => Current != null && (Current.IsAdmin || perms.Any(Current.Perms.Contains));
    /// <summary>أدمن: كله. عنده قايمة شاشات: بالقايمة بس. غير كده: صلاحياته القديمة.</summary>
    public static bool CanSee(string screen, params string[] perms) => Current != null && (Current.IsAdmin || (Current.Screens.Count > 0 ? Current.Screens.Contains(screen) : Has(perms)));

    const int Iter = 200_000;
    public static string Hash(string pw) { var salt = RandomNumberGenerator.GetBytes(16); return $"pbkdf2${Iter}${Convert.ToHexString(salt).ToLowerInvariant()}${Convert.ToHexString(Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pw), salt, Iter, HashAlgorithmName.SHA256, 32)).ToLowerInvariant()}"; }
    public static bool Check(string pw, string stored)
    {
        try { var p = stored.Split('$'); return p.Length == 4 && CryptographicOperations.FixedTimeEquals(Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pw), Convert.FromHexString(p[2]), int.Parse(p[1]), HashAlgorithmName.SHA256, 32), Convert.FromHexString(p[3])); }
        catch { return false; }
    }
    public static bool NoUsers() { using var s = new Fin.Sess(); return s.Num("SELECT COUNT(*) FROM users") == 0; }
    static (User U, string Hash)? Find(string name)
    {
        using var s = new Fin.Sess(); var l = s.All("SELECT id,username,full_name,is_admin,perms,screen_perms,pw_hash FROM users WHERE LOWER(username)=LOWER(@u) AND active=1 ORDER BY CASE WHEN username=@u THEN 0 ELSE 1 END", r => (new User(r.Lng(0), r.Str(1), r.Str(2), r.Lng(3) != 0, r.Str(4).Split(',', StringSplitOptions.RemoveEmptyEntries), r.Str(5).Split('|', StringSplitOptions.RemoveEmptyEntries).ToHashSet()), r.Str(6)), ("u", name.Trim()));
        return l.Count > 0 ? l[0] : null;
    }
    public static bool Login(string name, string pw) { if (Find(name) is not { } f || !Check(pw, f.Hash)) return false; Current = f.U; return true; }
    /// <summary>المدير وقّف الحساب والموظف فاتح: بيخرج في خلال نص دقيقة. السيرفر واقف = مانخرّجش حد.</summary>
    public static bool StillActive() { try { if (Current == null) return true; using var s = new Fin.Sess(); return s.Num("SELECT COUNT(*) FROM users WHERE id=@i AND active=1", ("i", Current.Id)) > 0; } catch { return true; } }
    /// <summary>باسورده صح بس حسابه موقوف — عشان الرسالة تقوله الحقيقة.</summary>
    public static bool Stopped(string name, string pw) { using var s = new Fin.Sess(); return s.All("SELECT pw_hash FROM users WHERE LOWER(username)=LOWER(@u) AND active=0", r => r.Str(0), ("u", name.Trim())).Any(h => Check(pw, h)); }
    public static bool VerifyPassword(string pw) => Current != null && Find(Current.Username) is { } f && Check(pw, f.Hash);
    /// <summary>خروج محطة الكارت لما تفتح لوحدها مع ويندوز: أي حساب نشط مدير أو معاه إعدادات/بوابة.</summary>
    public static bool AnyBoss(string pw) { if (pw == "") return false; using var s = new Fin.Sess(); return s.All("SELECT is_admin,perms,pw_hash FROM users WHERE active=1", r => (A: r.Lng(0) != 0, P: r.Str(1).Split(','), H: r.Str(2))).Any(u => (u.A || u.P.Contains("settings") || u.P.Contains("security_gate")) && Check(pw, u.H)); }
    /// <summary>أول تشغيل — المدير الرئيسي (create_user).</summary>
    public static void CreateFirstAdmin(string name, string full, string pw)
    {
        if (!NoUsers()) throw new FinError("فيه مستخدمين متسجلين بالفعل"); if (name.Trim() == "" || pw.Length < 4) throw new FinError("اسم المستخدم مطلوب والباسورد 4 حروف على الأقل");
        using (var s = new Fin.Sess(true)) { s.Insert("users", ("username", name.Trim()), ("full_name", full.Trim()), ("pw_hash", Hash(pw)), ("is_admin", true), ("perms", ""), ("screen_perms", ""), ("active", true), ("created_at", DateTime.Now), ("review_shifts", ""), ("email", ""), ("job_title", ""), ("inv_scope", "both"), ("photo", "")); s.Commit(); }
        Login(name, pw);
    }
}
