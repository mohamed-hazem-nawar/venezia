using System;
using System.IO;
using System.Text.Json;

namespace VeneziaSales.Data;

/// <summary>إعدادات الاتصال بقاعدة البيانات — SQLite محلي أو SQL Server الرئيسي (زي البايثون).</summary>
public class DbConfig
{
    public string Backend { get; set; } = "sqlite";   // "sqlite" | "mssql"
    public string Server { get; set; } = "";
    public string Database { get; set; } = "VeneziaSales";
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    public bool TrustedConnection { get; set; }         // Windows Authentication

    public bool IsMssql => Backend == "mssql";

    public string SqlServerConnectionString()
    {
        var auth = TrustedConnection
            ? "Integrated Security=True"
            : $"User Id={User};Password={Password}";
        return $"Server={Server};Database={Database};{auth};TrustServerCertificate=True;Encrypt=False;Connect Timeout=10";
    }

    // ===== persistence =====
    private static string ConfigPath()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VeneziaSales");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "dbconfig.json");
    }

    public static DbConfig Load()
    {
        try
        {
            var p = ConfigPath();
            if (File.Exists(p))
                return JsonSerializer.Deserialize<DbConfig>(File.ReadAllText(p)) ?? new DbConfig();
        }
        catch { /* ignore */ }
        return new DbConfig();
    }

    public void Save()
    {
        try { File.WriteAllText(ConfigPath(), JsonSerializer.Serialize(this)); }
        catch { /* ignore */ }
    }
}
