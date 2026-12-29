using CommunityToolkit.Mvvm.ComponentModel;
using VeneziaSales.Data;

namespace VeneziaSales.ViewModels;

/// <summary>شاشة اختيار قاعدة البيانات: SQLite محلي أو SQL Server الرئيسي (زي شاشة الاتصال في البايثون).</summary>
public partial class ConnectionViewModel : ObservableObject
{
    [ObservableProperty] private bool _useMssql;
    [ObservableProperty] private string _server = "";
    [ObservableProperty] private string _database = "VeneziaSales";
    [ObservableProperty] private string _user = "";
    [ObservableProperty] private string _password = "";
    [ObservableProperty] private bool _windowsAuth;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _statusOk;

    public ConnectionViewModel()
    {
        var cfg = DbConfig.Load();
        _useMssql = cfg.IsMssql;
        _server = cfg.Server;
        _database = string.IsNullOrWhiteSpace(cfg.Database) ? "VeneziaSales" : cfg.Database;
        _user = cfg.User;
        _password = cfg.Password;
        _windowsAuth = cfg.TrustedConnection;
    }

    // لما يتغيّر النوع نخفي/نظهر حقول السيرفر
    partial void OnUseMssqlChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowSqlFields));
        OnPropertyChanged(nameof(ShowCredFields));
    }
    partial void OnWindowsAuthChanged(bool value) => OnPropertyChanged(nameof(ShowCredFields));

    public bool ShowSqlFields => UseMssql;
    public bool ShowCredFields => UseMssql && !WindowsAuth;

    public DbConfig ToConfig() => new()
    {
        Backend = UseMssql ? "mssql" : "sqlite",
        Server = Server.Trim(),
        Database = string.IsNullOrWhiteSpace(Database) ? "VeneziaSales" : Database.Trim(),
        User = User.Trim(),
        Password = Password,
        TrustedConnection = WindowsAuth,
    };

    /// <summary>يجرّب الاتصال ويحدّث حالة الرسالة. بيرجع true لو نجح.</summary>
    public bool TryTest()
    {
        if (UseMssql && string.IsNullOrWhiteSpace(Server))
        {
            StatusOk = false; Status = "⛔ اكتب عنوان السيرفر الأول.";
            return false;
        }
        try
        {
            Db.TestConnection(ToConfig());
            StatusOk = true;
            Status = UseMssql ? "✔ الاتصال بالـSQL Server تمام." : "✔ القاعدة المحلية تمام.";
            return true;
        }
        catch (System.Exception ex)
        {
            StatusOk = false;
            Status = "⛔ فشل الاتصال: " + Shorten(ex.Message);
            return false;
        }
    }

    /// <summary>يحفظ الإعدادات ويفعّلها فعليًا. بيرجع true لو نجح.</summary>
    public bool TrySave()
    {
        if (!TryTest()) return false;
        try
        {
            Db.ApplyConfig(ToConfig());
            return true;
        }
        catch (System.Exception ex)
        {
            StatusOk = false;
            Status = "⛔ اتصل بس مقدرش يجهّز القاعدة: " + Shorten(ex.Message);
            return false;
        }
    }

    private static string Shorten(string s)
        => s.Length > 140 ? s.Substring(0, 140) + "…" : s;
}
