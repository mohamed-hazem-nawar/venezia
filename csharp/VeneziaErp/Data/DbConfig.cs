using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;

namespace VeneziaErp.Data;

/// <summary>
/// إعدادات الاتصال بقاعدة البيانات — SQLite محلي (التطوير/جهاز واحد) أو SQL Server مركزي (الأجهزة كلها).
///
/// بيقرا من connection.json بنفس صيغة برنامج البايثون بالظبط، بأولوية:
///   1) إعداد السي شارب:  %APPDATA%\VeneziaErp\connection.json
///   2) إعداد البايثون:    %APPDATA%\VeneziaSales\connection.json   (عشان تظبيط واحد يكفي للاتنين)
///
/// الباسورد بيتخزّن مشفّر DPAPI بنفس طريقة البايثون ("dpapi:" + base64)، فالسي شارب بيفكّه عادي.
/// </summary>
public sealed class DbConfig
{
    public string Backend { get; set; } = "";              // "sqlite" أو "mssql" (فاضي = sqlite افتراضي)
    public string Server { get; set; } = "";
    public string Database { get; set; } = "CeramicaVenezia";
    public string Auth { get; set; } = "windows";          // "windows" أو "sql"
    public string Username { get; set; } = "";
    public string PasswordEnc { get; set; } = "";          // مشفّر DPAPI ("dpapi:..." أو "b64:...")
    public string Encrypt { get; set; } = "trust";         // "trust" / "strict" / "off"

    public bool IsMssql => string.Equals(Backend, "mssql", StringComparison.OrdinalIgnoreCase);

    // ----------------------------------------------------------------- أماكن ملف الإعداد
    static string CsharpPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VeneziaErp", "connection.json");
    static string PythonPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VeneziaSales", "connection.json");

    /// <summary>أول ملف إعداد موجود (السي شارب الأول، وإلا البايثون) — أو null لو مفيش.</summary>
    public static string? ActivePath()
    {
        var mine = CsharpPath();
        if (File.Exists(mine)) return mine;
        var py = PythonPath();
        if (File.Exists(py)) return py;
        return null;
    }

    public static bool Exists() => ActivePath() != null;

    /// <summary>يحمّل الإعداد من أول ملف موجود — أو إعداد فاضي (= sqlite) لو مفيش.</summary>
    public static DbConfig Load()
    {
        var cfg = new DbConfig();
        var path = ActivePath();
        if (path == null) return cfg;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var r = doc.RootElement;
            string S(string k, string def) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : def;
            cfg.Backend = S("backend", "");
            cfg.Server = S("server", "");
            cfg.Database = S("database", "CeramicaVenezia");
            cfg.Auth = S("auth", "windows");
            cfg.Username = S("username", "");
            cfg.PasswordEnc = S("password_enc", "");
            cfg.Encrypt = S("encrypt", "trust");
        }
        catch { /* ملف تالف → نرجّع الافتراضي (sqlite) */ }
        return cfg;
    }

    /// <summary>يحفظ إعداد السي شارب (مش بيكتب فوق ملف البايثون).</summary>
    public void Save()
    {
        var path = CsharpPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var obj = new
        {
            backend = Backend,
            server = Server,
            database = Database,
            auth = Auth,
            username = Username,
            password_enc = PasswordEnc,
            encrypt = Encrypt,
        };
        File.WriteAllText(path, JsonSerializer.Serialize(obj, new JsonSerializerOptions { WriteIndented = true }));
    }

    // ----------------------------------------------------------------- تشفير الباسورد (DPAPI — نفس البايثون)
    public static string Protect(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var data = Encoding.UTF8.GetBytes(text);
        if (!OperatingSystem.IsWindows()) return "b64:" + Convert.ToBase64String(data);
        var blob = ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
        return "dpapi:" + Convert.ToBase64String(blob);
    }

    public static string Unprotect(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        int i = s.IndexOf(':');
        string kind = i >= 0 ? s[..i] : "";
        string b = i >= 0 ? s[(i + 1)..] : s;
        var raw = Convert.FromBase64String(b);
        if (kind == "b64") return Encoding.UTF8.GetString(raw);
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("DPAPI على ويندوز بس");
        var data = ProtectedData.Unprotect(raw, null, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(data);
    }

    // ----------------------------------------------------------------- نص اتصال SQL Server (Microsoft.Data.SqlClient)
    public string SqlConnectionString()
    {
        var sb = new StringBuilder();
        sb.Append("Server=").Append(Server.Trim()).Append(';');
        sb.Append("Database=").Append(Database.Trim()).Append(';');
        if (string.Equals(Auth, "sql", StringComparison.OrdinalIgnoreCase))
        {
            sb.Append("User ID=").Append(Username).Append(';');
            sb.Append("Password=").Append(Unprotect(PasswordEnc)).Append(';');
        }
        else
        {
            sb.Append("Integrated Security=true;");
        }
        switch (Encrypt?.ToLowerInvariant())
        {
            case "strict": sb.Append("Encrypt=Strict;"); break;
            case "off": sb.Append("Encrypt=False;"); break;
            default: sb.Append("Encrypt=True;TrustServerCertificate=True;"); break;  // trust
        }
        sb.Append("Connect Timeout=10;");
        return sb.ToString();
    }
}
