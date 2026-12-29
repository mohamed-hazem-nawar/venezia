using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Microsoft.Data.SqlClient;
using VeneziaErp.Data;

namespace VeneziaErp;

/// <summary>
/// شاشة الاتصال بقاعدة البيانات — زي شاشة الاتصال في برنامج البايثون.
/// بتخلّي السي شارب مستقل بذاته: تختار SQLite محلي أو SQL Server مركزي، تكتب البيانات، تختبر، تحفظ.
/// بعد الحفظ البرنامج يقفل ويفتح تاني بالاتصال الجديد.
/// </summary>
public class ConnectionDialog : Window
{
    readonly ComboBox _backend = new() { MinWidth = 320 };
    readonly TextBox _server = new() { Watermark = @"اسم السيرفر (مثلاً sa\SQLEXPRESS أو sa)" };
    readonly TextBox _database = new() { Text = "CeramicaVenezia" };
    readonly ComboBox _auth = new() { MinWidth = 320 };
    readonly TextBox _username = new();
    readonly TextBox _password = new() { PasswordChar = '•' };
    readonly ComboBox _encrypt = new() { MinWidth = 320 };
    readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };

    public bool Saved { get; private set; }

    public ConnectionDialog()
    {
        Title = "إعدادات الاتصال بقاعدة البيانات";
        Width = 540; Height = 560;
        FlowDirection = FlowDirection.RightToLeft;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        try { Background = (Application.Current!.FindResource("BgBrush") as IBrush) ?? Brushes.White; } catch { Background = Brushes.White; }

        _backend.ItemsSource = new[] { "SQL Server مركزي (الأجهزة كلها)", "محلي SQLite (جهاز واحد)" };
        _auth.ItemsSource = new[] { "مستخدم وباسورد SQL", "مصادقة ويندوز (Windows)" };
        _encrypt.ItemsSource = new[] { "ثقة في شهادة السيرفر (trust)", "صارم (strict)", "بدون تشفير (off)" };

        // تحميل الإعداد الحالي
        var cfg = DbConfig.Load();
        _backend.SelectedIndex = cfg.IsMssql ? 0 : 1;
        _server.Text = cfg.Server;
        _database.Text = string.IsNullOrWhiteSpace(cfg.Database) ? "CeramicaVenezia" : cfg.Database;
        _auth.SelectedIndex = string.Equals(cfg.Auth, "windows", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        _username.Text = cfg.Username;
        _encrypt.SelectedIndex = (cfg.Encrypt ?? "trust") switch { "strict" => 1, "off" => 2, _ => 0 };

        _backend.SelectionChanged += (_, _) => Refresh();
        _auth.SelectionChanged += (_, _) => Refresh();

        var test = new Button { Content = "اختبار الاتصال", Margin = new Thickness(0, 0, 8, 0) };
        var save = new Button { Content = "حفظ", Classes = { "primary" } };
        var cancel = new Button { Content = "إلغاء", Margin = new Thickness(8, 0, 0, 0) };
        test.Click += (_, _) => DoTest();
        save.Click += (_, _) => DoSave();
        cancel.Click += (_, _) => Close();

        var form = new StackPanel { Margin = new Thickness(22), Spacing = 8 };
        void Row(string label, Control input)
        {
            form.Children.Add(new TextBlock { Text = label, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) });
            form.Children.Add(input);
        }
        form.Children.Add(new TextBlock { Text = "إعدادات الاتصال بقاعدة البيانات", FontSize = 17, FontWeight = FontWeight.Bold });
        Row("نوع القاعدة", _backend);
        Row("اسم السيرفر", _server);
        Row("اسم قاعدة البيانات", _database);
        Row("طريقة الدخول", _auth);
        Row("اسم المستخدم", _username);
        Row("الباسورد", _password);
        Row("التشفير", _encrypt);
        var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        btns.Children.Add(test); btns.Children.Add(save); btns.Children.Add(cancel);
        form.Children.Add(btns);
        form.Children.Add(_status);

        Content = new ScrollViewer { Content = form };
        Refresh();
    }

    void Refresh()
    {
        bool mssql = _backend.SelectedIndex == 0;
        bool sqlAuth = _auth.SelectedIndex == 0;
        _server.IsEnabled = _database.IsEnabled = _auth.IsEnabled = _encrypt.IsEnabled = mssql;
        _username.IsEnabled = _password.IsEnabled = mssql && sqlAuth;
    }

    DbConfig BuildCfg()
    {
        bool mssql = _backend.SelectedIndex == 0;
        return new DbConfig
        {
            Backend = mssql ? "mssql" : "sqlite",
            Server = _server.Text?.Trim() ?? "",
            Database = string.IsNullOrWhiteSpace(_database.Text) ? "CeramicaVenezia" : _database.Text!.Trim(),
            Auth = _auth.SelectedIndex == 1 ? "windows" : "sql",
            Username = _username.Text?.Trim() ?? "",
            PasswordEnc = DbConfig.Protect(_password.Text ?? ""),
            Encrypt = _encrypt.SelectedIndex switch { 1 => "strict", 2 => "off", _ => "trust" },
        };
    }

    void DoTest()
    {
        var cfg = BuildCfg();
        if (!cfg.IsMssql) { _status.Foreground = Brushes.Green; _status.Text = "✓ محلي SQLite — مش محتاج اختبار."; return; }
        try
        {
            using var sc = new SqlConnection(cfg.SqlConnectionString());
            sc.Open();
            _status.Foreground = Brushes.Green;
            _status.Text = "✓ الاتصال نجح.";
        }
        catch (Exception ex)
        {
            _status.Foreground = Brushes.Firebrick;
            _status.Text = "✗ فشل الاتصال: " + (ex.Message.Length > 220 ? ex.Message[..220] : ex.Message);
        }
    }

    void DoSave()
    {
        var cfg = BuildCfg();
        try
        {
            cfg.Save();
            Saved = true;
            _status.Foreground = Brushes.Green;
            _status.Text = "✓ اتحفظ. اقفل البرنامج وافتحه تاني عشان يشتغل بالاتصال الجديد.";
        }
        catch (Exception ex)
        {
            _status.Foreground = Brushes.Firebrick;
            _status.Text = "✗ مقدرتش أحفظ: " + ex.Message;
        }
    }
}
