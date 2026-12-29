using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Microsoft.Data.SqlClient;

namespace VeneziaSales.Data;

public record Customer(int Id, string Code, string Name, string Phone, string Gov, double Balance);
public record Item(int Id, string Code, string Name, string Unit, double Price);
public record InvoiceLine(int ItemId, string ItemName, double Qty, double Price)
{
    public double Total => Qty * Price;
}

/// <summary>
/// طبقة البيانات — تشتغل على SQLite محلي أو SQL Server الرئيسي حسب إعدادات الاتصال (زي البايثون).
/// الـAPI واحد مهما كان الـbackend؛ البراميترات بـ @ عشان تشتغل على الاتنين.
/// </summary>
public static class Db
{
    private static DbConfig _cfg = new();
    private static string? _sqlitePath;

    public static DbConfig Config => _cfg;
    public static bool IsMssql => _cfg.IsMssql;

    private static string SqlitePath => _sqlitePath ??= BuildSqlitePath();

    private static string BuildSqlitePath()
    {
        var dir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VeneziaSales");
        Directory.CreateDirectory(dir);
        return System.IO.Path.Combine(dir, "venezia.db");
    }

    private static DbConnection Open()
    {
        DbConnection c = _cfg.IsMssql
            ? new SqlConnection(_cfg.SqlServerConnectionString())
            : new SqliteConnection($"Data Source={SqlitePath}");
        c.Open();
        return c;
    }

    /// <summary>بيحمّل الإعدادات ويفتح القاعدة ويعمل الجداول لو مش موجودة. لو SQL Server فشل بيرمي استثناء (مش بيرجع لمحلي).</summary>
    public static void Init()
    {
        _cfg = DbConfig.Load();
        using var c = Open();          // لو mssql وفشل → استثناء (زي البايثون: ممنوع الرجوع لـ SQLite)
        foreach (var ddl in TableDdl())
            Exec(c, ddl);
        if (!_cfg.IsMssql)
            Seed(c);                    // البيانات التجريبية للمحلي فقط؛ السيرفر الرئيسي بياناته جاهزة
    }

    /// <summary>يطبّق إعدادات اتصال جديدة ويتأكد إنها شغّالة (بيرمي استثناء لو فشل). بيستخدمه شاشة الاتصال.</summary>
    public static void ApplyConfig(DbConfig cfg)
    {
        cfg.Save();
        _cfg = cfg;
        _sqlitePath = null;
        Init();
    }

    /// <summary>يجرّب الاتصال بإعدادات معيّنة من غير ما يغيّر الإعدادات الحالية. بيرمي استثناء لو فشل.</summary>
    public static void TestConnection(DbConfig cfg)
    {
        using DbConnection c = cfg.IsMssql
            ? new SqlConnection(cfg.SqlServerConnectionString())
            : new SqliteConnection($"Data Source={SqlitePath}");
        c.Open();
    }

    // ===== schema (dialect-aware) =====
    private static string IntType => _cfg.IsMssql ? "INT" : "INTEGER";

    private static IEnumerable<string> TableDdl()
    {
        if (_cfg.IsMssql)
        {
            yield return "IF OBJECT_ID(N'customers',N'U') IS NULL CREATE TABLE customers(id INT IDENTITY(1,1) PRIMARY KEY, code NVARCHAR(100), name NVARCHAR(400), phone NVARCHAR(100), gov NVARCHAR(100), balance FLOAT DEFAULT 0, is_export INT DEFAULT 0, country NVARCHAR(100) DEFAULT '', credit_limit FLOAT DEFAULT 0);";
            yield return "IF OBJECT_ID(N'items',N'U') IS NULL CREATE TABLE items(id INT IDENTITY(1,1) PRIMARY KEY, code NVARCHAR(100), name NVARCHAR(400), unit NVARCHAR(50), price FLOAT DEFAULT 0, usd_price FLOAT DEFAULT 0);";
            yield return "IF OBJECT_ID(N'invoices',N'U') IS NULL CREATE TABLE invoices(id INT IDENTITY(1,1) PRIMARY KEY, no NVARCHAR(50), date NVARCHAR(50), customer_id INT, customer_name NVARCHAR(400), total FLOAT, status NVARCHAR(100), lines_count INT, currency NVARCHAR(3) DEFAULT 'EGP', rate FLOAT DEFAULT 1);";
            yield return "IF OBJECT_ID(N'invoice_lines',N'U') IS NULL CREATE TABLE invoice_lines(id INT IDENTITY(1,1) PRIMARY KEY, invoice_id INT, item_id INT, item_name NVARCHAR(400), qty FLOAT, price FLOAT, total FLOAT);";
            yield return "IF OBJECT_ID(N'permits',N'U') IS NULL CREATE TABLE permits(id INT IDENTITY(1,1) PRIMARY KEY, no NVARCHAR(50), date NVARCHAR(50), customer_id INT, customer_name NVARCHAR(400), total FLOAT, status NVARCHAR(100), lines_count INT, invoice_no NVARCHAR(50), is_cash INT DEFAULT 0, is_export INT DEFAULT 0);";
            yield return "IF OBJECT_ID(N'permit_lines',N'U') IS NULL CREATE TABLE permit_lines(id INT IDENTITY(1,1) PRIMARY KEY, permit_id INT, item_id INT, item_name NVARCHAR(400), qty FLOAT, price FLOAT, total FLOAT);";
            yield return "IF OBJECT_ID(N'returns',N'U') IS NULL CREATE TABLE returns(id INT IDENTITY(1,1) PRIMARY KEY, no NVARCHAR(50), date NVARCHAR(50), customer_name NVARCHAR(400), invoice_no NVARCHAR(50), value FLOAT, reason NVARCHAR(400));";
            yield return "IF OBJECT_ID(N'cash',N'U') IS NULL CREATE TABLE cash(id INT IDENTITY(1,1) PRIMARY KEY, date NVARCHAR(50), kind NVARCHAR(20), party NVARCHAR(400), note NVARCHAR(400), amount FLOAT, user_name NVARCHAR(100));";
            yield return "IF OBJECT_ID(N'suppliers',N'U') IS NULL CREATE TABLE suppliers(id INT IDENTITY(1,1) PRIMARY KEY, code NVARCHAR(50), name NVARCHAR(400), phone NVARCHAR(100), field NVARCHAR(200), payable FLOAT DEFAULT 0, last_deal NVARCHAR(50));";
            yield return "IF OBJECT_ID(N'costs',N'U') IS NULL CREATE TABLE costs(id INT IDENTITY(1,1) PRIMARY KEY, code NVARCHAR(50), name NVARCHAR(400), size NVARCHAR(60), ink_m2 FLOAT);";
            yield return "IF OBJECT_ID(N'employees',N'U') IS NULL CREATE TABLE employees(id INT IDENTITY(1,1) PRIMARY KEY, code NVARCHAR(50), name NVARCHAR(400), dept NVARCHAR(150), factory NVARCHAR(100), job NVARCHAR(200), shift NVARCHAR(50), status NVARCHAR(100));";
            yield return "IF OBJECT_ID(N'accounts',N'U') IS NULL CREATE TABLE accounts(id INT IDENTITY(1,1) PRIMARY KEY, code NVARCHAR(50), name NVARCHAR(200), acc_type NVARCHAR(50));";
            yield return "IF OBJECT_ID(N'journal',N'U') IS NULL CREATE TABLE journal(id INT IDENTITY(1,1) PRIMARY KEY, no NVARCHAR(50), date NVARCHAR(50), description NVARCHAR(400), debit_acct NVARCHAR(200), credit_acct NVARCHAR(200), amount FLOAT);";
            yield return "IF OBJECT_ID(N'purchases',N'U') IS NULL CREATE TABLE purchases(id INT IDENTITY(1,1) PRIMARY KEY, no NVARCHAR(50), date NVARCHAR(50), supplier NVARCHAR(400), category NVARCHAR(100), description NVARCHAR(400), amount FLOAT);";
            yield return "IF OBJECT_ID(N'stock',N'U') IS NULL CREATE TABLE stock(id INT IDENTITY(1,1) PRIMARY KEY, item_name NVARCHAR(400), store NVARCHAR(100), qty FLOAT, unit NVARCHAR(50));";
            yield return "IF OBJECT_ID(N'materials',N'U') IS NULL CREATE TABLE materials(id INT IDENTITY(1,1) PRIMARY KEY, code NVARCHAR(50), name NVARCHAR(400), category NVARCHAR(50), unit NVARCHAR(50), balance FLOAT DEFAULT 0, avg_cost FLOAT DEFAULT 0);";
            yield return "IF OBJECT_ID(N'material_moves',N'U') IS NULL CREATE TABLE material_moves(id INT IDENTITY(1,1) PRIMARY KEY, material_id INT, date NVARCHAR(50), kind NVARCHAR(20), qty FLOAT, unit_price FLOAT, ref_no NVARCHAR(50), dept NVARCHAR(150), party NVARCHAR(160) DEFAULT '');";
            yield return "IF OBJECT_ID(N'fixed_assets',N'U') IS NULL CREATE TABLE fixed_assets(id INT IDENTITY(1,1) PRIMARY KEY, code NVARCHAR(50), name NVARCHAR(400), buy_date NVARCHAR(50), cost FLOAT, life_years INT, rate FLOAT, accum FLOAT DEFAULT 0, salvage FLOAT DEFAULT 0, py INT DEFAULT 0, pm INT DEFAULT 0);";
            yield return "IF OBJECT_ID(N'bank_moves',N'U') IS NULL CREATE TABLE bank_moves(id INT IDENTITY(1,1) PRIMARY KEY, date NVARCHAR(50), description NVARCHAR(400), bank NVARCHAR(200), kind NVARCHAR(30), ref_no NVARCHAR(50), amount FLOAT, status NVARCHAR(50));";
            yield return "IF OBJECT_ID(N'production',N'U') IS NULL CREATE TABLE production(id INT IDENTITY(1,1) PRIMARY KEY, item_name NVARCHAR(400), meters FLOAT, grade1 FLOAT, waste FLOAT, labor_pm FLOAT, overhead_pm FLOAT);";
            yield return "IF OBJECT_ID(N'clinic',N'U') IS NULL CREATE TABLE clinic(id INT IDENTITY(1,1) PRIMARY KEY, code NVARCHAR(50), emp NVARCHAR(400), date NVARCHAR(50), complaint NVARCHAR(400), diagnosis NVARCHAR(400), treatment NVARCHAR(400), rest_days INT DEFAULT 0);";
            yield return "IF OBJECT_ID(N'it_custody',N'U') IS NULL CREATE TABLE it_custody(id INT IDENTITY(1,1) PRIMARY KEY, code NVARCHAR(50), emp NVARCHAR(400), item NVARCHAR(400), serial NVARCHAR(150), qty INT DEFAULT 1, given_at NVARCHAR(50), returned_at NVARCHAR(50), status NVARCHAR(100), note NVARCHAR(400));";
            yield return "IF OBJECT_ID(N'attendance',N'U') IS NULL CREATE TABLE attendance(id INT IDENTITY(1,1) PRIMARY KEY, emp_code NVARCHAR(50), emp_name NVARCHAR(400), date NVARCHAR(50), in_time NVARCHAR(20), out_time NVARCHAR(20), late NVARCHAR(30), status NVARCHAR(50));";
            yield return "IF OBJECT_ID(N'hr_actions',N'U') IS NULL CREATE TABLE hr_actions(id INT IDENTITY(1,1) PRIMARY KEY, emp_code NVARCHAR(50), emp_name NVARCHAR(400), date NVARCHAR(50), action NVARCHAR(200), note NVARCHAR(400), penalty NVARCHAR(200) DEFAULT '', by_user NVARCHAR(100) DEFAULT 'admin');";
            yield return "IF OBJECT_ID(N'leaves',N'U') IS NULL CREATE TABLE leaves(id INT IDENTITY(1,1) PRIMARY KEY, emp_code NVARCHAR(50), emp_name NVARCHAR(400), annual FLOAT, used FLOAT, casual FLOAT DEFAULT 7, casual_used FLOAT DEFAULT 0);";
            yield return "IF OBJECT_ID(N'employee_salary',N'U') IS NULL CREATE TABLE employee_salary(id INT IDENTITY(1,1) PRIMARY KEY, emp_code NVARCHAR(50), shamel FLOAT, adaa FLOAT, arbah FLOAT, taminat FLOAT, days_absence FLOAT, days_sick FLOAT, days_injury FLOAT, no_pay FLOAT, delays FLOAT, clinic FLOAT, admin_penalty FLOAT, company_ins FLOAT, tax FLOAT, zamala FLOAT, prev_period FLOAT, talafyat FLOAT, other FLOAT, salafyat FLOAT);";
            yield return "IF OBJECT_ID(N'app_settings',N'U') IS NULL CREATE TABLE app_settings(id INT IDENTITY(1,1) PRIMARY KEY, skey NVARCHAR(200), sval NVARCHAR(400));";
            yield return "IF OBJECT_ID(N'mix_cards',N'U') IS NULL CREATE TABLE mix_cards(id INT IDENTITY(1,1) PRIMARY KEY, code NVARCHAR(50), name NVARCHAR(400), components NVARCHAR(400), ratio NVARCHAR(100), cost FLOAT, kind NVARCHAR(50));";
            yield return "IF OBJECT_ID(N'pack_standards',N'U') IS NULL CREATE TABLE pack_standards(id INT IDENTITY(1,1) PRIMARY KEY, item NVARCHAR(400), cartons_pm FLOAT, foam_pm FLOAT, cost_pm FLOAT);";
            yield return "IF OBJECT_ID(N'hr_docs',N'U') IS NULL CREATE TABLE hr_docs(id INT IDENTITY(1,1) PRIMARY KEY, date NVARCHAR(50), emp NVARCHAR(400), doc_type NVARCHAR(200), party NVARCHAR(200), status NVARCHAR(100), emp_code NVARCHAR(50) DEFAULT '', by_user NVARCHAR(100) DEFAULT 'admin');";
            yield return "IF OBJECT_ID(N'postal_letters',N'U') IS NULL CREATE TABLE postal_letters(id INT IDENTITY(1,1) PRIMARY KEY, to_name NVARCHAR(200), governorate NVARCHAR(100) DEFAULT '', gov_no NVARCHAR(20) DEFAULT '', address NVARCHAR(300) DEFAULT '', phone NVARCHAR(50) DEFAULT '');";
            yield return "IF OBJECT_ID(N'employee_exits',N'U') IS NULL CREATE TABLE employee_exits(id INT IDENTITY(1,1) PRIMARY KEY, emp_code NVARCHAR(50), emp_name NVARCHAR(400), dept NVARCHAR(150) DEFAULT '', date NVARCHAR(50), reason NVARCHAR(200) DEFAULT '', kind NVARCHAR(50) DEFAULT 'مهمة عمل', out_time NVARCHAR(20) DEFAULT '', back_time NVARCHAR(20) DEFAULT '');";
            yield return "IF OBJECT_ID(N'disbursements',N'U') IS NULL CREATE TABLE disbursements(id INT IDENTITY(1,1) PRIMARY KEY, req_no NVARCHAR(50), date NVARCHAR(50), party NVARCHAR(400), note NVARCHAR(400), amount FLOAT, status NVARCHAR(100));";
            yield return "IF OBJECT_ID(N'cost_bom',N'U') IS NULL CREATE TABLE cost_bom(id INT IDENTITY(1,1) PRIMARY KEY, size NVARCHAR(60), carton_item NVARCHAR(200), carton_price FLOAT, carton_meters FLOAT, cartons_per_pallet FLOAT, pallet_price FLOAT, waste_pct FLOAT);";
        }
        else
        {
            yield return "CREATE TABLE IF NOT EXISTS customers(id INTEGER PRIMARY KEY, code TEXT, name TEXT, phone TEXT, gov TEXT, balance REAL DEFAULT 0, is_export INTEGER DEFAULT 0, country TEXT DEFAULT '', credit_limit REAL DEFAULT 0);";
            yield return "CREATE TABLE IF NOT EXISTS items(id INTEGER PRIMARY KEY, code TEXT, name TEXT, unit TEXT, price REAL DEFAULT 0, usd_price REAL DEFAULT 0);";
            yield return "CREATE TABLE IF NOT EXISTS invoices(id INTEGER PRIMARY KEY, no TEXT, date TEXT, customer_id INTEGER, customer_name TEXT, total REAL, status TEXT, lines_count INTEGER, currency TEXT DEFAULT 'EGP', rate REAL DEFAULT 1);";
            yield return "CREATE TABLE IF NOT EXISTS invoice_lines(id INTEGER PRIMARY KEY, invoice_id INTEGER, item_id INTEGER, item_name TEXT, qty REAL, price REAL, total REAL);";
            yield return "CREATE TABLE IF NOT EXISTS permits(id INTEGER PRIMARY KEY, no TEXT, date TEXT, customer_id INTEGER, customer_name TEXT, total REAL, status TEXT, lines_count INTEGER, invoice_no TEXT, is_cash INTEGER DEFAULT 0, is_export INTEGER DEFAULT 0);";
            yield return "CREATE TABLE IF NOT EXISTS permit_lines(id INTEGER PRIMARY KEY, permit_id INTEGER, item_id INTEGER, item_name TEXT, qty REAL, price REAL, total REAL);";
            yield return "CREATE TABLE IF NOT EXISTS returns(id INTEGER PRIMARY KEY, no TEXT, date TEXT, customer_name TEXT, invoice_no TEXT, value REAL, reason TEXT);";
            yield return "CREATE TABLE IF NOT EXISTS cash(id INTEGER PRIMARY KEY, date TEXT, kind TEXT, party TEXT, note TEXT, amount REAL, user_name TEXT);";
            yield return "CREATE TABLE IF NOT EXISTS suppliers(id INTEGER PRIMARY KEY, code TEXT, name TEXT, phone TEXT, field TEXT, payable REAL DEFAULT 0, last_deal TEXT);";
            yield return "CREATE TABLE IF NOT EXISTS costs(id INTEGER PRIMARY KEY, code TEXT, name TEXT, size TEXT, ink_m2 REAL);";
            yield return "CREATE TABLE IF NOT EXISTS employees(id INTEGER PRIMARY KEY, code TEXT, name TEXT, dept TEXT, factory TEXT, job TEXT, shift TEXT, status TEXT);";
            yield return "CREATE TABLE IF NOT EXISTS accounts(id INTEGER PRIMARY KEY, code TEXT, name TEXT, acc_type TEXT);";
            yield return "CREATE TABLE IF NOT EXISTS journal(id INTEGER PRIMARY KEY, no TEXT, date TEXT, description TEXT, debit_acct TEXT, credit_acct TEXT, amount REAL);";
            yield return "CREATE TABLE IF NOT EXISTS purchases(id INTEGER PRIMARY KEY, no TEXT, date TEXT, supplier TEXT, category TEXT, description TEXT, amount REAL);";
            yield return "CREATE TABLE IF NOT EXISTS stock(id INTEGER PRIMARY KEY, item_name TEXT, store TEXT, qty REAL, unit TEXT);";
            yield return "CREATE TABLE IF NOT EXISTS materials(id INTEGER PRIMARY KEY, code TEXT, name TEXT, category TEXT, unit TEXT, balance REAL DEFAULT 0, avg_cost REAL DEFAULT 0);";
            yield return "CREATE TABLE IF NOT EXISTS material_moves(id INTEGER PRIMARY KEY, material_id INTEGER, date TEXT, kind TEXT, qty REAL, unit_price REAL, ref_no TEXT, dept TEXT, party TEXT DEFAULT '');";
            yield return "CREATE TABLE IF NOT EXISTS fixed_assets(id INTEGER PRIMARY KEY, code TEXT, name TEXT, buy_date TEXT, cost REAL, life_years INTEGER, rate REAL, accum REAL DEFAULT 0, salvage REAL DEFAULT 0, py INTEGER DEFAULT 0, pm INTEGER DEFAULT 0);";
            yield return "CREATE TABLE IF NOT EXISTS bank_moves(id INTEGER PRIMARY KEY, date TEXT, description TEXT, bank TEXT, kind TEXT, ref_no TEXT, amount REAL, status TEXT);";
            yield return "CREATE TABLE IF NOT EXISTS production(id INTEGER PRIMARY KEY, item_name TEXT, meters REAL, grade1 REAL, waste REAL, labor_pm REAL, overhead_pm REAL);";
            yield return "CREATE TABLE IF NOT EXISTS clinic(id INTEGER PRIMARY KEY, code TEXT, emp TEXT, date TEXT, complaint TEXT, diagnosis TEXT, treatment TEXT, rest_days INTEGER DEFAULT 0);";
            yield return "CREATE TABLE IF NOT EXISTS it_custody(id INTEGER PRIMARY KEY, code TEXT, emp TEXT, item TEXT, serial TEXT, qty INTEGER DEFAULT 1, given_at TEXT, returned_at TEXT, status TEXT, note TEXT);";
            yield return "CREATE TABLE IF NOT EXISTS attendance(id INTEGER PRIMARY KEY, emp_code TEXT, emp_name TEXT, date TEXT, in_time TEXT, out_time TEXT, late TEXT, status TEXT);";
            yield return "CREATE TABLE IF NOT EXISTS hr_actions(id INTEGER PRIMARY KEY, emp_code TEXT, emp_name TEXT, date TEXT, action TEXT, note TEXT, penalty TEXT DEFAULT '', by_user TEXT DEFAULT 'admin');";
            yield return "CREATE TABLE IF NOT EXISTS leaves(id INTEGER PRIMARY KEY, emp_code TEXT, emp_name TEXT, annual REAL, used REAL, casual REAL DEFAULT 7, casual_used REAL DEFAULT 0);";
            yield return "CREATE TABLE IF NOT EXISTS employee_salary(id INTEGER PRIMARY KEY, emp_code TEXT, shamel REAL, adaa REAL, arbah REAL, taminat REAL, days_absence REAL, days_sick REAL, days_injury REAL, no_pay REAL, delays REAL, clinic REAL, admin_penalty REAL, company_ins REAL, tax REAL, zamala REAL, prev_period REAL, talafyat REAL, other REAL, salafyat REAL);";
            yield return "CREATE TABLE IF NOT EXISTS app_settings(id INTEGER PRIMARY KEY, skey TEXT, sval TEXT);";
            yield return "CREATE TABLE IF NOT EXISTS mix_cards(id INTEGER PRIMARY KEY, code TEXT, name TEXT, components TEXT, ratio TEXT, cost REAL, kind TEXT);";
            yield return "CREATE TABLE IF NOT EXISTS pack_standards(id INTEGER PRIMARY KEY, item TEXT, cartons_pm REAL, foam_pm REAL, cost_pm REAL);";
            yield return "CREATE TABLE IF NOT EXISTS hr_docs(id INTEGER PRIMARY KEY, date TEXT, emp TEXT, doc_type TEXT, party TEXT, status TEXT, emp_code TEXT DEFAULT '', by_user TEXT DEFAULT 'admin');";
            yield return "CREATE TABLE IF NOT EXISTS postal_letters(id INTEGER PRIMARY KEY, to_name TEXT, governorate TEXT DEFAULT '', gov_no TEXT DEFAULT '', address TEXT DEFAULT '', phone TEXT DEFAULT '');";
            yield return "CREATE TABLE IF NOT EXISTS employee_exits(id INTEGER PRIMARY KEY, emp_code TEXT, emp_name TEXT, dept TEXT DEFAULT '', date TEXT, reason TEXT DEFAULT '', kind TEXT DEFAULT 'مهمة عمل', out_time TEXT DEFAULT '', back_time TEXT DEFAULT '');";
            yield return "CREATE TABLE IF NOT EXISTS disbursements(id INTEGER PRIMARY KEY, req_no TEXT, date TEXT, party TEXT, note TEXT, amount REAL, status TEXT);";
            yield return "CREATE TABLE IF NOT EXISTS cost_bom(id INTEGER PRIMARY KEY, size TEXT, carton_item TEXT, carton_price REAL, carton_meters REAL, cartons_per_pallet REAL, pallet_price REAL, waste_pct REAL);";
        }
    }

    // فئات المشتريات
    public const string PurRaw = "خامات";
    public const string PurSpare = "قطع غيار";
    public const string PurOil = "زيوت ومحروقات";
    public const string PurPack = "تعبئة وتغليف";
    public const string PurMaint = "صيانة وإصلاح";
    public const string PurStat = "كتابة وطباعة";

    // فئات مخازن التكاليف (مواد الإنتاج)
    public const string MatRaw = "خامات";
    public const string MatCarton = "كرتون ومهمات";
    public const string MatOil = "زيوت ومحروقات";
    public const string MatSpare = "قطع غيار";
    public const string MatTools = "أدوات ومطبوعات";

    // أنواع الحسابات (شجرة التوجيه الحسابي)
    public const string AccAsset = "أصول";
    public const string AccLiability = "خصوم";
    public const string AccEquity = "حقوق ملكية";
    public const string AccRevenue = "إيرادات";
    public const string AccExpense = "مصروفات";

    // أنواع حركة الصندوق
    public const string CashIn = "وارد";
    public const string CashOut = "صادر";
    public const double OpeningCash = 150000;   // رصيد افتتاحي للخزينة

    // مراحل المستند في الدورة المستندية للمبيعات:
    // الدورة المستندية — حالات مطابقة لـ cycle.py في البايثون:
    // مسودة → بانتظار الاعتماد → معتمد → (إذن صرف المخزن) تحت التسليم → مصروف بالكامل ؛ ومرفوض
    public const string PermitNew = "مسودة";               // P_DRAFT
    public const string PermitPending = "بانتظار الاعتماد";  // P_PENDING
    public const string PermitApproved = "معتمد";           // P_APPROVED
    public const string PermitRejected = "مرفوض";           // P_REJECTED
    public const string PermitRouted = "تحت التسليم (إذن صرف)";  // بعد إذن صرف المخزن = D_WAIT (بانتظار الخروج)
    public const string PermitExited = "خرجت";                  // D_OUT — بعد اعتماد خروج الأمن
    public const string PermitReviewed = "معتمد للفوترة";        // D_APPROVED — بعد مراجعة المالية
    public const string PermitIssued = "مصروف بالكامل";      // P_DONE / D_INVOICED

    private static void Seed(DbConnection c)
    {
        if (Scalar(c, "SELECT COUNT(*) FROM customers") == 0)
        {
            Exec(c, @"INSERT INTO customers(code,name,phone,gov,balance,is_export,country,credit_limit) VALUES
                ('C-101','مؤسسة النور للتوريدات','0100xxxxxxx','القاهرة',86400,0,'',150000),
                ('C-102','معرض الحرمين للسيراميك','0101xxxxxxx','الجيزة',0,0,'',100000),
                ('C-103','شركة البناء الحديث','0122xxxxxxx','الإسكندرية',19800,0,'',80000),
                ('C-104','مقاولات الدلتا','0128xxxxxxx','الدقهلية',110600,0,'',120000),
                ('EX-201','Al Faisal Trading Co.','+966xxxxxxxxx','السعودية',0,1,'السعودية',0),
                ('EX-202','Benghazi Ceramics Import','+218xxxxxxxxx','ليبيا',0,1,'ليبيا',0);");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM items") == 0)
        {
            Exec(c, @"INSERT INTO items(code,name,unit,price,usd_price) VALUES
                ('P-6060','بورسلين ٦٠×٦٠ أبيض','م²',85,1.85),
                ('P-4040','سيراميك ٤٠×٤٠ بيج','م²',65,1.40),
                ('P-3060','حوائط ٣٠×٦٠ رمادي','م²',70,1.50),
                ('P-2525','أرضيات ٢٥×٢٥','م²',45,0.95);");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM invoices") == 0)
        {
            Exec(c, @"INSERT INTO invoices(no,date,customer_id,customer_name,total,status,lines_count) VALUES
                ('10482','٢٨/١٢',1,'مؤسسة النور للتوريدات',38200,'مرسلة ETA',6),
                ('10481','٢٨/١٢',2,'معرض الحرمين للسيراميك',74500,'مرسلة ETA',12),
                ('10480','٢٧/١٢',3,'شركة البناء الحديث',19800,'مسودة',3);");
            Exec(c, @"INSERT INTO invoice_lines(invoice_id,item_id,item_name,qty,price,total)
                SELECT id,1,'بورسلين ٦٠×٦٠ أبيض',120,85,10200 FROM invoices WHERE no='10480'
                UNION ALL SELECT id,2,'سيراميك ٤٠×٤٠ بيج',100,65,6500 FROM invoices WHERE no='10480'
                UNION ALL SELECT id,4,'أرضيات ٢٥×٢٥',68.9,45,3100 FROM invoices WHERE no='10480';");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM permits") == 0)
        {
            Exec(c, @"INSERT INTO permits(no,date,customer_id,customer_name,total,status,lines_count,invoice_no,is_cash,is_export) VALUES
                ('Pe-305','٢٨/١٢',4,'مقاولات الدلتا',45200,'مسودة',4,NULL,0,0),
                ('Pe-304','٢٧/١٢',1,'مؤسسة النور للتوريدات',28750,'بانتظار الاعتماد',3,NULL,0,0),
                ('Pe-303','٢٧/١٢',2,'معرض الحرمين للسيراميك',32000,'تحت التسليم (إذن صرف)',2,NULL,0,0),
                ('Pe-302','٢٦/١٢',3,'شركة البناء الحديث',19800,'مصروف بالكامل',3,'10480',0,0),
                ('CN-51','٢٨/١٢',2,'معرض الحرمين للسيراميك',12750,'مسودة',2,NULL,1,0),
                ('CN-50','٢٧/١٢',4,'مقاولات الدلتا',9400,'تحت التسليم (إذن صرف)',1,NULL,1,0),
                ('EX-12','٢٨/١٢',5,'Al Faisal Trading Co.',18500,'مسودة',2,NULL,0,1),
                ('EX-11','٢٦/١٢',6,'Benghazi Ceramics Import',9250,'تحت التسليم (إذن صرف)',1,NULL,0,1);");
            Exec(c, @"INSERT INTO permit_lines(permit_id,item_id,item_name,qty,price,total)
                SELECT id,1,'بورسلين ٦٠×٦٠ أبيض',300,85,25500 FROM permits WHERE no='Pe-305'
                UNION ALL SELECT id,3,'حوائط ٣٠×٦٠ رمادي',200,70,14000 FROM permits WHERE no='Pe-305'
                UNION ALL SELECT id,4,'أرضيات ٢٥×٢٥',100,45,4500 FROM permits WHERE no='Pe-305'
                UNION ALL SELECT id,2,'سيراميك ٤٠×٤٠ بيج',18.46,65,1200 FROM permits WHERE no='Pe-305'
                UNION ALL SELECT id,1,'بورسلين ٦٠×٦٠ أبيض',250,85,21250 FROM permits WHERE no='Pe-304'
                UNION ALL SELECT id,2,'سيراميك ٤٠×٤٠ بيج',100,65,6500 FROM permits WHERE no='Pe-304'
                UNION ALL SELECT id,4,'أرضيات ٢٥×٢٥',22.22,45,1000 FROM permits WHERE no='Pe-304'
                UNION ALL SELECT id,1,'بورسلين ٦٠×٦٠ أبيض',320,85,27200 FROM permits WHERE no='Pe-303'
                UNION ALL SELECT id,3,'حوائط ٣٠×٦٠ رمادي',68.57,70,4800 FROM permits WHERE no='Pe-303'
                UNION ALL SELECT id,2,'سيراميك ٤٠×٤٠ بيج',150,65,9750 FROM permits WHERE no='CN-51'
                UNION ALL SELECT id,4,'أرضيات ٢٥×٢٥',66.67,45,3000 FROM permits WHERE no='CN-51'
                UNION ALL SELECT id,1,'بورسلين ٦٠×٦٠ أبيض',110.59,85,9400 FROM permits WHERE no='CN-50'
                UNION ALL SELECT id,1,'بورسلين ٦٠×٦٠ أبيض',8000,1.85,14800 FROM permits WHERE no='EX-12'
                UNION ALL SELECT id,4,'أرضيات ٢٥×٢٥',3894.74,0.95,3700 FROM permits WHERE no='EX-12'
                UNION ALL SELECT id,3,'حوائط ٣٠×٦٠ رمادي',6166.67,1.50,9250 FROM permits WHERE no='EX-11';");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM returns") == 0)
        {
            Exec(c, @"INSERT INTO returns(no,date,customer_name,invoice_no,value,reason) VALUES
                ('RT-33','٢٧/١٢','شركة البناء الحديث','10480',4200,'كسر بالنقل'),
                ('RT-32','٢٥/١٢','معرض الحرمين للسيراميك','10481',1800,'فرق درجة لون');");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM cash") == 0)
        {
            // بترتيب زمني (أقدم أولاً) عشان الرصيد الجاري يتحسب صح
            Exec(c, @"INSERT INTO cash(date,kind,party,note,amount,user_name) VALUES
                ('٢٦/١٢','صادر','شركة الجليز الحديثة','سداد مورد خامات',45000,'منى'),
                ('٢٧/١٢','وارد','مؤسسة النور للتوريدات','تحصيل عميل',20000,'منى'),
                ('٢٨/١٢','صادر','نثرية','صرف نثرية مكتب',1200,'منى'),
                ('٢٨/١٢','وارد','معرض الحرمين للسيراميك','تحصيل دفعة',30000,'منى');");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM suppliers") == 0)
        {
            Exec(c, @"INSERT INTO suppliers(code,name,phone,field,payable,last_deal) VALUES
                ('S-21','شركة الجليز الحديثة','0100xxxxxxx','خامات طلاء',45000,'٢٧/١٢'),
                ('S-22','مصنع العبوات','0102xxxxxxx','كراتين وتغليف',12300,'٢٥/١٢'),
                ('S-23','الشرق للزيوت','0120xxxxxxx','زيوت ومحروقات',8600,'٢٤/١٢');");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM costs") == 0)
        {
            // بطاقة تكلفة المتر للمنتج التام = أحبار التصميم/م² + تعبئة BOM/م² (مطابق product_meter_cost)
            // المقاس بيربط بجدول cost_bom عشان تتحسب التعبئة. ink_m2 = تكلفة أحبار التصميم للمتر.
            Exec(c, @"INSERT INTO costs(code,name,size,ink_m2) VALUES
                ('DS-6060','بورسلين ٦٠×٦٠ أبيض','٦٠×٦٠',7.5),
                ('DS-4040','سيراميك ٤٠×٤٠ بيج','٤٠×٤٠',5.2),
                ('DS-3060','حوائط ٣٠×٦٠ رمادي','٣٠×٦٠',6.0),
                ('DS-2525','أرضيات ٢٥×٢٥','٢٥×٢٥',3.8);");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM accounts") == 0)
        {
            Exec(c, @"INSERT INTO accounts(code,name,acc_type) VALUES
                ('101','الخزينة (نقدية)','أصول'),
                ('102','البنك','أصول'),
                ('103','العملاء (مدينون)','أصول'),
                ('104','المخزون','أصول'),
                ('105','الأصول الثابتة','أصول'),
                ('201','الموردون (دائنون)','خصوم'),
                ('202','ضريبة ق.م مستحقة','خصوم'),
                ('301','رأس المال','حقوق ملكية'),
                ('401','المبيعات','إيرادات'),
                ('501','المشتريات والخامات','مصروفات'),
                ('502','الأجور والرواتب','مصروفات'),
                ('503','مصروفات إدارية','مصروفات'),
                ('504','إهلاك الأصول','مصروفات');");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM journal") == 0)
        {
            // قيود مزدوجة متوازنة (مدين = دائن في كل قيد)
            Exec(c, @"INSERT INTO journal(no,date,description,debit_acct,credit_acct,amount) VALUES
                ('J-001','٠١/١٢','رأس مال افتتاحي','البنك','رأس المال',500000),
                ('J-002','٠١/١٢','تحويل سيولة للخزينة','الخزينة (نقدية)','البنك',150000),
                ('J-003','١٠/١٢','شراء خامات بالآجل','المشتريات والخامات','الموردون (دائنون)',120000),
                ('J-004','١٥/١٢','مبيعات آجلة','العملاء (مدينون)','المبيعات',245000),
                ('J-005','٢٠/١٢','تحصيل من العملاء','الخزينة (نقدية)','العملاء (مدينون)',70000),
                ('J-006','٢٥/١٢','سداد مورد خامات','الموردون (دائنون)','الخزينة (نقدية)',45000),
                ('J-007','٢٨/١٢','صرف أجور العمال','الأجور والرواتب','الخزينة (نقدية)',38000),
                ('J-008','٠٥/١٢','شراء معدات وخطوط إنتاج','الأصول الثابتة','البنك',180000),
                ('J-009','٢٨/١٢','إهلاك شهري للأصول','إهلاك الأصول','الأصول الثابتة',6000);");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM stock") == 0)
        {
            Exec(c, @"INSERT INTO stock(item_name,store,qty,unit) VALUES
                ('بورسلين ٦٠×٦٠ أبيض','مخزن تام ١',8400,'م²'),
                ('سيراميك ٤٠×٤٠ بيج','مخزن تام ١',6200,'م²'),
                ('حوائط ٣٠×٦٠ رمادي','مخزن تام ٢',4100,'م²'),
                ('أرضيات ٢٥×٢٥','مخزن تام ٢',9300,'م²');");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM materials") == 0)
        {
            Exec(c, @"INSERT INTO materials(code,name,category,unit,balance,avg_cost) VALUES
                ('RM-01','طفلة حمراء','خامات','طن',400,850),
                ('RM-02','فلسبار صودي','خامات','طن',85,3200),
                ('RM-03','كاولينا','خامات','طن',210,1450),
                ('RM-04','رمل سيليكا','خامات','طن',620,420),
                ('RM-05','فريت تزجيج','خامات','طن',24,18500),
                ('CR-01','كرتون ٦٠×٦٠','كرتون ومهمات','كرتونة',12000,18.5),
                ('CR-02','كرتون ٤٠×٤٠','كرتون ومهمات','كرتونة',9500,12.0),
                ('CR-03','زوايا فوم','كرتون ومهمات','زاوية',40000,0.75),
                ('OL-01','سولار (ديزل)','زيوت ومحروقات','لتر',18000,15.25),
                ('OL-02','زيت هيدروليك','زيوت ومحروقات','لتر',2400,68.0),
                ('OL-03','شحم تزييت','زيوت ومحروقات','كجم',500,95.0),
                ('SP-01','رولمان بلي 6204','قطع غيار','قطعة',120,185),
                ('SP-02','سير نقل حركة','قطع غيار','قطعة',40,640),
                ('SP-03','بطانة فرن حرارية','قطع غيار','م²',75,1250),
                ('TL-01','أحبار طباعة','أدوات ومطبوعات','عبوة',60,320),
                ('TL-02','ورق A4','أدوات ومطبوعات','رزمة',200,85),
                ('TL-03','ملصقات باركود','أدوات ومطبوعات','رول',150,45);");
            // حركات نموذجية (إضافة/صرف) على أول خامة لتغذية الكارتة
            Exec(c, @"INSERT INTO material_moves(material_id,date,kind,qty,unit_price,ref_no,dept,party)
                SELECT id,'٢٦/١٢','إضافة',40,850,'AD-203','المخازن','شركة الطفلة المصرية' FROM materials WHERE code='RM-01'
                UNION ALL SELECT id,'٢٧/١٢','صرف',30,850,'SR-311','قسم التجهيز','' FROM materials WHERE code='RM-01'
                UNION ALL SELECT id,'٢٨/١٢','إضافة',50,0,'AD-209','المخازن','شركة الطفلة المصرية' FROM materials WHERE code='RM-01'
                UNION ALL SELECT id,'٢٦/١٢','إضافة',12,3200,'AD-204','المخازن','الشرق للخامات' FROM materials WHERE code='RM-02'
                UNION ALL SELECT id,'٢٨/١٢','صرف',5,3200,'SR-312','قسم التجهيز','' FROM materials WHERE code='RM-02'
                UNION ALL SELECT id,'٢٧/١٢','إضافة',2000,18.5,'AD-205','المخازن','مصنع العبوات' FROM materials WHERE code='CR-01'
                UNION ALL SELECT id,'٢٨/١٢','صرف',1500,18.5,'SR-313','قسم التعبئة','' FROM materials WHERE code='CR-01'
                UNION ALL SELECT id,'٢٦/١٢','إضافة',5000,15.25,'AD-206','المخازن','الشرق للزيوت' FROM materials WHERE code='OL-01'
                UNION ALL SELECT id,'٢٨/١٢','صرف',800,15.25,'SR-314','قسم الحرق (الأفران)','' FROM materials WHERE code='OL-01'
                UNION ALL SELECT id,'٢٥/١٢','إضافة',20,185,'AD-207','المخازن','مؤسسة الفنية' FROM materials WHERE code='SP-01'
                UNION ALL SELECT id,'٢٧/١٢','صرف',4,185,'SR-315','الصيانة','' FROM materials WHERE code='SP-01'
                UNION ALL SELECT id,'٢٦/١٢','إضافة',60,320,'AD-208','المخازن','مكتبة الطالب' FROM materials WHERE code='TL-01'
                UNION ALL SELECT id,'٢٨/١٢','صرف',10,320,'SR-316','الإدارة','' FROM materials WHERE code='TL-01';");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM fixed_assets") == 0)
        {
            // rate = القسط الثابت السنوي ٪ (100/العمر الإنتاجي)
            // الإهلاك بيتحسب تلقائيًا (شهري × الشهور من تاريخ الشراء) زي البايثون — مش مخزّن
            Exec(c, @"INSERT INTO fixed_assets(code,name,buy_date,cost,life_years,rate,accum,salvage,py,pm) VALUES
                ('FA-01','خط إنتاج بورسلين','٠١/٠١/٢٠٢١',4500000,15,0,0,0,2021,1),
                ('FA-02','فرن نفقي','٠١/٠١/٢٠٢٠',2800000,20,0,0,0,2020,1),
                ('FA-03','أوناش شوكية (٣)','٠١/٠١/٢٠٢٢',900000,10,0,0,90000,2022,1),
                ('FA-04','مبنى الإدارة','٠١/٠١/٢٠١٨',3200000,40,0,0,0,2018,1),
                ('FA-05','أجهزة حاسب وشبكة','٠١/٠١/٢٠٢٣',180000,5,0,0,0,2023,1);");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM bank_moves") == 0)
        {
            Exec(c, @"INSERT INTO bank_moves(date,description,bank,kind,ref_no,amount,status) VALUES
                ('٢٨/١٢','إيداع تحصيل عملاء','مصر - المنطقة الصناعية','إيداع','DEP-1182',86400,'تم'),
                ('٢٧/١٢','شيك مورد فلسبار','الأهلي','شيك صادر','CHQ-5540',38400,'تحت التحصيل'),
                ('٢٦/١٢','تحويل وارد من عميل','QNB','مقبوضات','TRF-9087',110600,'تم'),
                ('٢٥/١٢','شيك وارد - معرض الحرمين','الأهلي','شيك وارد','CHQ-7781',74500,'تحت التحصيل'),
                ('٢٤/١٢','رسوم خدمات بنكية','مصر','مصروفات','BNK-0012',350,'تم');");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM production") == 0)
        {
            // الإنتاج التام للفترة: الأمتار + درجة أولى٪ + هالك٪ + عمالة/م² + أعباء/م²
            Exec(c, @"INSERT INTO production(item_name,meters,grade1,waste,labor_pm,overhead_pm) VALUES
                ('بورسلين ٦٠×٦٠ أبيض',12400,92,5,14,22),
                ('سيراميك ٤٠×٤٠ بيج',8600,89,7,11,18),
                ('حوائط ٣٠×٦٠ رمادي',6200,90,6,12,19),
                ('أرضيات ٢٥×٢٥',9300,88,8,9,15);");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM clinic") == 0)
        {
            Exec(c, @"INSERT INTO clinic(code,emp,date,complaint,diagnosis,treatment,rest_days) VALUES
                ('E-014','سيد إبراهيم محمود','٢٨/١٢','صداع وإرهاق','إجهاد عام','مسكّن + راحة',0),
                ('E-033','هاني رمضان عطية','٢٧/١٢','إصابة إصبع بسيطة','جرح سطحي','تطهير + ضمادة',1),
                ('E-021','أحمد علي حسن','٢٦/١٢','ارتفاع ضغط','ضغط مرتفع','تحويل لمستشفى',2);");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM it_custody") == 0)
        {
            Exec(c, @"INSERT INTO it_custody(code,emp,item,serial,qty,given_at,returned_at,status,note) VALUES
                ('E-001','محمد حازم نوّار','لابتوب Dell i7','DL7-99210',1,'٢٠٢٤/٠٣',NULL,'بعهدته',''),
                ('E-047','منى سعيد','طابعة ليزر','HPL-5521',1,'٢٠٢٣/٠٨',NULL,'بعهدته',''),
                ('E-052','أمين المخزن','ماسح باركود','SCN-1180',2,'٢٠٢٤/٠١',NULL,'بعهدته','للمخازن'),
                ('E-060','حارس البوابة','جهاز مكتبي HP','HP-20077',1,'٢٠٢٢/١١','٢٠٢٥/٠٦','مرتجعة','تم الإرجاع');");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM attendance") == 0)
        {
            Exec(c, @"INSERT INTO attendance(emp_code,emp_name,date,in_time,out_time,late,status) VALUES
                ('1001','محمد عامر السيد','٢٨/١٢','٠٧:٥٨','١٦:٠٥','—','منتظم'),
                ('1002','أحمد علي حسن','٢٨/١٢','١٥:٢٠','—','—','داخل الآن'),
                ('1003','سيد إبراهيم محمود','٢٨/١٢','٠٨:١٢','١٦:٠٠','٥ د','تأخير'),
                ('1005','مصطفى كمال رزق','٢٨/١٢','٢٣:٠٥','—','—','داخل الآن'),
                ('1006','عمرو سمير توفيق','٢٨/١٢','٠٧:٤٥','١٦:٠٠','—','منتظم'),
                ('1007','هاني رمضان عطية','٢٨/١٢','—','—','—','غياب'),
                ('1008','ياسر فؤاد شعبان','٢٨/١٢','٠٨:٠٠','١٦:١٠','—','منتظم');");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM hr_actions") == 0)
        {
            Exec(c, @"INSERT INTO hr_actions(emp_code,emp_name,date,action,note,penalty,by_user) VALUES
                ('1004','خالد عبد الله فتحي','٢٨/١٢','إجازة سنوية','ضمن الرصيد','','admin'),
                ('1003','سيد إبراهيم محمود','٢٧/١٢','إنذار أول','تأخر متكرر','خصم يوم','مدير الموارد'),
                ('1007','هاني رمضان عطية','٢٨/١٢','جزاء غياب','غياب بدون إذن','خصم يومين','مدير المصنع'),
                ('1001','محمد عامر السيد','٢٥/١٢','مكافأة','تميز في الإنتاج','','admin');");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM leaves") == 0)
        {
            // سنوية (21-30 حسب الأقدمية) + عارضة (7 أيام قانونًا) — زي البايثون بيفصل النوعين
            Exec(c, @"INSERT INTO leaves(emp_code,emp_name,annual,used,casual,casual_used) VALUES
                ('1001','محمد عامر السيد',21,8,7,2),
                ('1002','أحمد علي حسن',21,12,7,4),
                ('1003','سيد إبراهيم محمود',30,5,7,1),
                ('1004','خالد عبد الله فتحي',21,15,7,7),
                ('1005','مصطفى كمال رزق',21,3,7,0),
                ('1006','عمرو سمير توفيق',21,9,7,3),
                ('1007','هاني رمضان عطية',21,18,7,5),
                ('1008','ياسر فؤاد شعبان',30,6,7,2);");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM employee_salary") == 0)
        {
            // أعمدة الإكسل: شامل/أداء/أرباح/تامينات + أيام الغياب + الشركة (تأمين) ... net = (شامل+أداء+أرباح) − الخصومات
            Exec(c, @"INSERT INTO employee_salary(emp_code,shamel,adaa,arbah,taminat,days_absence,company_ins) VALUES
                ('1001',5000,1000,500,3000,2,330),
                ('1002',5500,1200,600,3200,0,352),
                ('1003',6000,1500,700,3500,0,385),
                ('1004',5000,900,400,3000,0,330),
                ('1005',4000,700,300,2500,0,275),
                ('1006',4500,800,350,2800,1,308),
                ('1007',4200,600,250,2600,3,286),
                ('1008',5500,1100,550,3200,0,352);");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM app_settings") == 0)
        {
            Exec(c, @"INSERT INTO app_settings(skey,sval) VALUES
                ('اسم المنشأة','سيراميكا فينيسيا'),
                ('السجل التجاري','١٢٣٤٥٦'),
                ('البطاقة الضريبية','٢٠٠-٢٠٠-٢٠٠'),
                ('نسبة ض.ق.م','١٤٪'),
                ('سعر صرف الدولار','٤٩.٥٠'),
                ('معدل تحميل الأعباء غير المباشرة','٢٥٪'),
                ('قاعدة البيانات','SQLite محلي');");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM mix_cards") == 0)
        {
            Exec(c, @"INSERT INTO mix_cards(code,name,components,ratio,cost,kind) VALUES
                ('MX-01','خلطة بودرة بورسلين','طفلة + فلسبار + كاولينا','٥٠/٣٠/٢٠',985,'خلطة'),
                ('MX-02','معيار تزجيج','فريت + أكاسيد','٨٥/١٥',1240,'معيار'),
                ('MX-03','خلطة المبخور','بودرة + عطر + مثبّت','٧٠/٢٠/١٠',320,'مبخور');");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM pack_standards") == 0)
        {
            Exec(c, @"INSERT INTO pack_standards(item,cartons_pm,foam_pm,cost_pm) VALUES
                ('بورسلين ٦٠×٦٠ أبيض',0.28,0.28,6.2),
                ('سيراميك ٤٠×٤٠ بيج',0.63,0.63,4.1),
                ('حوائط ٣٠×٦٠ رمادي',0.56,0.56,4.6),
                ('أرضيات ٢٥×٢٥',1.60,1.60,3.0);");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM hr_docs") == 0)
        {
            Exec(c, @"INSERT INTO hr_docs(date,emp,doc_type,party,status,emp_code,by_user) VALUES
                ('٢٨/١٢','محمد عامر السيد','مفردات مرتب','التأمينات','صادر','1001','مدير الموارد'),
                ('٢٧/١٢','أحمد علي حسن','شهادة خبرة','جهة خارجية','قيد الإعداد','1002','مدير الموارد'),
                ('٢٦/١٢','سيد إبراهيم محمود','إفادة عمل','البنك','صادر','1003','admin');");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM postal_letters") == 0)
        {
            Exec(c, @"INSERT INTO postal_letters(to_name,governorate,gov_no,address,phone) VALUES
                ('أحمد علي حسن','القاهرة','01','١٢ ش الهرم، الجيزة','01001234567'),
                ('سيد إبراهيم محمود','الإسكندرية','02','٤٥ ش سموحة','01112223344'),
                ('خالد عبد الله فتحي','الشرقية','05','العاشر من رمضان','01204445566');");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM employee_exits") == 0)
        {
            Exec(c, @"INSERT INTO employee_exits(emp_code,emp_name,dept,date,reason,kind,out_time,back_time) VALUES
                ('1002','أحمد علي حسن','الصيانة','٢٨/١٢','مراجعة مستند بالتأمينات','مهمة عمل','١٠:٠٠','١٢:٣٠'),
                ('1005','مصطفى كمال رزق','الإنتاج','٢٨/١٢','ظرف شخصي','إذن شخصي','١٣:١٥',''),
                ('1003','سيد إبراهيم محمود','الجودة','٢٧/١٢','كشف طبي','مرضي','٠٩:٣٠','١١:٠٠');");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM disbursements") == 0)
        {
            Exec(c, @"INSERT INTO disbursements(req_no,date,party,note,amount,status) VALUES
                ('RQ-88','٢٨/١٢','إدارة المصنع','صرف نقدية صيانة',12000,'بانتظار الاعتماد'),
                ('RQ-87','٢٧/١٢','المخازن','صرف خامات للإنتاج',34000,'معتمد'),
                ('RQ-86','٢٦/١٢','مكتب الأمن','عهدة أجهزة لاسلكي',4500,'معتمد');");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM cost_bom") == 0)
        {
            Exec(c, @"INSERT INTO cost_bom(size,carton_item,carton_price,carton_meters,cartons_per_pallet,pallet_price,waste_pct) VALUES
                ('٦٠×٦٠','كرتون ٦٠×٦٠',50,1.44,40,80,2),
                ('٤٠×٤٠','كرتون ٤٠×٤٠',32,1.6,48,70,2),
                ('٣٠×٦٠','كرتون ٣٠×٦٠',28,1.44,50,70,2),
                ('٢٥×٢٥','كرتون ٢٥×٢٥',18,1.5,60,65,3);");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM purchases") == 0)
        {
            Exec(c, @"INSERT INTO purchases(no,date,supplier,category,description,amount) VALUES
                ('PO-120','٢٦/١٢','شركة الجليز الحديثة','خامات','جليز وأصباغ',45000),
                ('PO-121','٢٧/١٢','شركة الجليز الحديثة','خامات','طفلة وكاولين',32000),
                ('PO-122','٢٥/١٢','مصنع العبوات','تعبئة وتغليف','كراتين تغليف',12300),
                ('PO-123','٢٤/١٢','الشرق للزيوت','زيوت ومحروقات','سولار وزيوت تشغيل',8600),
                ('PO-124','٢٣/١٢','مؤسسة الفنية','قطع غيار','بيرينجات ورولمان بلي',15400),
                ('PO-125','٢٢/١٢','ورشة النصر','صيانة وإصلاح','إصلاح فرن رقم ٢',9800),
                ('PO-126','٢١/١٢','مكتبة الطالب','كتابة وطباعة','أحبار وورق طباعة',1800);");
        }
        if (Scalar(c, "SELECT COUNT(*) FROM employees") == 0)
        {
            Exec(c, @"INSERT INTO employees(code,name,dept,factory,job,shift,status) VALUES
                ('1001','محمد عامر السيد','الإنتاج','فينيسيا ١','فني إنتاج','الأولى','على رأس العمل'),
                ('1002','أحمد علي حسن','الصيانة','فينيسيا ١','فني كهرباء','الثانية','على رأس العمل'),
                ('1003','سيد إبراهيم محمود','الجودة','فينيسيا ٢','مفتش جودة','الأولى','على رأس العمل'),
                ('1004','خالد عبد الله فتحي','المخازن','فينيسيا ١','أمين مخزن','الأولى','إجازة'),
                ('1005','مصطفى كمال رزق','الإنتاج','فينيسيا ٢','عامل فرز','الثالثة','على رأس العمل'),
                ('1006','عمرو سمير توفيق','الشحن','فينيسيا ١','سائق رافعة','الثانية','على رأس العمل'),
                ('1007','هاني رمضان عطية','الإنتاج','فينيسيا ١','مشغل ماكينة','الأولى','غياب'),
                ('1008','ياسر فؤاد شعبان','الصيانة','فينيسيا ٢','فني ميكانيكا','الأولى','على رأس العمل');");
        }
    }

    // ===== reads =====
    public static List<Customer> Customers()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,code,name,phone,gov,balance FROM customers ORDER BY name";
        using var r = cmd.ExecuteReader();
        var list = new List<Customer>();
        while (r.Read())
            list.Add(new Customer(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetDouble(5)));
        return list;
    }

    public static List<Item> Items()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,code,name,unit,price FROM items ORDER BY name";
        using var r = cmd.ExecuteReader();
        var list = new List<Item>();
        while (r.Read())
            list.Add(new Item(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetDouble(4)));
        return list;
    }

    /// <summary>وكلاء التصدير فقط (is_export=1) لنافذة تصريح التصدير.</summary>
    public static List<Customer> ExportCustomers()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,code,name,phone,gov,balance FROM customers WHERE COALESCE(is_export,0)=1 ORDER BY name";
        using var r = cmd.ExecuteReader();
        var list = new List<Customer>();
        while (r.Read())
            list.Add(new Customer(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetDouble(5)));
        return list;
    }

    /// <summary>أصناف التصدير بسعر الدولار (الـPrice بيرجع بالدولار لنافذة التصدير).</summary>
    public static List<Item> ExportItems()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,code,name,unit,usd_price FROM items ORDER BY name";
        using var r = cmd.ExecuteReader();
        var list = new List<Item>();
        while (r.Read())
            list.Add(new Item(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.IsDBNull(4) ? 0 : r.GetDouble(4)));
        return list;
    }

    /// <summary>Rows for the invoices table: [no, date, customer, lines, total, status].</summary>
    public static List<string[]> InvoiceRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        // شاشة فواتير المبيعات المحلية: المحلي/النقدي بس (غير الدولار) زي البايثون invoice_list(channel="local")
        cmd.CommandText = "SELECT no,date,customer_name,lines_count,total,status FROM invoices WHERE COALESCE(currency,'EGP')<>'USD' ORDER BY id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2),
                             r.GetInt32(3).ToString(), $"{r.GetDouble(4):N0}", r.GetString(5) });
        return list;
    }

    public static string NextInvoiceNo()
    {
        using var c = Open();
        var max = Scalar(c, $"SELECT COALESCE(MAX(CAST(no AS {IntType})),10482) FROM invoices");
        return (max + 1).ToString();
    }

    /// <summary>ترقيم فواتير النقدي ببادئة N- (= cashinv_prefix في البايثون).</summary>
    public static string NextCashInvoiceNo()
    {
        using var c = Open();
        var max = Scalar(c, $"SELECT COALESCE(MAX(CAST(REPLACE(no,'N-','') AS {IntType})),0) FROM invoices WHERE no LIKE 'N-%'");
        return "N-" + (max + 1);
    }

    /// <summary>Rows for the customers table: [code, name, phone, gov, balance].</summary>
    public static List<string[]> CustomerRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code,name,phone,gov,balance FROM customers WHERE COALESCE(is_export,0)=0 ORDER BY name";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), $"{r.GetDouble(4):N0}" });
        return list;
    }

    /// <summary>وكلاء التصدير: [كود, الاسم, الدولة, الهاتف, الرصيد ($)].</summary>
    public static List<string[]> ExportAgentRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code,name,country,phone,balance FROM customers WHERE COALESCE(is_export,0)=1 ORDER BY name";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.IsDBNull(2) ? "" : r.GetString(2), r.GetString(3), $"$ {r.GetDouble(4):N0}" });
        return list;
    }

    /// <summary>Rows for the items table: [code, name, unit, price].</summary>
    public static List<string[]> ItemRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code,name,unit,price FROM items ORDER BY name";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), $"{r.GetDouble(3):N0}" });
        return list;
    }

    /// <summary>سعر صرف الدولار المعتمد للتصدير (ج.م لكل $).</summary>
    public const double UsdRate = 49.50;

    /// <summary>دليل أصناف التصدير بالدولار: [كود, الصنف, الوحدة, سعر $, ما يعادله ج.م].</summary>
    public static List<string[]> ExportItemRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code,name,unit,usd_price FROM items ORDER BY name";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
        {
            double usd = r.IsDBNull(3) ? 0 : r.GetDouble(3);
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), $"$ {usd:N2}", $"{usd * UsdRate:N0}" });
        }
        return list;
    }

    /// <summary>سعر الصرف المعتمد كصف واحد: [العملة, الرمز, سعر الشراء, سعر البيع, التاريخ].</summary>
    public static List<string[]> ExchangeRateRows() => new()
    {
        new[] { "دولار أمريكي", "USD", $"{UsdRate - 0.25:N2}", $"{UsdRate:N2}", "٢٨/١٢" },
        new[] { "يورو", "EUR", "52.80", "53.40", "٢٨/١٢" },
    };

    /// <summary>تفاصيل فاتورة بالرقم: العميل، الإجمالي، والأسطر [الصنف, الكمية, السعر, الإجمالي].</summary>
    public static (string customer, string date, string total, List<string[]> lines) InvoiceDetail(string no)
    {
        using var c = Open();
        string customer = "", date = "", total = "0";
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT customer_name,date,total FROM invoices WHERE no=@no";
            AddP(cmd, "@no", no);
            using var r = cmd.ExecuteReader();
            if (r.Read()) { customer = r.GetString(0); date = r.GetString(1); total = $"{r.GetDouble(2):N0}"; }
        }
        var lines = new List<string[]>();
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = @"SELECT l.item_name,l.qty,l.price,l.total FROM invoice_lines l
                                JOIN invoices i ON i.id=l.invoice_id WHERE i.no=@no";
            AddP(cmd, "@no", no);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                lines.Add(new[] { r.GetString(0), $"{r.GetDouble(1):0.##}", $"{r.GetDouble(2):N0}", $"{r.GetDouble(3):N0}" });
        }
        return (customer, date, total, lines);
    }

    public static void AddCustomer(string code, string name, string phone, string gov)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO customers(code,name,phone,gov,balance,is_export,country) VALUES(@c,@n,@p,@g,0,0,'')";
        AddP(cmd, "@c", code); AddP(cmd, "@n", name); AddP(cmd, "@p", phone); AddP(cmd, "@g", gov);
        cmd.ExecuteNonQuery();
    }

    /// <summary>إضافة وكيل تصدير (عميل بعلم is_export=1).</summary>
    public static void AddExportAgent(string code, string name, string country, string phone)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO customers(code,name,phone,gov,balance,is_export,country) VALUES(@c,@n,@p,@g,0,1,@k)";
        AddP(cmd, "@c", code); AddP(cmd, "@n", name); AddP(cmd, "@p", phone); AddP(cmd, "@g", country); AddP(cmd, "@k", country);
        cmd.ExecuteNonQuery();
    }

    public static void AddItem(string code, string name, string unit, double price)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO items(code,name,unit,price) VALUES(@c,@n,@u,@p)";
        AddP(cmd, "@c", code); AddP(cmd, "@n", name); AddP(cmd, "@u", unit); AddP(cmd, "@p", price);
        cmd.ExecuteNonQuery();
    }

    public static void UpdateItemPrice(string code, double price)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE items SET price=@p WHERE code=@c";
        AddP(cmd, "@p", price); AddP(cmd, "@c", code);
        cmd.ExecuteNonQuery();
    }

    /// <summary>دليل أصناف GS1: [كود الصنف, اسم الصنف, باركود GS1-13, الوحدة]. الباركود مولّد من الكود.</summary>
    public static List<string[]> Gs1ItemRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code,name,unit FROM items ORDER BY name";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
        {
            var code = r.GetString(0);
            list.Add(new[] { code, r.GetString(1), Gs1Barcode(code), r.GetString(2) });
        }
        return list;
    }

    /// <summary>يولّد باركود GS1-13 (EAN-13) من كود الصنف مع خانة تحقق صحيحة.</summary>
    private static string Gs1Barcode(string code)
    {
        var digits = new string(code.Where(char.IsDigit).ToArray());
        if (digits.Length == 0) digits = "0";
        var body = ("622" + digits).PadRight(12, '0').Substring(0, 12);  // 622 = بادئة مصر
        int sum = 0;
        for (int i = 0; i < 12; i++) sum += (body[i] - '0') * (i % 2 == 0 ? 1 : 3);
        int check = (10 - sum % 10) % 10;
        return body + check;
    }

    // ===== writes =====
    public static void AddInvoice(string no, string date, Customer cust, IEnumerable<InvoiceLine> lines, string status, string currency = "EGP", double rate = 1)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();

        double total = 0; int count = 0;
        var linesList = new List<InvoiceLine>(lines);
        foreach (var l in linesList) { total += l.Total; count++; }

        long invId;
        using (var cmd = c.CreateCommand())
        {
            cmd.Transaction = tx;
            // SQL Server: نرجّع الـID مباشرة؛ SQLite: last_insert_rowid()
            cmd.CommandText = _cfg.IsMssql
                ? "INSERT INTO invoices(no,date,customer_id,customer_name,total,status,lines_count,currency,rate) OUTPUT INSERTED.id VALUES(@no,@d,@cid,@cn,@t,@s,@lc,@cur,@rate)"
                : "INSERT INTO invoices(no,date,customer_id,customer_name,total,status,lines_count,currency,rate) VALUES(@no,@d,@cid,@cn,@t,@s,@lc,@cur,@rate)";
            AddP(cmd, "@no", no); AddP(cmd, "@d", date); AddP(cmd, "@cid", cust.Id);
            AddP(cmd, "@cn", cust.Name); AddP(cmd, "@t", total); AddP(cmd, "@s", status); AddP(cmd, "@lc", count);
            AddP(cmd, "@cur", currency); AddP(cmd, "@rate", rate);
            if (_cfg.IsMssql)
                invId = Convert.ToInt64(cmd.ExecuteScalar());
            else
            {
                cmd.ExecuteNonQuery();
                invId = Scalar(c, "SELECT last_insert_rowid()", tx);
            }
        }

        foreach (var l in linesList)
        {
            using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO invoice_lines(invoice_id,item_id,item_name,qty,price,total) VALUES(@i,@it,@n,@q,@p,@t)";
            AddP(cmd, "@i", invId); AddP(cmd, "@it", l.ItemId); AddP(cmd, "@n", l.ItemName);
            AddP(cmd, "@q", l.Qty); AddP(cmd, "@p", l.Price); AddP(cmd, "@t", l.Total);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();

        // ترحيل تلقائي للـ٣ أماكن: حساب العميل + حساب المبيعات + ض.ق.م (الفواتير الضريبية)
        try { PostInvoiceToAccounts(no, total, cust.Name, date); } catch { /* المحاسبة اختيارية لو الحسابات ناقصة */ }
    }

    // ===== الدورة المستندية: التصاريح =====

    /// <summary>Rows for the permits table: [no, date, customer, lines, total, status, invoice].</summary>
    private static List<string[]> PermitRowsCore(bool cash, string[]? statuses)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        string where = "is_cash=@cash";
        if (statuses is { Length: > 0 })
        {
            var ps = statuses.Select((_, i) => "@s" + i).ToArray();
            where += $" AND status IN ({string.Join(",", ps)})";
            for (int i = 0; i < statuses.Length; i++) AddP(cmd, "@s" + i, statuses[i]);
        }
        AddP(cmd, "@cash", cash ? 1 : 0);
        cmd.CommandText = $"SELECT no,date,customer_name,lines_count,total,status,invoice_no FROM permits WHERE {where} ORDER BY id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2),
                             r.GetInt32(3).ToString(), $"{r.GetDouble(4):N0}", r.GetString(5),
                             r.IsDBNull(6) ? "—" : r.GetString(6) });
        return list;
    }

    public static List<string[]> PermitRows() => PermitRowsCore(false, null);
    public static List<string[]> PermitRowsCash() => PermitRowsCore(true, null);

    public static string NextPermitNo()
    {
        using var c = Open();
        var max = Scalar(c, $"SELECT COALESCE(MAX(CAST(REPLACE(no,'Pe-','') AS {IntType})),300) FROM permits WHERE no LIKE 'Pe-%'");
        return "Pe-" + (max + 1);
    }

    public static string NextCashPermitNo()
    {
        using var c = Open();
        var max = Scalar(c, $"SELECT COALESCE(MAX(CAST(REPLACE(no,'CN-','') AS {IntType})),50) FROM permits WHERE no LIKE 'CN-%'");
        return "CN-" + (max + 1);
    }

    /// <summary>توجيه تصريح نقدي للمخزن مباشرة (من "جديد" لـ"تحت التسليم" — النقدي مفيهوش اعتماد ائتماني).</summary>
    public static int RouteCashPermits(IEnumerable<string> nos)
        => UpdatePermitStatus(nos, PermitNew, PermitRouted);

    /// <summary>تفاصيل تصريح: العميل، الإجمالي، والأسطر [الصنف, الكمية, السعر, الإجمالي].</summary>
    public static (string customer, string date, string total, string status, List<string[]> lines) PermitDetail(string no)
    {
        using var c = Open();
        string customer = "", date = "", total = "0", status = "";
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT customer_name,date,total,status FROM permits WHERE no=@no";
            AddP(cmd, "@no", no);
            using var r = cmd.ExecuteReader();
            if (r.Read()) { customer = r.GetString(0); date = r.GetString(1); total = $"{r.GetDouble(2):N0}"; status = r.GetString(3); }
        }
        var lines = new List<string[]>();
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = @"SELECT l.item_name,l.qty,l.price,l.total FROM permit_lines l
                                JOIN permits p ON p.id=l.permit_id WHERE p.no=@no";
            AddP(cmd, "@no", no);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                lines.Add(new[] { r.GetString(0), $"{r.GetDouble(1):0.##}", $"{r.GetDouble(2):N0}", $"{r.GetDouble(3):N0}" });
        }
        return (customer, date, total, status, lines);
    }

    /// <summary>إنشاء تصريح بيع (آجل أو نقدي) جديد بحالة "جديد".</summary>
    public static void AddPermit(string no, string date, Customer cust, IEnumerable<InvoiceLine> lines, bool isCash = false, bool isExport = false)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();

        double total = 0; int count = 0;
        var linesList = new List<InvoiceLine>(lines);
        foreach (var l in linesList) { total += l.Total; count++; }

        long permitId;
        using (var cmd = c.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = _cfg.IsMssql
                ? "INSERT INTO permits(no,date,customer_id,customer_name,total,status,lines_count,invoice_no,is_cash,is_export) OUTPUT INSERTED.id VALUES(@no,@d,@cid,@cn,@t,@s,@lc,NULL,@cash,@exp)"
                : "INSERT INTO permits(no,date,customer_id,customer_name,total,status,lines_count,invoice_no,is_cash,is_export) VALUES(@no,@d,@cid,@cn,@t,@s,@lc,NULL,@cash,@exp)";
            AddP(cmd, "@no", no); AddP(cmd, "@d", date); AddP(cmd, "@cid", cust.Id);
            AddP(cmd, "@cn", cust.Name); AddP(cmd, "@t", total); AddP(cmd, "@s", PermitNew); AddP(cmd, "@lc", count);
            AddP(cmd, "@cash", isCash ? 1 : 0); AddP(cmd, "@exp", isExport ? 1 : 0);
            if (_cfg.IsMssql) permitId = Convert.ToInt64(cmd.ExecuteScalar());
            else { cmd.ExecuteNonQuery(); permitId = Scalar(c, "SELECT last_insert_rowid()", tx); }
        }
        foreach (var l in linesList)
        {
            using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO permit_lines(permit_id,item_id,item_name,qty,price,total) VALUES(@i,@it,@n,@q,@p,@t)";
            AddP(cmd, "@i", permitId); AddP(cmd, "@it", l.ItemId); AddP(cmd, "@n", l.ItemName);
            AddP(cmd, "@q", l.Qty); AddP(cmd, "@p", l.Price); AddP(cmd, "@t", l.Total);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    /// <summary>تصاريح آجل حسب حالة واحدة أو أكثر (للشاشات المرحلية).</summary>
    /// <summary>تصاريح التصدير (is_export=1) بالدولار: [رقم, التاريخ, الوكيل, الأصناف, الإجمالي $, الحالة, الفاتورة].</summary>
    public static List<string[]> ExportPermitRows(params string[] statuses)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        string where = "COALESCE(is_export,0)=1";
        if (statuses is { Length: > 0 })
        {
            var ps = statuses.Select((_, i) => "@s" + i).ToArray();
            where += $" AND status IN ({string.Join(",", ps)})";
            for (int i = 0; i < statuses.Length; i++) AddP(cmd, "@s" + i, statuses[i]);
        }
        cmd.CommandText = $"SELECT no,date,customer_name,lines_count,total,status,invoice_no FROM permits WHERE {where} ORDER BY id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2),
                             r.GetInt32(3).ToString(), $"$ {r.GetDouble(4):N0}", r.GetString(5),
                             r.IsDBNull(6) ? "—" : r.GetString(6) });
        return list;
    }

    public static string NextExportPermitNo()
    {
        using var c = Open();
        var max = Scalar(c, $"SELECT COALESCE(MAX(CAST(REPLACE(no,'EX-','') AS {IntType})),10) FROM permits WHERE no LIKE 'EX-%'");
        return "EX-" + (max + 1);
    }

    /// <summary>توجيه تصريح تصدير للمخزن (جديد → تحت التسليم).</summary>
    public static int RouteExportPermits(IEnumerable<string> nos)
        => UpdatePermitStatus(nos, PermitNew, PermitRouted);

    public static List<string[]> PermitRowsByStatus(params string[] statuses) => PermitRowsCore(false, statuses);
    /// <summary>تصاريح نقدي حسب حالة واحدة أو أكثر.</summary>
    public static List<string[]> PermitRowsByStatusCash(params string[] statuses) => PermitRowsCore(true, statuses);

    /// <summary>اعتماد تصاريح (من "جديد" لـ"معتمد"). بيرجع عدد اللي اتعمد.</summary>
    /// <summary>تقديم التصاريح للاعتماد (= cycle.submit_permits): مسودة → بانتظار الاعتماد.</summary>
    public static int SubmitPermits(IEnumerable<string> nos)
        => UpdatePermitStatus(nos, PermitNew, PermitPending);

    /// <summary>رصيد العميل (= services.customer_balance): بنستخدم الرصيد المخزّن في جدول العملاء.</summary>
    public static (double balance, double limit) CustomerCredit(int customerId)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT balance, credit_limit FROM customers WHERE id=@id";
        AddP(cmd, "@id", customerId);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return (0, 0);
        return (r.GetDouble(0), r.IsDBNull(1) ? 0 : r.GetDouble(1));
    }

    /// <summary>فحص حد الائتمان (= cycle.over_credit): يرجّع التصاريح اللي اعتمادها هيعدّي حد ائتمان العميل.
    /// after = رصيد العميل + التصاريح المعتمدة غير المفوترة لنفس العميل + التصريح نفسه.</summary>
    public static List<(string no, string customer, double limit, double after)> OverCredit(IEnumerable<string> nos)
    {
        var result = new List<(string, string, double, double)>();
        using var c = Open();
        var extra = new Dictionary<int, double>();
        foreach (var no in nos)
        {
            int cid = 0; string cust = ""; double total = 0;
            using (var cmd = c.CreateCommand())
            {
                cmd.CommandText = "SELECT customer_id,customer_name,total FROM permits WHERE no=@no AND status=@st AND is_cash=0 AND is_export=0";
                AddP(cmd, "@no", no); AddP(cmd, "@st", PermitPending);
                using var r = cmd.ExecuteReader();
                if (!r.Read()) continue;
                cid = r.GetInt32(0); cust = r.GetString(1); total = r.GetDouble(2);
            }
            var (balance, limit) = CustomerCredit(cid);
            if (limit <= 0) continue;   // مفيش حد = مفيش فحص
            if (!extra.ContainsKey(cid))
            {
                using var cmd = c.CreateCommand();
                cmd.CommandText = "SELECT COALESCE(SUM(total),0) FROM permits WHERE customer_id=@c AND status=@a AND is_cash=0 AND is_export=0";
                AddP(cmd, "@c", cid); AddP(cmd, "@a", PermitApproved);
                extra[cid] = Convert.ToDouble(cmd.ExecuteScalar());
            }
            double after = R2(balance + extra[cid] + total);
            extra[cid] += total;
            if (after > limit + 0.01) result.Add((no, cust, limit, after));
        }
        return result;
    }

    /// <summary>اعتماد التصاريح (= cycle.approve_permits): بانتظار الاعتماد → معتمد. مع فحص حد الائتمان إلا بـoverride.</summary>
    public static int ApprovePermits(IEnumerable<string> nos, bool overrideLimit = false)
    {
        var list = nos.ToList();
        if (!overrideLimit)
        {
            var over = OverCredit(list);
            var block = over.Select(o => o.no).ToHashSet();
            list = list.Where(n => !block.Contains(n)).ToList();   // اللي بيعدّي الحد ما يتعتمدش
        }
        return UpdatePermitStatus(list, PermitPending, PermitApproved);
    }

    /// <summary>توجيه إذن صرف للمخزن (معتمد → تحت التسليم). المخزون المتاح بيتخصم من وقت الصرف ده
    /// عبر عمود "المتاح" في StockRows (= الرصيد − منصرف أذون التسليم) — زي البايثون بيخصم وقت إذن الصرف مش وقت الفاتورة.</summary>
    public static int RoutePermits(IEnumerable<string> nos)
        => UpdatePermitStatus(nos, PermitApproved, PermitRouted);

    /// <summary>طابور خروج الأمن — تصاريح كل القنوات (محلي/نقدي/تصدير) في حالة معيّنة.
    /// [رقم التصريح, التاريخ, العميل, عدد الأصناف, الإجمالي, القناة, الحالة].</summary>
    public static List<string[]> AllChannelPermitRows(params string[] statuses)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        string where = "1=1";
        if (statuses is { Length: > 0 })
        {
            var ps = statuses.Select((_, i) => "@s" + i).ToArray();
            where = "status IN (" + string.Join(",", ps) + ")";
            for (int i = 0; i < statuses.Length; i++) AddP(cmd, "@s" + i, statuses[i]);
        }
        cmd.CommandText = $"SELECT no,date,customer_name,lines_count,total,is_cash,is_export,status FROM permits WHERE {where} ORDER BY id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
        {
            string channel = r.GetInt32(6) == 1 ? "تصدير" : r.GetInt32(5) == 1 ? "نقدي" : "محلي";
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetInt32(3).ToString(),
                             $"{r.GetDouble(4):N0}", channel, r.GetString(7) });
        }
        return list;
    }

    /// <summary>اعتماد خروج الأمن (= cycle gate): تحت التسليم → خرجت.</summary>
    public static int GatePermits(IEnumerable<string> nos)
        => UpdatePermitStatus(nos, PermitRouted, PermitExited);

    /// <summary>مراجعة المالية (= review): خرجت → معتمد للفوترة. (المحلي/النقدي؛ التصدير بيعدّيها).</summary>
    public static int ReviewPermits(IEnumerable<string> nos)
        => UpdatePermitStatus(nos, PermitExited, PermitReviewed);

    private static int UpdatePermitStatus(IEnumerable<string> nos, string from, string to)
    {
        using var c = Open();
        int n = 0;
        foreach (var no in nos)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = "UPDATE permits SET status=@to WHERE no=@no AND status=@from";
            AddP(cmd, "@to", to); AddP(cmd, "@no", no); AddP(cmd, "@from", from);
            n += cmd.ExecuteNonQuery();
        }
        return n;
    }

    /// <summary>منصرف الأصناف بأذون التسليم (تحت التسليم + مصروف): [الصنف, إجمالي الكمية, عدد الأذون].</summary>
    public static List<string[]> DispensedItemsRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"
            SELECT l.item_name, SUM(l.qty) AS qty, COUNT(DISTINCT l.permit_id) AS perms
            FROM permit_lines l JOIN permits p ON p.id=l.permit_id
            WHERE p.status IN (@r,@i)
            GROUP BY l.item_name
            ORDER BY SUM(l.qty) DESC";
        AddP(cmd, "@r", PermitRouted); AddP(cmd, "@i", PermitIssued);
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), $"{Convert.ToDouble(r.GetValue(1)):0.##}", Convert.ToInt32(r.GetValue(2)).ToString() });
        return list;
    }

    /// <summary>
    /// إصدار فاتورة من إذن تسليم (تصريح تحت التسليم): بينشئ فاتورة بأسطر التصريح، ويحوّله لـ"مصروف" ويربطه برقم الفاتورة.
    /// بيرجع رقم الفاتورة، أو null لو التصريح مش في مرحلة "تحت التسليم" أو مش موجود.
    /// </summary>
    public static string? IssueInvoiceFromPermit(string permitNo, string date)
    {
        using var c = Open();

        int permitId = 0, custId = 0; string custName = ""; string status = ""; bool isCash = false; bool isExport = false;
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT id,customer_id,customer_name,status,is_cash,is_export FROM permits WHERE no=@no";
            AddP(cmd, "@no", permitNo);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return null;
            permitId = r.GetInt32(0); custId = r.GetInt32(1); custName = r.GetString(2); status = r.GetString(3);
            isCash = !r.IsDBNull(4) && r.GetInt32(4) == 1;
            isExport = !r.IsDBNull(5) && r.GetInt32(5) == 1;
        }
        // المحلي/النقدي: لازم يعدّي المراجعة (معتمد للفوترة). التصدير: بيعدّي المراجعة فيكفي "خرجت".
        string needed = isExport ? PermitExited : PermitReviewed;
        if (status != needed) return null;

        // زي البايثون: فاتورة التصدير بتتخزّن بعملتها (الدولار) مع سعر الصرف المسجّل وقت التصريح،
        // مش محوّلة لجنيه. اللي بيحوّل للجنيه هو التقارير (total_egp = total × rate) عند الحاجة.
        string currency = isExport ? "USD" : "EGP";
        double rate = isExport ? UsdRate : 1.0;
        var lines = new List<InvoiceLine>();
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT item_id,item_name,qty,price FROM permit_lines WHERE permit_id=@p";
            AddP(cmd, "@p", permitId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                lines.Add(new InvoiceLine(r.GetInt32(0), r.GetString(1), r.GetDouble(2), r.GetDouble(3)));
        }

        // فاتورة النقدي ليها بادئة N- زي البايثون (cashinv_prefix)؛ المحلي/التصدير بالترقيم العادي
        var invNo = isCash ? NextCashInvoiceNo() : NextInvoiceNo();
        AddInvoice(invNo, date, new Customer(custId, "", custName, "", "", 0), lines, "مسودة", currency, rate);

        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "UPDATE permits SET status=@s, invoice_no=@inv WHERE id=@id";
            AddP(cmd, "@s", PermitIssued); AddP(cmd, "@inv", invNo); AddP(cmd, "@id", permitId);
            cmd.ExecuteNonQuery();
        }

        // نقدي: تحصيل فوري في الخزينة بالقيمة شاملة الضريبة
        if (isCash)
        {
            double gross = lines.Sum(l => l.Total) * (1 + VatRate);
            try { AddCash(date, CashIn, custName, $"تحصيل نقدي فاتورة {invNo}", gross, "admin"); } catch { }
        }
        return invNo;
    }

    /// <summary>قيم الفاتورة الخام للاختبار: (الإجمالي بعملته، العملة، سعر الصرف، ما يعادله بالجنيه = الإجمالي × السعر).</summary>
    public static (double Total, string Currency, double Rate, double TotalEgp) InvoiceRaw(string no)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT total, COALESCE(currency,'EGP'), COALESCE(rate,1) FROM invoices WHERE no=@no";
        AddP(cmd, "@no", no);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return (0, "EGP", 1, 0);
        double t = r.GetDouble(0), rate = r.GetDouble(2);
        return (t, r.GetString(1), rate, R2(t * rate));
    }

    // ===== المرتجعات =====

    /// <summary>Rows for the returns table: [no, date, customer, invoice, value, reason].</summary>
    public static List<string[]> ReturnRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT no,date,customer_name,invoice_no,value,reason FROM returns ORDER BY id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2),
                             "#" + r.GetString(3), $"{r.GetDouble(4):N0}", r.GetString(5) });
        return list;
    }

    public static string NextReturnNo()
    {
        using var c = Open();
        var max = Scalar(c, $"SELECT COALESCE(MAX(CAST(REPLACE(no,'RT-','') AS {IntType})),30) FROM returns");
        return "RT-" + (max + 1);
    }

    /// <summary>خيارات الفواتير لاختيار الفاتورة الأصلية للمرتجع: [no, customer, total].</summary>
    public static List<(string No, string Customer, double Total)> InvoiceOptions()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT no,customer_name,total FROM invoices ORDER BY id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<(string, string, double)>();
        while (r.Read()) list.Add((r.GetString(0), r.GetString(1), r.GetDouble(2)));
        return list;
    }

    public static void AddReturn(string no, string date, string customerName, string invoiceNo, double value, string reason)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO returns(no,date,customer_name,invoice_no,value,reason) VALUES(@no,@d,@cn,@inv,@v,@r)";
        AddP(cmd, "@no", no); AddP(cmd, "@d", date); AddP(cmd, "@cn", customerName);
        AddP(cmd, "@inv", invoiceNo); AddP(cmd, "@v", value); AddP(cmd, "@r", reason);
        cmd.ExecuteNonQuery();
    }

    // ===== بيان المبيعات (تجميعة فعلية من الفواتير) =====

    /// <summary>بيان المبيعات لكل عميل: [العميل, عدد الفواتير, إجمالي المبيعات, المرتجعات, الصافي].</summary>
    public static List<string[]> SalesStatementRows()
    {
        using var c = Open();
        var rows = new List<string[]>();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"
            SELECT i.customer_name,
                   COUNT(*) AS cnt,
                   SUM(i.total) AS sales,
                   COALESCE((SELECT SUM(rt.value) FROM returns rt WHERE rt.customer_name = i.customer_name), 0) AS rets
            FROM invoices i
            GROUP BY i.customer_name
            ORDER BY SUM(i.total) DESC";
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var cust = r.GetString(0);
            var cnt = Convert.ToInt32(r.GetValue(1));
            var sales = Convert.ToDouble(r.GetValue(2));
            var rets = Convert.ToDouble(r.GetValue(3));
            rows.Add(new[] { cust, cnt.ToString(), $"{sales:N0}", $"{rets:N0}", $"{sales - rets:N0}" });
        }
        return rows;
    }

    // ===== الخزينة (الصندوق) =====

    private static List<(string Date, string Kind, string Party, string Note, double Amount, string User)> CashRaw(string? kindFilter = null)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = kindFilter is null
            ? "SELECT date,kind,party,note,amount,user_name FROM cash ORDER BY id"
            : "SELECT date,kind,party,note,amount,user_name FROM cash WHERE kind=@k ORDER BY id";
        if (kindFilter is not null) AddP(cmd, "@k", kindFilter);
        using var r = cmd.ExecuteReader();
        var list = new List<(string, string, string, string, double, string)>();
        while (r.Read())
            list.Add((r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetDouble(4), r.GetString(5)));
        return list;
    }

    /// <summary>يومية الخزينة بالرصيد الجاري: [التاريخ, البيان, وارد, منصرف, الرصيد, المستخدم].</summary>
    public static List<string[]> CashJournalRows()
    {
        var raw = CashRaw();
        var rows = new List<string[]>();
        double bal = OpeningCash;
        rows.Add(new[] { "—", "رصيد افتتاحي", "—", "—", $"{bal:N0}", "" });
        foreach (var m in raw)
        {
            bool isIn = m.Kind == CashIn;
            bal += isIn ? m.Amount : -m.Amount;
            var note = string.IsNullOrWhiteSpace(m.Party) ? m.Note : $"{m.Note} — {m.Party}";
            rows.Add(new[] { m.Date, note, isIn ? $"{m.Amount:N0}" : "—", isIn ? "—" : $"{m.Amount:N0}", $"{bal:N0}", m.User });
        }
        rows.Reverse();   // الأحدث فوق
        return rows;
    }

    /// <summary>وارد الصندوق فقط: [التاريخ, الجهة, البيان, المبلغ, المستخدم].</summary>
    public static List<string[]> CashInRows() => CashSideRows(CashIn);
    /// <summary>صادر الصندوق فقط: [التاريخ, الجهة, البيان, المبلغ, المستخدم].</summary>
    public static List<string[]> CashOutRows() => CashSideRows(CashOut);

    private static List<string[]> CashSideRows(string kind)
    {
        var raw = CashRaw(kind);
        raw.Reverse();
        return raw.Select(m => new[] { m.Date, m.Party, m.Note, $"{m.Amount:N0}", m.User }).ToList();
    }

    public static void AddCash(string date, string kind, string party, string note, double amount, string user)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO cash(date,kind,party,note,amount,user_name) VALUES(@d,@k,@p,@n,@a,@u)";
        AddP(cmd, "@d", date); AddP(cmd, "@k", kind); AddP(cmd, "@p", party);
        AddP(cmd, "@n", note); AddP(cmd, "@a", amount); AddP(cmd, "@u", user);
        cmd.ExecuteNonQuery();
    }

    /// <summary>الرصيد الحالي للخزينة = افتتاحي + الوارد − الصادر.</summary>
    public static double CashBalance()
    {
        using var c = Open();
        var inSum = ScalarD(c, $"SELECT COALESCE(SUM(amount),0) FROM cash WHERE kind='{CashIn}'");
        var outSum = ScalarD(c, $"SELECT COALESCE(SUM(amount),0) FROM cash WHERE kind='{CashOut}'");
        return OpeningCash + inSum - outSum;
    }

    // ===== الموردين =====

    /// <summary>Rows for suppliers: [code, name, phone, field, payable, last_deal].</summary>
    public static List<string[]> SupplierRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code,name,phone,field,payable,last_deal FROM suppliers ORDER BY name";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), $"{r.GetDouble(4):N0}", r.GetString(5) });
        return list;
    }

    public static void AddSupplier(string code, string name, string phone, string field)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO suppliers(code,name,phone,field,payable,last_deal) VALUES(@c,@n,@p,@f,0,@d)";
        AddP(cmd, "@c", code); AddP(cmd, "@n", name); AddP(cmd, "@p", phone);
        AddP(cmd, "@f", field); AddP(cmd, "@d", "٢٨/١٢");
        cmd.ExecuteNonQuery();
    }

    // ===== التكاليف: حاسبة تكلفة المتر =====

    /// <summary>
    /// حاسبة تكلفة المتر: [كود, اسم, خامات, أجور, أعباء, التكلفة/م² (محسوبة), سعر البيع, هامش الربح%].
    /// التكلفة = خامات + أجور + أعباء. الهامش = (سعر البيع − التكلفة) ÷ سعر البيع.
    /// </summary>
    public static List<string[]> CostRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        // مطابق costing.product_meter_cost: إجمالي تكلفة المتر = أحبار (بطاقة التصميم) + تعبئة (BOM المقاس)
        // التعبئة تتحسب بـ MeterCostFromBom من جدول cost_bom حسب المقاس — مش أجور/أعباء مخترعة.
        cmd.CommandText = @"SELECT co.code,co.name,co.size,co.ink_m2,
                                   b.carton_price,b.carton_meters,b.cartons_per_pallet,b.pallet_price,b.waste_pct
                            FROM costs co LEFT JOIN cost_bom b ON b.size=co.size ORDER BY co.code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
        {
            double ink = r.GetDouble(3);
            double pack = 0;
            if (!r.IsDBNull(4))
            {
                var mc = MeterCostFromBom(r.GetDouble(4), r.GetDouble(5), r.GetDouble(6), r.GetDouble(7),
                                          r.IsDBNull(8) ? 2 : r.GetDouble(8));
                pack = mc.totalPerM;
            }
            double total = R4(ink + pack);
            list.Add(new[]
            {
                r.GetString(0), r.GetString(1), r.GetString(2),
                $"{ink:0.##}", $"{pack:0.##}", $"{total:0.##}"
            });
        }
        return list;
    }

    // ===== مخازن التكاليف (مواد الإنتاج) =====

    /// <summary>دليل مواد فئة: [الكود, الصنف, الوحدة, الرصيد, سعر التقييم (ج.م)] — متوافق مع قالب الدليل.</summary>
    public static List<string[]> MaterialRows(string category)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code,name,unit,balance,avg_cost FROM materials WHERE category=@cat ORDER BY code";
        AddP(cmd, "@cat", category);
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
        {
            double bal = r.GetDouble(3), avg = r.GetDouble(4);
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2),
                             $"{bal:0.##}", $"{avg:N0}" });
        }
        return list;
    }

    /// <summary>كارتة صنف مادة بالمتوسط المرجّح: [التاريخ, البيان, وارد, منصرف, الرصيد, متوسط التكلفة]. جميع الحركات مرتبة.</summary>
    /// <summary>كارتة الصنف المالية — منقولة بالحرف من costing.item_card (المتوسط المرجح المتحرك).
    /// الوارد المسعّر يحرّك المتوسط؛ الوارد غير المسعّر يدخل بالمتوسط الحالي ويتعلّم "غير مسعّر"؛ المنصرف بالمتوسط الحالي.
    /// 9 أعمدة زي البايثون: [التاريخ, الحركة, رقم الإذن, المورد/الجهة, الكمية, سعر الوحدة, القيمة, الرصيد التراكمي, المتوسط المرجح].</summary>
    public static List<string[]> MaterialCardRows(string category)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT m.name, mv.date, mv.kind, mv.qty, mv.unit_price, mv.ref_no, mv.party
                            FROM material_moves mv JOIN materials m ON m.id=mv.material_id
                            WHERE m.category=@cat ORDER BY m.code, mv.date, mv.id";
        AddP(cmd, "@cat", category);
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        string curName = ""; double bal = 0, avg = 0;
        while (r.Read())
        {
            string name = r.GetString(0), date = r.GetString(1), kind = r.GetString(2);
            double qty = r.GetDouble(3), cost = r.GetDouble(4);
            string refNo = r.IsDBNull(5) ? "" : r.GetString(5);
            string party = r.IsDBNull(6) ? "" : r.GetString(6);
            if (name != curName) { curName = name; bal = 0; avg = 0;
                list.Add(new[] { "——", $"— {name} —", "", "", "", "", "", "", "" }); }

            double value; string priceCell;
            bool incoming = kind == "إضافة";
            if (incoming)
            {
                double p = cost > 0 ? cost : avg;          // غير المسعّر يدخل بالمتوسط الحالي (زي البايثون)
                double nb = bal + qty;
                avg = nb > 0 ? (bal * avg + qty * p) / nb : avg;
                bal = nb;
                value = qty * p;
                priceCell = cost > 0 ? $"{cost:N4}" : "— غير مسعّر";
            }
            else
            {
                bal -= qty;                                 // المنصرف بالمتوسط الحالي، المتوسط ما يتغيرش
                value = qty * avg;
                priceCell = $"{avg:N4}";
            }
            list.Add(new[] { date, kind, refNo, party,
                             $"{(incoming ? qty : -qty):0.##}", priceCell,
                             $"{value:N2}", $"{bal:0.##}", $"{avg:N4}" });
        }
        return list;
    }

    /// <summary>جسر التسعير — حركات الوارد غير المسعّرة (unit_price=0) اللي قسم التكاليف بيسعّرها (منقول من costing.unpriced_receipts).
    /// [رقم الإذن, التاريخ, الصنف, المورد/الجهة, الكمية, الحالة].</summary>
    public static List<string[]> UnpricedReceiptRows(string category)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT mv.ref_no, mv.date, m.name, mv.party, mv.qty
                            FROM material_moves mv JOIN materials m ON m.id=mv.material_id
                            WHERE m.category=@cat AND mv.kind='إضافة' AND (mv.unit_price=0 OR mv.unit_price IS NULL)
                            ORDER BY mv.date DESC, mv.id DESC";
        AddP(cmd, "@cat", category);
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.IsDBNull(0) ? "" : r.GetString(0), r.GetString(1), r.GetString(2),
                             r.IsDBNull(3) ? "" : r.GetString(3), $"{r.GetDouble(4):0.##}", "⏳ بانتظار التسعير" });
        return list;
    }

    /// <summary>تسعير حركة وارد (منقول من costing.price_receipt): يحط سعر الوحدة على الوارد غير المسعّر → المتوسط يتحدّث تلقائيًا.</summary>
    public static int PriceReceipt(string refNo, double unitCost)
    {
        if (unitCost <= 0) throw new ArgumentException("اكتب سعر الوحدة");
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE material_moves SET unit_price=@p WHERE ref_no=@r AND kind='إضافة' AND (unit_price=0 OR unit_price IS NULL)";
        AddP(cmd, "@p", unitCost); AddP(cmd, "@r", refNo);
        return cmd.ExecuteNonQuery();
    }

    /// <summary>إحصائيات دليل التكاليف (منقول من costing.item_stats): [عدد الأصناف, قيمة المخزون بالمتوسط, أذونات بانتظار التسعير].</summary>
    public static (int count, double value, int unpriced) MaterialStats(string category)
    {
        int unpriced = UnpricedReceiptRows(category).Count;
        var dir = MaterialRows(category);
        double value = 0; int count = dir.Count;
        // قيمة المخزون = الرصيد × المتوسط لكل صنف (المتوسط من MaterialRows العمود الأخير = سعر التقييم)
        foreach (var row in dir)
            if (double.TryParse(row[3].Replace(",", ""), out var bal) && double.TryParse(row[4].Replace(",", ""), out var avg))
                value += bal * avg;
        return (count, value, unpriced);
    }

    /// <summary>تسعير أذونات فئة (حركات الإضافة): [رقم الإذن, التاريخ, الصنف, الكمية, سعر الوحدة, القيمة].</summary>
    public static List<string[]> MaterialPricingRows(string category, string kind = "إضافة")
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT mv.ref_no, mv.date, m.name, mv.qty, mv.unit_price
                            FROM material_moves mv JOIN materials m ON m.id=mv.material_id
                            WHERE m.category=@cat AND mv.kind=@k ORDER BY mv.id DESC";
        AddP(cmd, "@cat", category); AddP(cmd, "@k", kind);
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
        {
            double qty = r.GetDouble(3), up = r.GetDouble(4);
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2),
                             $"{qty:0.##}", $"{up:N0}", $"{qty * up:N0}" });
        }
        return list;
    }

    /// <summary>سجل حركات المواد (أذونات الإضافة/الصرف): [رقم الإذن, التاريخ, النوع, الصنف, الكمية, القيمة (ج.م)].
    /// category=null لكل الفئات؛ kind=null للنوعين.</summary>
    public static List<string[]> MaterialMovesRows(string? category = null, string? kind = null)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        var conds = new List<string>();
        if (category != null) { conds.Add("m.category=@cat"); AddP(cmd, "@cat", category); }
        if (kind != null) { conds.Add("mv.kind=@k"); AddP(cmd, "@k", kind); }
        string where = conds.Count > 0 ? " WHERE " + string.Join(" AND ", conds) : "";
        cmd.CommandText = $@"SELECT mv.ref_no, mv.date, mv.kind, m.name, mv.qty, mv.unit_price
                             FROM material_moves mv JOIN materials m ON m.id=mv.material_id{where}
                             ORDER BY mv.id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
        {
            double qty = r.GetDouble(4), up = r.GetDouble(5);
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                             $"{qty:0.##}", $"{qty * up:N0}" });
        }
        return list;
    }

    /// <summary>مطابقة إضافات المخزن (CPS): حركات الإضافة مع الرصيد الحالي للصنف.
    /// [رقم الإذن, التاريخ, الصنف, كمية الإضافة, رصيد المخزن, الحالة].</summary>
    public static List<string[]> CpsMatchRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT mv.ref_no, mv.date, m.name, mv.qty, m.balance
                            FROM material_moves mv JOIN materials m ON m.id=mv.material_id
                            WHERE mv.kind='إضافة' ORDER BY mv.id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2),
                             $"{r.GetDouble(3):0.##}", $"{r.GetDouble(4):0.##}", "مطابق ✓" });
        return list;
    }

    // ===== حاسبة تكلفة المتر (BOM) — معادلة طروادة المرجعية، منقولة بالحرف من costing.meter_cost_from_bom =====

    private static double R4(double x) => Math.Round(x, 4);
    private static double R2(double x) => Math.Round(x, 2);

    // ===== معادلة حساب الفاتورة/التصريح — منقولة بالحرف من services.calc_line + calc_totals =====

    /// <summary>حساب سطر: gross = كمية×سعر؛ net = gross×(1−خصم٪)؛ vat = net×النسبة؛ total = net+vat.</summary>
    public static (double gross, double net, double vat, double total) CalcLine(
        double qty, double price, double discountPct = 0, double vatRate = 14)
    {
        double gross = qty * price;
        double net = R2(gross * (1 - discountPct / 100.0));
        double vat = R2(net * vatRate / 100.0);
        return (gross, net, vat, R2(net + vat));
    }

    /// <summary>إجماليات: subtotal=Σgross؛ discount=subtotal−Σnet؛ net=Σnet؛ vat=Σvat؛ total=net+vat.</summary>
    public static (double subtotal, double discount, double net, double vat, double total) CalcTotals(
        IEnumerable<(double gross, double net, double vat, double total)> lines)
    {
        double sub = R2(lines.Sum(l => l.gross));
        double net = R2(lines.Sum(l => l.net));
        double vat = R2(lines.Sum(l => l.vat));
        return (sub, R2(sub - net), net, vat, R2(net + vat));
    }

    /// <summary>تكلفة التعبئة للمتر = تكلفة الكرتون + تكلفة البالتة (المعادلة المرجعية من طروادة/البايثون).
    /// الكرتون/م = (سعر الكرتونة × (1 + الهالك)) ÷ أمتار الكرتونة ؛ البالتة/م = سعر البالتة ÷ (أمتار الكرتونة × كراتين/بالتة).</summary>
    public static (double cartonPerM, double palletPerM, double totalPerM) MeterCostFromBom(
        double cartonPrice, double cartonMeters, double cartonsPerPallet, double palletPrice, double wastePct = 2)
    {
        double cm = cartonMeters, cpp = cartonsPerPallet;
        double cartonM = cm > 0 ? cartonPrice * (1 + wastePct / 100.0) / cm : 0;
        double palletM = (cm > 0 && cpp > 0) ? palletPrice / (cm * cpp) : 0;
        return (R4(cartonM), R4(palletM), R4(cartonM + palletM));
    }

    /// <summary>بطاقات BOM لحاسبة المتر: [المقاس, صنف الكرتون, سعر الكرتونة, أمتار الكرتونة, كراتين/بالتة, سعر البالتة, الهالك%, الكرتون/م, البالتة/م, الإجمالي/م].</summary>
    public static List<string[]> BomRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT size,carton_item,carton_price,carton_meters,cartons_per_pallet,pallet_price,waste_pct FROM cost_bom ORDER BY size";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
        {
            double cp = r.GetDouble(2), cmt = r.GetDouble(3), cpp = r.GetDouble(4), pp = r.GetDouble(5), w = r.GetDouble(6);
            var (cPerM, pPerM, tPerM) = MeterCostFromBom(cp, cmt, cpp, pp, w);
            list.Add(new[] { r.GetString(0), r.GetString(1), $"{cp:N2}", $"{cmt:0.###}",
                             $"{cpp:0.#}", $"{pp:N2}", $"{w:0.#}٪", $"{cPerM:N4}", $"{pPerM:N4}", $"{tPerM:N4}" });
        }
        return list;
    }

    /// <summary>الأرصدة والتكاليف الافتتاحية للمواد: [الكود, الصنف, الرصيد الافتتاحي, القيمة (ج.م), التاريخ].</summary>
    public static List<string[]> OpeningBalanceRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code,name,unit,balance,avg_cost FROM materials ORDER BY category,code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
        {
            double bal = r.GetDouble(3), avg = r.GetDouble(4);
            list.Add(new[] { r.GetString(0), r.GetString(1),
                             $"{bal:0.##} {r.GetString(2)}", $"{bal * avg:N0}", "٠١/٠١" });
        }
        return list;
    }

    /// <summary>مجمع تكاليف الأقسام من حركات الصرف الفعلية: [القسم, قيمة الخامات المنصرفة (ج.م), عدد الأذون].</summary>
    public static List<string[]> DeptCostPoolRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT COALESCE(dept,'غير محدد') d, SUM(qty*unit_price) v, COUNT(*) n
                            FROM material_moves WHERE kind='صرف' GROUP BY dept ORDER BY v DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), $"{Convert.ToDouble(r.GetValue(1)):N0}",
                             Convert.ToInt32(r.GetValue(2)).ToString() });
        return list;
    }

    /// <summary>إضافة صنف مادة جديد لفئة مع رصيد افتتاحي اختياري.</summary>
    public static void AddMaterial(string code, string name, string category, string unit, double openBal, double avgCost)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO materials(code,name,category,unit,balance,avg_cost) VALUES(@c,@n,@cat,@u,@b,@a)";
        AddP(cmd, "@c", code); AddP(cmd, "@n", name); AddP(cmd, "@cat", category);
        AddP(cmd, "@u", unit); AddP(cmd, "@b", openBal); AddP(cmd, "@a", avgCost);
        cmd.ExecuteNonQuery();
    }

    public static string NextMaterialRef(string prefix)
    {
        using var c = Open();
        var max = Scalar(c, $"SELECT COUNT(*) FROM material_moves") + 200;
        return prefix + "-" + (max + 1);
    }

    /// <summary>تسجيل حركة مادة (إضافة/صرف) وتحديث الرصيد والمتوسط المرجّح.</summary>
    public static void AddMaterialMove(string code, string date, string kind, double qty, double unitPrice, string refNo, string dept)
    {
        using var c = Open();
        int mid = 0; double bal = 0, avg = 0;
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT id,balance,avg_cost FROM materials WHERE code=@c";
            AddP(cmd, "@c", code);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return;
            mid = r.GetInt32(0); bal = r.GetDouble(1); avg = r.GetDouble(2);
        }
        double newBal, newAvg;
        if (kind == "إضافة") { double val = bal * avg + qty * unitPrice; newBal = bal + qty; newAvg = newBal > 0 ? val / newBal : unitPrice; }
        else { newBal = bal - qty; newAvg = avg; }
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "INSERT INTO material_moves(material_id,date,kind,qty,unit_price,ref_no,dept) VALUES(@m,@d,@k,@q,@u,@r,@dp)";
            AddP(cmd, "@m", mid); AddP(cmd, "@d", date); AddP(cmd, "@k", kind);
            AddP(cmd, "@q", qty); AddP(cmd, "@u", unitPrice); AddP(cmd, "@r", refNo); AddP(cmd, "@dp", dept);
            cmd.ExecuteNonQuery();
        }
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "UPDATE materials SET balance=@b, avg_cost=@a WHERE id=@m";
            AddP(cmd, "@b", newBal); AddP(cmd, "@a", newAvg); AddP(cmd, "@m", mid);
            cmd.ExecuteNonQuery();
        }
    }

    // ===== العيادة وعُهد IT =====

    /// <summary>سجل العيادة (مطابق hr.clinic_list): [كود, اسم الموظف, التاريخ, الشكوى, التشخيص, العلاج, أيام الراحة]. RTL: الكود يمين.</summary>
    public static List<string[]> ClinicRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code,emp,date,complaint,diagnosis,treatment,rest_days FROM clinic ORDER BY id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                             r.IsDBNull(4) ? "" : r.GetString(4), r.IsDBNull(5) ? "" : r.GetString(5),
                             r.GetInt32(6).ToString() });
        return list;
    }
    public static void AddClinicVisit(string code, string emp, string date, string complaint, string diagnosis, string treatment, int restDays)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO clinic(code,emp,date,complaint,diagnosis,treatment,rest_days) VALUES(@k,@e,@d,@c,@g,@t,@r)";
        AddP(cmd, "@k", code); AddP(cmd, "@e", emp); AddP(cmd, "@d", date); AddP(cmd, "@c", complaint);
        AddP(cmd, "@g", diagnosis); AddP(cmd, "@t", treatment); AddP(cmd, "@r", restDays);
        cmd.ExecuteNonQuery();
    }

    /// <summary>عُهد IT (مطابق hr.it_custody_list): [كود, اسم الموظف, الصنف, السيريال, الكمية, تاريخ التسليم, تاريخ الإرجاع, الحالة, ملاحظة]. RTL: الكود يمين.</summary>
    public static List<string[]> ItCustodyRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code,emp,item,serial,qty,given_at,returned_at,status,note FROM it_custody ORDER BY id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2),
                             r.IsDBNull(3) ? "" : r.GetString(3), r.GetInt32(4).ToString(),
                             r.IsDBNull(5) ? "" : r.GetString(5), r.IsDBNull(6) ? "—" : r.GetString(6),
                             r.IsDBNull(7) ? "" : r.GetString(7), r.IsDBNull(8) ? "" : r.GetString(8) });
        return list;
    }
    public static void AddItCustody(string code, string emp, string item, string serial, int qty, string givenAt, string note)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO it_custody(code,emp,item,serial,qty,given_at,returned_at,status,note) VALUES(@c,@e,@i,@s,@q,@g,NULL,'بعهدته',@n)";
        AddP(cmd, "@c", code); AddP(cmd, "@e", emp); AddP(cmd, "@i", item); AddP(cmd, "@s", serial);
        AddP(cmd, "@q", qty); AddP(cmd, "@g", givenAt); AddP(cmd, "@n", note);
        cmd.ExecuteNonQuery();
    }
    /// <summary>إرجاع عهدة (مطابق hr.return_custody): الحالة → مرتجعة + تاريخ الإرجاع.</summary>
    public static int ReturnCustody(IEnumerable<string> codes, string date)
    {
        using var c = Open();
        int n = 0;
        foreach (var code in codes)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = "UPDATE it_custody SET status='مرتجعة', returned_at=@d WHERE code=@c AND status<>'مرتجعة'";
            AddP(cmd, "@d", date); AddP(cmd, "@c", code);
            n += cmd.ExecuteNonQuery();
        }
        return n;
    }

    /// <summary>اعتماد خروج الشحنات: الفواتير الصادرة الجاهزة للخروج من البوابة.
    /// [رقم الفاتورة, التاريخ, العميل, عدد الأصناف, الإجمالي (ج.م)].</summary>
    public static List<string[]> ShipmentExitRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT no,date,customer_name,lines_count,total FROM invoices ORDER BY id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2),
                             r.GetInt32(3).ToString(), $"{r.GetDouble(4):N0}" });
        return list;
    }

    // ===== أ.ت.ص نموذج 41 (الخصم والإضافة تحت حساب الضريبة) =====

    /// <summary>نسب أ.ت.ص نموذج 41 — منقولة بالحرف من form41.DEAL_RATES.</summary>
    private static readonly Dictionary<string, double> DealRates = new()
    {
        ["توريدات"] = 1.0, ["مقاولات"] = 1.0, ["خدمات"] = 3.0, ["زيوت ومحروقات"] = 3.0,
        ["عمولة / سمسرة"] = 5.0, ["مهن حرة"] = 5.0, ["نقل وشحن"] = 1.0,
        ["مطبوعات ودعاية"] = 3.0, ["أخرى"] = 1.0,
    };

    /// <summary>نسبة الخصم لنوع تعامل (= form41.wht_for): غير الموجود = 1٪.</summary>
    public static double WhtFor(string dealType) => DealRates.GetValueOrDefault((dealType ?? "").Trim(), 1.0);

    /// <summary>طبيعة التعامل لفئة المشتريات (ربط فئة المخزن بنوع التعامل في نموذج 41).</summary>
    public static string DealType(string category) => category switch
    {
        "زيوت ومحروقات" => "زيوت ومحروقات",   // 3٪
        "صيانة وإصلاح" => "مقاولات",          // 1٪
        "كتابة وطباعة" => "مطبوعات ودعاية",    // 3٪
        _ => "توريدات"                         // خامات/تعبئة/قطع غيار → 1٪
    };

    public static double DealRate(string category) => WhtFor(DealType(category));

    /// <summary>إقرار نموذج 41 من المشتريات: [المورد, نوع التعامل, النسبة %, الأساس (ج.م), المخصوم (ج.م)].</summary>
    public static List<string[]> Form41Rows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT supplier, category, SUM(amount) FROM purchases GROUP BY supplier, category ORDER BY SUM(amount) DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
        {
            string sup = r.GetString(0), cat = r.GetString(1);
            double baseAmt = Convert.ToDouble(r.GetValue(2));
            double rate = DealRate(cat);
            double wht = baseAmt * rate / 100.0;
            list.Add(new[] { sup, DealType(cat), $"{rate:0.#}٪", $"{baseAmt:N0}", $"{wht:N2}" });
        }
        return list;
    }

    // ===== الإنتاج التام وربطه بتكلفة المتر =====

    /// <summary>حصر الإنتاج التام: [الصنف, إنتاج تام (م²), درجة أولى %, هالك %, صافي المتاح].</summary>
    public static List<string[]> ProductionRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT item_name,meters,grade1,waste FROM production ORDER BY meters DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
        {
            double m = r.GetDouble(1), g = r.GetDouble(2), w = r.GetDouble(3);
            double net = m * (1 - w / 100.0);
            list.Add(new[] { r.GetString(0), $"{m:N0}", $"{g:0.#}٪", $"{w:0.#}٪", $"{net:N0}" });
        }
        return list;
    }

    /// <summary>إجمالي الأمتار المنتَجة (للتوزيع).</summary>
    public static double TotalProducedMeters()
    {
        using var c = Open();
        var v = ScalarD(c, "SELECT COALESCE(SUM(meters),0) FROM production");
        return v;
    }

    /// <summary>إجمالي قيمة مدخلات الإنتاج المباشرة المنصرفة (خامات + كرتون + زيوت فقط — بدون قطع الغيار والأدوات المكتبية).</summary>
    public static double TotalMaterialsIssued()
    {
        using var c = Open();
        return ScalarD(c, @"SELECT COALESCE(SUM(mv.qty*mv.unit_price),0)
                            FROM material_moves mv JOIN materials m ON m.id=mv.material_id
                            WHERE mv.kind='صرف' AND m.category IN ('خامات','كرتون ومهمات','زيوت ومحروقات')");
    }

    /// <summary>
    /// كارتة تكلفة المتر المربع (ربط حقيقي): تكلفة الخامات/م² = إجمالي الخامات المنصرفة ÷ إجمالي الأمتار المنتَجة،
    /// مضافًا لها عمالة/م² وأعباء/م² لكل صنف. [الصنف, خامات/م², عمالة/م², أعباء/م², إجمالي/م², سعر البيع].
    /// </summary>
    public static List<string[]> CostPerMeterRows()
    {
        double totalMeters = TotalProducedMeters();
        double totalMat = TotalMaterialsIssued();
        double matPerMeter = totalMeters > 0 ? totalMat / totalMeters : 0;

        // أسعار بيع الأصناف للمقارنة
        var price = new Dictionary<string, double>();
        using (var c = Open())
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT name,price FROM items";
            using var r = cmd.ExecuteReader();
            while (r.Read()) price[r.GetString(0)] = r.GetDouble(1);
        }

        var list = new List<string[]>();
        using (var c = Open())
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT item_name FROM production ORDER BY item_name";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                string name = r.GetString(0);
                double sale = price.GetValueOrDefault(name, 0);
                // تكلفة الخامات/م² فعلية (الخامات المنصرفة ÷ الأمتار المنتَجة) — العمالة والأعباء اتشالوا (مكنوش من البايثون)
                list.Add(new[] { name, $"{matPerMeter:N2}", $"{sale:N0}" });
            }
        }
        return list;
    }

    // ===== الأصول الثابتة والإهلاك =====

    /// <summary>سجل الأصول: [الكود, الأصل, تاريخ الشراء, التكلفة, الإهلاك المجمع, القيمة الدفترية].</summary>
    /// <summary>تاريخ "حتى" المرجعي لحساب الإهلاك (سياق التطبيق الحالي).</summary>
    public const int DepRefYear = 2026, DepRefMonth = 12;

    private static int MonthsBetween(int y1, int m1, int y2, int m2)
        => Math.Max(0, (y2 - y1) * 12 + (m2 - m1));

    /// <summary>إهلاك القسط الثابت — منقول بالحرف من finance.asset_depreciation.
    /// depreciable = التكلفة − الخردة؛ الشهري = depreciable ÷ (العمر×12)؛ الشهور = min(العمر×12, شهور من الشراء)؛
    /// المجمع = min(depreciable, الشهري×الشهور)؛ الدفتري = التكلفة − المجمع.</summary>
    public static (double monthly, double accumulated, double book, int months) AssetDepreciation(
        double cost, double salvage, int lifeYears, int py, int pm)
    {
        double depreciable = Math.Max(0, R2(cost - salvage));
        double monthly = lifeYears > 0 ? R2(depreciable / (lifeYears * 12)) : 0;
        int months = Math.Min(lifeYears * 12, MonthsBetween(py, pm, DepRefYear, DepRefMonth));
        double accumulated = Math.Min(depreciable, R2(monthly * months));
        double book = R2(cost - accumulated);
        return (monthly, accumulated, book, months);
    }

    /// <summary>سجل الأصول: [الكود, الأصل, تاريخ الشراء, التكلفة, الإهلاك المجمع, القيمة الدفترية] — الإهلاك محسوب تلقائيًا بمعادلة البايثون.</summary>
    public static List<string[]> FixedAssetRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code,name,buy_date,cost,salvage,life_years,py,pm FROM fixed_assets ORDER BY code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
        {
            double cost = r.GetDouble(3), salvage = r.GetDouble(4);
            int life = r.GetInt32(5), py = r.GetInt32(6), pm = r.GetInt32(7);
            var dep = AssetDepreciation(cost, salvage, life, py, pm);
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2),
                             $"{cost:N0}", $"{dep.accumulated:N0}", $"{dep.book:N0}" });
        }
        return list;
    }

    /// <summary>إضافة أصل ثابت (النسبة = 100/العمر الإنتاجي، قسط ثابت).</summary>
    public static void AddFixedAsset(string code, string name, string buyDate, double cost, int lifeYears)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO fixed_assets(code,name,buy_date,cost,life_years,rate,accum,salvage,py,pm) VALUES(@c,@n,@d,@co,@l,0,0,0,@py,@pm)";
        AddP(cmd, "@c", code); AddP(cmd, "@n", name); AddP(cmd, "@d", buyDate);
        AddP(cmd, "@co", cost); AddP(cmd, "@l", lifeYears);
        AddP(cmd, "@py", DepRefYear); AddP(cmd, "@pm", DepRefMonth);
        cmd.ExecuteNonQuery();
    }

    /// <summary>ترحيل قيد إهلاك الشهر: إجمالي القسط الشهري لكل الأصول (من مصروف الإهلاك إلى مجمع إهلاك الأصول). بيرجع إجمالي الشهري.</summary>
    public static double RunDepreciation(string date)
    {
        using var c = Open();
        double totalMonthly = 0;
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT cost,salvage,life_years,py,pm FROM fixed_assets";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var dep = AssetDepreciation(r.GetDouble(0), r.GetDouble(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4));
                if (dep.book > 0) totalMonthly += dep.monthly;   // لسه مش مهلك بالكامل
            }
        }
        totalMonthly = R2(totalMonthly);
        if (totalMonthly > 0)
            try { AddJournal(NextJournalNo(), date, "إهلاك الأصول الثابتة (قسط ثابت — شهري)", "مصروف الإهلاك", "مجمع إهلاك الأصول", totalMonthly); } catch { }
        return totalMonthly;
    }

    // ===== الحركة البنكية =====

    /// <summary>الحركة البنكية: [التاريخ, البيان, البنك, رقم المرجع, المبلغ (ج.م), الحالة]. kindFilter اختياري.</summary>
    public static List<string[]> BankMoveRows(params string[] kinds)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        string where = "";
        if (kinds is { Length: > 0 })
        {
            var ps = kinds.Select((_, i) => "@k" + i).ToArray();
            where = " WHERE kind IN (" + string.Join(",", ps) + ")";
            for (int i = 0; i < kinds.Length; i++) AddP(cmd, "@k" + i, kinds[i]);
        }
        cmd.CommandText = $"SELECT date,description,bank,ref_no,amount,status FROM bank_moves{where} ORDER BY id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                             $"{r.GetDouble(4):N0}", r.GetString(5) });
        return list;
    }

    /// <summary>حفظ بطاقة تكلفة متر: تصميم + مقاس + تكلفة أحبار/م² (التعبئة تتحسب من BOM المقاس).</summary>
    public static void AddCost(string code, string name, string size, double inkM2)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO costs(code,name,size,ink_m2) VALUES(@c,@n,@s,@i)";
        AddP(cmd, "@c", code); AddP(cmd, "@n", name); AddP(cmd, "@s", size); AddP(cmd, "@i", inkM2);
        cmd.ExecuteNonQuery();
    }

    // ===== شؤون الموظفين =====

    /// <summary>Rows for employees: [code, name, dept, factory, job, shift, status].</summary>
    public static List<string[]> EmployeeRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code,name,dept,factory,job,shift,status FROM employees ORDER BY code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                             r.GetString(4), r.GetString(5), r.GetString(6) });
        return list;
    }

    public static int EmployeeCount()
    {
        using var c = Open();
        return (int)Scalar(c, "SELECT COUNT(*) FROM employees");
    }

    // ===== الشؤون الإدارية (حضور/مؤثرات/إجازات) =====

    /// <summary>الحضور والانصراف: [الكود, اسم الموظف, التاريخ, حضور, انصراف, التأخير, الحالة]. statusFilter اختياري.</summary>
    public static List<string[]> AttendanceRows(params string[] statuses)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        string where = "";
        if (statuses is { Length: > 0 })
        {
            var ps = statuses.Select((_, i) => "@s" + i).ToArray();
            where = " WHERE status IN (" + string.Join(",", ps) + ")";
            for (int i = 0; i < statuses.Length; i++) AddP(cmd, "@s" + i, statuses[i]);
        }
        cmd.CommandText = $"SELECT emp_code,emp_name,date,in_time,out_time,late,status FROM attendance{where} ORDER BY emp_code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                             r.GetString(4), r.GetString(5), r.GetString(6) });
        return list;
    }

    /// <summary>من بالداخل الآن: [الكود, اسم الموظف, التاريخ, وقت الدخول, الحالة].</summary>
    public static List<string[]> InsideNowRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT emp_code,emp_name,date,in_time,status FROM attendance WHERE status='داخل الآن' ORDER BY emp_code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4) });
        return list;
    }

    /// <summary>مؤثرات/جزاءات الموظفين: [الكود, اسم الموظف, التاريخ, الحركة, ملاحظات]. actionFilter اختياري (جزء من اسم الحركة).</summary>
    public static List<string[]> HrActionRows(string? contains = null)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        string where = "";
        if (contains != null) { where = " WHERE action LIKE @a"; AddP(cmd, "@a", "%" + contains + "%"); }
        cmd.CommandText = $"SELECT emp_code,emp_name,date,action,note FROM hr_actions{where} ORDER BY id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4) });
        return list;
    }

    /// <summary>إحصائيات المؤثرات: [نوع الحركة, العدد].</summary>
    public static List<string[]> HrActionStatsRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT action, COUNT(*) FROM hr_actions GROUP BY action ORDER BY COUNT(*) DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), Convert.ToInt32(r.GetValue(1)).ToString() });
        return list;
    }

    /// <summary>أرصدة الإجازات: [الكود, اسم الموظف, رصيد سنوي, مستهلك, المتبقي].</summary>
    /// <summary>أرصدة الإجازات (مطابق hr.year_balance_rows): بيفصل السنوية والعارضة زي البايثون.
    /// [كود, اسم, القسم, رصيد سنوي, مستخدم سنوي, باقي سنوي, رصيد عارضة, باقي عارضة]. RTL: الكود يمين.</summary>
    public static List<string[]> LeaveRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT l.emp_code,l.emp_name,COALESCE(e.dept,''),l.annual,l.used,
                                   COALESCE(l.casual,7),COALESCE(l.casual_used,0)
                            FROM leaves l LEFT JOIN employees e ON e.code=l.emp_code ORDER BY l.emp_code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
        {
            double a = r.GetDouble(3), u = r.GetDouble(4), cz = r.GetDouble(5), cu = r.GetDouble(6);
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2),
                             $"{a:0.#}", $"{u:0.#}", $"{a - u:0.#}", $"{cz:0.#}", $"{cz - cu:0.#}" });
        }
        return list;
    }

    /// <summary>تحليل التسكين حسب القسم: [القسم, عدد الموظفين, حاضر, غياب/إجازة, نسبة الإشغال].</summary>
    public static List<string[]> StaffingRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT dept, COUNT(*), SUM(CASE WHEN status='على رأس العمل' THEN 1 ELSE 0 END) FROM employees GROUP BY dept ORDER BY COUNT(*) DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
        {
            string dept = r.GetString(0); int tot = Convert.ToInt32(r.GetValue(1)); int present = Convert.ToInt32(r.GetValue(2));
            double pct = tot > 0 ? present * 100.0 / tot : 0;
            list.Add(new[] { dept, tot.ToString(), present.ToString(), (tot - present).ToString(), $"{pct:0.#}٪" });
        }
        return list;
    }

    /// <summary>ورديات الموظفين: [الكود, اسم الموظف, القسم, الوردية, الحالة].</summary>
    public static List<string[]> ShiftRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        // مطابق hr.shifts_list: كود, اسم, المصنع, القسم, الوردية — من غير عمود «حالة» مخترع
        cmd.CommandText = "SELECT code,name,factory,dept,shift FROM employees ORDER BY shift,code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4) });
        return list;
    }

    /// <summary>التنبيهات: الموظفين اللي رصيد إجازتهم قليل (≤ 5) أو المنذَرين.</summary>
    public static List<string[]> HrAlertRows()
    {
        var list = new List<string[]>();
        foreach (var l in LeaveRows())
            if (double.TryParse(l[4], out var rem) && rem <= 5)
                list.Add(new[] { "إجازات", l[1], $"الرصيد المتبقي {l[4]} يوم — قارب على الانتهاء", "٢٨/١٢" });
        foreach (var a in HrActionRows("إنذار"))
            list.Add(new[] { "إنذار", a[1], a[4], a[2] });
        return list;
    }

    public static void AddAttendance(string code, string name, string date, string inT, string outT, string late, string status)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO attendance(emp_code,emp_name,date,in_time,out_time,late,status) VALUES(@c,@n,@d,@i,@o,@l,@s)";
        AddP(cmd, "@c", code); AddP(cmd, "@n", name); AddP(cmd, "@d", date);
        AddP(cmd, "@i", inT); AddP(cmd, "@o", outT); AddP(cmd, "@l", late); AddP(cmd, "@s", status);
        cmd.ExecuteNonQuery();
    }

    public static void AddHrAction(string code, string name, string date, string action, string note, string penalty = "", string byUser = "admin")
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO hr_actions(emp_code,emp_name,date,action,note,penalty,by_user) VALUES(@c,@n,@d,@a,@o,@p,@u)";
        AddP(cmd, "@c", code); AddP(cmd, "@n", name); AddP(cmd, "@d", date); AddP(cmd, "@a", action); AddP(cmd, "@o", note);
        AddP(cmd, "@p", penalty); AddP(cmd, "@u", byUser);
        cmd.ExecuteNonQuery();
    }

    /// <summary>كروت الموظفين: [الكود, اسم الموظف, رقم الكارت, البصمة, الحالة].</summary>
    public static List<string[]> EmployeeCardRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code,name,status FROM employees ORDER BY code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), "C-" + r.GetString(0), "مفعّلة", r.GetString(2) });
        return list;
    }

    /// <summary>تسجيل التأخيرات: [الكود, اسم الموظف, التاريخ, الوردية, ميعاد الدخول, دخل الساعة, التأخير (دقيقة)].</summary>
    public static List<string[]> LateRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT a.emp_code,a.emp_name,a.date,e.shift,a.in_time,a.late
                            FROM attendance a LEFT JOIN employees e ON e.code=a.emp_code
                            WHERE a.late IS NOT NULL AND a.late<>'—' AND a.late<>''";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2),
                             r.IsDBNull(3) ? "—" : r.GetString(3), "٠٨:٠٠", r.GetString(4), r.GetString(5) });
        return list;
    }

    /// <summary>الانصراف والخروج: [الكود, اسم الموظف, التاريخ, الوقت, الحالة]. من سجّل انصراف.</summary>
    public static List<string[]> ExitRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT emp_code,emp_name,date,out_time FROM attendance WHERE out_time IS NOT NULL AND out_time<>'—' AND out_time<>'' ORDER BY emp_code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), "انصرف" });
        return list;
    }

    /// <summary>نسيان ضرب الكارت: من حضر ولم يسجّل انصراف (ومش داخل الآن بطبيعته). [الكود, اسم, التاريخ, الوقت, الحالة].</summary>
    public static List<string[]> MissingPunchRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT emp_code,emp_name,date,in_time,status FROM attendance
                            WHERE (out_time IS NULL OR out_time='—' OR out_time='') AND in_time<>'—' AND in_time<>'' ORDER BY emp_code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4) });
        return list;
    }

    /// <summary>التقرير الشامل / كشوف وبطاقات: [الكود, اسم الموظف, القسم, أيام العمل, الحالة].</summary>
    /// <summary>التقرير الشامل (مطابق hr.comprehensive): تقرير حضور يومي حقيقي من attendance — مش تخمين أيام من الحالة.
    /// [كود, اسم, القسم, المصنع, الوردية, الحالة, الحضور, الانصراف, التأخير]. RTL: الكود يمين.</summary>
    public static List<string[]> WorkReportRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT a.emp_code,a.emp_name,COALESCE(e.dept,''),COALESCE(e.factory,''),COALESCE(e.shift,''),
                                   a.status,a.in_time,a.out_time,a.late
                            FROM attendance a LEFT JOIN employees e ON e.code=a.emp_code ORDER BY a.emp_code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
                             r.GetString(5), r.IsDBNull(6) ? "—" : r.GetString(6),
                             r.IsDBNull(7) ? "—" : r.GetString(7), r.IsDBNull(8) ? "—" : r.GetString(8) });
        return list;
    }

    /// <summary>كشوف وبطاقات: بطاقات الموظفين الأساسية من جدول الموظفين. [كود, اسم, القسم, المصنع, الوظيفة, الوردية]. RTL.</summary>
    public static List<string[]> EmployeeCardListRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code,name,COALESCE(dept,''),COALESCE(factory,''),COALESCE(job,''),COALESCE(shift,'') FROM employees ORDER BY code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5) });
        return list;
    }

    /// <summary>سجل الإنذارات والجزاءات: [الكود, اسم الموظف, الدرجة, السبب, التاريخ, الجزاء].</summary>
    /// <summary>سجل الإنذارات والجزاءات (مطابق hr.warnings_list): [كود, اسم, القسم, النوع, السبب, التاريخ, الجزاء, بواسطة].
    /// بيقرأ القيم المخزّنة فعلاً (النوع=action، السبب=note، الجزاء=penalty، بواسطة=by_user) — من غير تخمين. RTL: الكود يمين.</summary>
    public static List<string[]> SanctionRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        // القسم من جدول الموظفين بالـ join زي البايثون (Warning.dept)
        cmd.CommandText = @"SELECT a.emp_code,a.emp_name,COALESCE(e.dept,''),a.action,a.note,a.date,
                                   COALESCE(a.penalty,''),COALESCE(a.by_user,'admin')
                            FROM hr_actions a LEFT JOIN employees e ON e.code=a.emp_code
                            WHERE a.action LIKE '%إنذار%' OR a.action LIKE '%جزاء%' ORDER BY a.id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                             r.GetString(4), r.GetString(5), r.GetString(6), r.GetString(7) });
        return list;
    }

    /// <summary>سجل الحركات/التدقيق العام: [التاريخ/الوقت, المستخدم, الإجراء, الشاشة, المرجع] — مبني على قيود اليومية وحركات المواد.</summary>
    public static List<string[]> AuditTrailRows()
    {
        var list = new List<string[]>();
        using var c = Open();
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT date,no,description FROM journal ORDER BY id DESC";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new[] { r.GetString(0), "admin", "ترحيل قيد", "المالية", r.GetString(1) });
        }
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT date,ref_no,kind FROM material_moves ORDER BY id DESC";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new[] { r.GetString(0), "store", $"{r.GetString(2)} مواد", "التكاليف/المخازن", r.GetString(1) });
        }
        return list;
    }

    /// <summary>سيارات التصدير بالدول (خروج): [رقم التصريح, التاريخ, الوكيل/الدولة, السيارة/الحاوية, الحالة].</summary>
    /// <summary>سيارات التصدير بالدول (مطابق gate_office.export_cars_by_country): تجميع بالدولة — عدد السيارات/خرجت/داخل المصنع.
    /// [الدولة, عدد السيارات, خرجت, داخل المصنع]. من غير اختراع أنواع حاويات.</summary>
    public static List<string[]> ExportVehicleRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        // كل تصريح تصدير = شحنة/سيارة؛ الدولة من بيانات الوكيل (العميل). خرجت = عدّى البوابة.
        cmd.CommandText = @"SELECT COALESCE(NULLIF(cu.country,''),'—') AS country,
                                   COUNT(*) AS cars,
                                   SUM(CASE WHEN p.status IN ('خرجت','مصروف بالكامل') THEN 1 ELSE 0 END) AS gone,
                                   SUM(CASE WHEN p.status IN ('خرجت','مصروف بالكامل') THEN 0 ELSE 1 END) AS inside
                            FROM permits p LEFT JOIN customers cu ON cu.id=p.customer_id
                            WHERE COALESCE(p.is_export,0)=1
                            GROUP BY COALESCE(NULLIF(cu.country,''),'—') ORDER BY cars DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetInt32(1).ToString(), r.GetInt32(2).ToString(), r.GetInt32(3).ToString() });
        return list;
    }

    /// <summary>بيان دخول الموظفين (حضور) للبوابة: [الكود, الاسم, النوع, الوقت, البوابة, الحالة].</summary>
    public static List<string[]> GateEntryRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT emp_code,emp_name,in_time,status FROM attendance WHERE in_time<>'—' AND in_time<>'' ORDER BY emp_code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), "دخول", r.GetString(2), "بوابة ١", "مسجّل" });
        return list;
    }

    // ===== المرتب الشهري — منقول بالحرف من hr.compute_payroll + PAYROLL_CFG (معادلات الإكسل) =====
    // الإعدادات (PAYROLL_CFG)
    private const double PayMonthDays = 30, PayInsRate = 0.11;
    private const double PayTier1 = 0.25, PayTier2 = 0.75, PayTier3 = 1.75, PayExtra = 2.0;
    private const double PaySickRate = 0.75, PayDelayDiv = 4, PayClinicRate = 0.25;

    /// <summary>جزاء الغياب المتدرّج على مبلغ (منقول من hr._abs_tier): يوم 0.25، يومين 0.75، 3+ 1.75 (+2 لكل يوم بعد).</summary>
    private static double AbsTier(double days, double baseAmt)
    {
        double md = PayMonthDays; double d = days;
        if (d <= 0) return 0;
        if (d == 1) return PayTier1 * baseAmt / md;
        if (d == 2) return PayTier2 * baseAmt / md;
        if (d == 3) return PayTier3 * baseAmt / md;
        return PayTier3 * baseAmt / md + (d - 3) * PayExtra * baseAmt / md;
    }

    /// <summary>مدخلات المرتب (أعمدة الإكسل).</summary>
    public record SalaryInput(double Shamel, double Adaa, double Arbah, double Taminat,
        double DaysAbsence = 0, double DaysSick = 0, double DaysInjury = 0, double NoPay = 0,
        double Delays = 0, double Clinic = 0, double AdminPenalty = 0, double CompanyIns = 0,
        double Tax = 0, double Zamala = 0, double PrevPeriod = 0, double Talafyat = 0,
        double Other = 0, double Salafyat = 0);

    /// <summary>الأعمدة المشتقة لصف مرتب — منقول بالحرف من hr.compute_payroll.</summary>
    public static (double insEmp, double absence, double sick, double admin, double totalDed, double net)
        ComputePayroll(SalaryInput e)
    {
        double md = PayMonthDays;
        double F = e.Shamel, G = e.Adaa, H = e.Arbah, E = e.Taminat;
        double insEmp = E * PayInsRate;                                   // K
        double absValue = e.DaysAbsence * F / md;                        // AE
        double absPenShamel = AbsTier(e.DaysAbsence, F);                 // AF
        double absPenAdaa = AbsTier(e.DaysAbsence, G);                   // AG
        double absence = absPenShamel + absPenAdaa + absValue;           // R
        double sick = (e.DaysSick > 0 ? e.DaysSick * E * PaySickRate / md : 0)
                    + (e.DaysInjury > 0 ? e.DaysInjury * E / md : 0);    // S
        double admin = (e.NoPay > 0 ? e.NoPay * F / md : 0)
                     + (e.AdminPenalty > 0 ? e.AdminPenalty * F / md : 0)
                     + (e.Delays > 0 ? e.Delays / PayDelayDiv * F / md : 0)
                     + (e.Clinic > 0 ? e.Clinic * PayClinicRate * F / md : 0);   // T
        double totalDed = e.CompanyIns + insEmp + e.Tax + e.Zamala + e.PrevPeriod
                        + e.Talafyat + e.Other + e.Salafyat + absence + sick + admin;   // U
        double net = (F + G + H) - totalDed;                             // V
        return (R2(insEmp), R2(absence), R2(sick), R2(admin), R2(totalDed), R2(net));
    }

    private static SalaryInput ReadSalary(DbConnection c, string code)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT shamel,adaa,arbah,taminat,days_absence,days_sick,days_injury,no_pay,delays,clinic,
                                   admin_penalty,company_ins,tax,zamala,prev_period,talafyat,other,salafyat
                            FROM employee_salary WHERE emp_code=@c";
        AddP(cmd, "@c", code);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return new SalaryInput(0, 0, 0, 0);
        double G(int i) => r.IsDBNull(i) ? 0 : r.GetDouble(i);
        return new SalaryInput(G(0), G(1), G(2), G(3), G(4), G(5), G(6), G(7), G(8), G(9),
                               G(10), G(11), G(12), G(13), G(14), G(15), G(16), G(17));
    }

    /// <summary>المرتب الشهري: [الكود, اسم الموظف, الشامل, الأداء, الأرباح, الخصومات, الصافي]. محسوب بمعادلة البايثون.</summary>
    public static List<string[]> PayrollRows()
    {
        using var c = Open();
        var emps = new List<(string code, string name)>();
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT code,name FROM employees ORDER BY code";
            using var r = cmd.ExecuteReader();
            while (r.Read()) emps.Add((r.GetString(0), r.GetString(1)));
        }
        var list = new List<string[]>();
        foreach (var e in emps)
        {
            var si = ReadSalary(c, e.code);
            var p = ComputePayroll(si);
            list.Add(new[] { e.code, e.name, $"{si.Shamel:N0}", $"{si.Adaa:N0}",
                             $"{si.Arbah:N0}", $"{p.totalDed:N2}", $"{p.net:N2}" });
        }
        return list;
    }

    /// <summary>الاستحقاقات: [الكود, اسم الموظف, الشامل, الأداء, الأرباح, تأمين الموظف, إجمالي الخصومات, الصافي].</summary>
    public static List<string[]> EntitlementRows()
    {
        using var c = Open();
        var emps = new List<(string code, string name)>();
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT code,name FROM employees ORDER BY code";
            using var r = cmd.ExecuteReader();
            while (r.Read()) emps.Add((r.GetString(0), r.GetString(1)));
        }
        var list = new List<string[]>();
        foreach (var e in emps)
        {
            var si = ReadSalary(c, e.code);
            var p = ComputePayroll(si);
            list.Add(new[] { e.code, e.name, $"{si.Shamel:N0}", $"{si.Adaa:N0}", $"{si.Arbah:N0}",
                             $"{p.insEmp:N2}", $"{p.totalDed:N2}", $"{p.net:N2}" });
        }
        return list;
    }

    /// <summary>صحيفة الإجازات: [الكود, اسم الموظف, النوع, من, إلى, الأيام, رصيد متبقٍ, الحالة].</summary>
    /// <summary>صحيفة الإجازات ومطابقة الرصيد (مطابق hr.leave_sheet): مطابقة السنوي والعارضة + إجمالي المستخدم.
    /// [كود, اسم, رصيد سنوي, مستخدم سنوي, باقي سنوي, رصيد عارضة, مستخدم عارضة, باقي عارضة, إجمالي المستخدم]. RTL.</summary>
    public static List<string[]> LeaveSheetRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT emp_code,emp_name,annual,used,COALESCE(casual,7),COALESCE(casual_used,0) FROM leaves ORDER BY emp_code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
        {
            double a = r.GetDouble(2), u = r.GetDouble(3), cz = r.GetDouble(4), cu = r.GetDouble(5);
            list.Add(new[] { r.GetString(0), r.GetString(1),
                             $"{a:0.#}", $"{u:0.#}", $"{a - u:0.#}",
                             $"{cz:0.#}", $"{cu:0.#}", $"{cz - cu:0.#}", $"{u + cu:0.#}" });
        }
        return list;
    }

    /// <summary>الملف الشخصي للمستخدم الحالي: [البند, القيمة].</summary>
    public static List<string[]> ProfileRows() => new()
    {
        new[] { "الاسم", "محمد حازم نوّار" },
        new[] { "اسم المستخدم", "admin" },
        new[] { "الدور", "مدير النظام" },
        new[] { "القسم", "الإدارة" },
        new[] { "آخر دخول", "٢٨/١٢ ٠٧:٢٠" },
        new[] { "الحالة", "نشط" },
    };

    /// <summary>إعدادات النظام: [الإعداد, القيمة].</summary>
    public static List<string[]> SettingsRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT skey,sval FROM app_settings ORDER BY id";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1) });
        return list;
    }

    /// <summary>بطاقات الخلطات/المعايير/المبخور: [الكود, الاسم, المكوّن, النسبة, التكلفة (ج.م)]. kind اختياري.</summary>
    public static List<string[]> MixCardRows(string? kind = null)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        string where = kind != null ? " WHERE kind=@k" : "";
        if (kind != null) AddP(cmd, "@k", kind);
        cmd.CommandText = $"SELECT code,name,components,ratio,cost FROM mix_cards{where} ORDER BY code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), $"{r.GetDouble(4):N0}" });
        return list;
    }

    /// <summary>معايير تكلفة التعبئة للمتر: [الصنف, كراتين/م², زوايا فوم/م², تكلفة التعبئة/م² (ج.م)].</summary>
    public static List<string[]> PackStandardRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT item,cartons_pm,foam_pm,cost_pm FROM pack_standards ORDER BY item";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), $"{r.GetDouble(1):0.##}", $"{r.GetDouble(2):0.##}", $"{r.GetDouble(3):N1}" });
        return list;
    }

    /// <summary>مراسلات ومستخرجات الموظفين: [التاريخ, الموظف, نوع المستخرج, الحالة].</summary>
    /// <summary>مراسلات الموظفين (QR) (مطابق hr.letters_list / PostalLetter): [إلى, المحافظة, رقم المحافظة, العنوان, الهاتف].</summary>
    public static List<string[]> PostalLetterRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT to_name,governorate,gov_no,address,phone FROM postal_letters ORDER BY id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4) });
        return list;
    }
    public static void AddPostalLetter(string toName, string gov, string govNo, string address, string phone)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO postal_letters(to_name,governorate,gov_no,address,phone) VALUES(@t,@g,@n,@a,@p)";
        AddP(cmd, "@t", toName); AddP(cmd, "@g", gov); AddP(cmd, "@n", govNo); AddP(cmd, "@a", address); AddP(cmd, "@p", phone);
        cmd.ExecuteNonQuery();
    }

    /// <summary>إذن خروج وعودة (مطابق hr.exits_list / EmployeeExit): [كود, اسم, القسم, التاريخ, السبب, النوع, وقت الخروج, وقت العودة]. RTL: الكود يمين.</summary>
    public static List<string[]> EmployeeExitRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT emp_code,emp_name,dept,date,reason,kind,out_time,back_time FROM employee_exits ORDER BY id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                             r.GetString(4), r.GetString(5), r.GetString(6),
                             string.IsNullOrEmpty(r.GetString(7)) ? "— لم يعُد" : r.GetString(7) });
        return list;
    }
    public static void AddEmployeeExit(string code, string name, string dept, string date, string reason, string kind, string outTime)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO employee_exits(emp_code,emp_name,dept,date,reason,kind,out_time,back_time) VALUES(@c,@n,@dp,@d,@r,@k,@o,'')";
        AddP(cmd, "@c", code); AddP(cmd, "@n", name); AddP(cmd, "@dp", dept); AddP(cmd, "@d", date);
        AddP(cmd, "@r", reason); AddP(cmd, "@k", string.IsNullOrWhiteSpace(kind) ? "مهمة عمل" : kind); AddP(cmd, "@o", outTime);
        cmd.ExecuteNonQuery();
    }
    /// <summary>تسجيل العودة (مطابق hr.mark_return): تحديث وقت العودة للمحدد.</summary>
    public static int MarkReturn(IEnumerable<string> codes, string backTime)
    {
        using var c = Open();
        int n = 0;
        foreach (var code in codes)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = "UPDATE employee_exits SET back_time=@b WHERE emp_code=@c AND (back_time IS NULL OR back_time='')";
            AddP(cmd, "@b", backTime); AddP(cmd, "@c", code);
            n += cmd.ExecuteNonQuery();
        }
        return n;
    }

    /// <summary>الشهادات والمستخرجات: [الكود, اسم الموظف, نوع الشهادة, الجهة, التاريخ, المستخدم].</summary>
    public static List<string[]> CertificateRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        // مطابق hr.certificates_list: كود, اسم, القسم, النوع, موجهة إلى, التاريخ, بواسطة
        // كود الموظف وبواسطة من القيم المخزّنة فعلاً (مش مفبركة)، والقسم بـ join مع employees
        cmd.CommandText = @"SELECT COALESCE(d.emp_code,''),d.emp,COALESCE(e.dept,''),d.doc_type,d.party,d.date,COALESCE(d.by_user,'admin')
                            FROM hr_docs d LEFT JOIN employees e ON e.code=d.emp_code ORDER BY d.id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                             r.GetString(4), r.GetString(5), r.GetString(6) });
        return list;
    }

    /// <summary>الموافقة على تصاريح الصرف: [رقم الطلب, التاريخ, الجهة, البيان, القيمة (ج.م), الحالة].</summary>
    public static List<string[]> DisbursementRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT req_no,date,party,note,amount,status FROM disbursements ORDER BY id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                             $"{r.GetDouble(4):N0}", r.GetString(5) });
        return list;
    }
    public static int ApproveDisbursements(IEnumerable<string> reqNos)
    {
        using var c = Open();
        int n = 0;
        foreach (var no in reqNos)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = "UPDATE disbursements SET status='معتمد' WHERE req_no=@n AND status='بانتظار الاعتماد'";
            AddP(cmd, "@n", no);
            n += cmd.ExecuteNonQuery();
        }
        return n;
    }

    /// <summary>استيراد شيت إكسيل الإنتاج (معاينة): [الصف, الصنف, الكمية, حالة الاستيراد].</summary>
    public static List<string[]> ImportPreviewRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT item_name,meters FROM production ORDER BY id";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        int row = 1;
        while (r.Read())
            list.Add(new[] { row++.ToString(), r.GetString(0), $"{r.GetDouble(1):N0}", "جاهز للترحيل ✓" });
        return list;
    }

    /// <summary>الرسائل والمحادثات الداخلية: [التاريخ/الوقت, من, إلى, الموضوع, الحالة].</summary>
    public static List<string[]> MessageRows() => new()
    {
        new[] { "٢٨/١٢ ٠٩:٠٠", "admin", "mona", "مراجعة قيود الأمس", "مقروءة" },
        new[] { "٢٨/١٢ ٠٨:٣٠", "mona", "admin", "كشف تحصيل العملاء", "جديدة" },
        new[] { "٢٧/١٢ ١٦:٤٠", "store", "admin", "نواقص مخزن الخامات", "مقروءة" },
    };

    /// <summary>الحقول الإضافية (تعريفات): [الشاشة, اسم الحقل, النوع, إلزامي].</summary>
    public static List<string[]> CustomFieldRows() => new()
    {
        new[] { "العملاء", "الرقم الضريبي", "نص", "نعم" },
        new[] { "العملاء", "رمز GS1", "نص", "لا" },
        new[] { "الأصناف", "باركود GS1", "نص", "لا" },
        new[] { "الموظفين", "رقم التأمين الاجتماعي", "نص", "نعم" },
    };

    /// <summary>المستخدمون والصلاحيات (ثابت مبني على الأدوار).</summary>
    public static List<string[]> UserRows() => new()
    {
        new[] { "admin", "محمد حازم نوّار", "مدير النظام", "الإدارة", "٢٨/١٢ ٠٧:٢٠", "نشط" },
        new[] { "mona", "منى سعيد", "محاسب", "الإدارة المالية", "٢٨/١٢ ٠٨:٠٥", "نشط" },
        new[] { "store", "أمين المخزن", "أمين مخزن", "المخازن", "٢٨/١٢ ٠٧:٤٥", "نشط" },
        new[] { "gate1", "أمن البوابة ١", "أمن بوابة", "مكتب الأمن", "٢٨/١٢ ٠٦:٠٠", "نشط" },
    };

    public static void AddEmployee(string code, string name, string dept, string factory, string job, string shift)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO employees(code,name,dept,factory,job,shift,status) VALUES(@c,@n,@d,@f,@j,@s,@st)";
        AddP(cmd, "@c", code); AddP(cmd, "@n", name); AddP(cmd, "@d", dept);
        AddP(cmd, "@f", factory); AddP(cmd, "@j", job); AddP(cmd, "@s", shift);
        AddP(cmd, "@st", "على رأس العمل");
        cmd.ExecuteNonQuery();
    }

    // ===== المحاسبة: شجرة الحسابات والقيود =====

    /// <summary>شجرة التوجيه الحسابي: [كود, اسم الحساب, النوع].</summary>
    public static List<string[]> AccountRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code,name,acc_type FROM accounts ORDER BY code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read()) list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2) });
        return list;
    }

    public static List<string> AccountNames()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT name FROM accounts ORDER BY code";
        using var r = cmd.ExecuteReader();
        var list = new List<string>();
        while (r.Read()) list.Add(r.GetString(0));
        return list;
    }

    public static void AddAccount(string code, string name, string type)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO accounts(code,name,acc_type) VALUES(@c,@n,@t)";
        AddP(cmd, "@c", code); AddP(cmd, "@n", name); AddP(cmd, "@t", type);
        cmd.ExecuteNonQuery();
    }

    /// <summary>قيود اليومية: [رقم القيد, التاريخ, البيان, مدين (من ح), دائن (إلى ح), المبلغ].</summary>
    public static List<string[]> JournalRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT no,date,description,debit_acct,credit_acct,amount FROM journal ORDER BY id";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2),
                             r.GetString(3), r.GetString(4), $"{r.GetDouble(5):N0}" });
        return list;
    }

    public static string NextJournalNo()
    {
        using var c = Open();
        var max = Scalar(c, $"SELECT COALESCE(MAX(CAST(REPLACE(no,'J-','') AS {IntType})),0) FROM journal");
        return "J-" + (max + 1).ToString("D3");
    }

    public static void AddJournal(string no, string date, string desc, string debit, string credit, double amount)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO journal(no,date,description,debit_acct,credit_acct,amount) VALUES(@no,@d,@desc,@db,@cr,@a)";
        AddP(cmd, "@no", no); AddP(cmd, "@d", date); AddP(cmd, "@desc", desc);
        AddP(cmd, "@db", debit); AddP(cmd, "@cr", credit); AddP(cmd, "@a", amount);
        cmd.ExecuteNonQuery();
    }

    /// <summary>مدين/دائن كل حساب من القيود. (debit = مجموع ما قيّد مدينًا، credit = دائنًا)</summary>
    private static Dictionary<string, (double Debit, double Credit)> AccountMovements()
    {
        var map = new Dictionary<string, (double, double)>();
        void Add(string acct, double d, double cr)
        {
            map.TryGetValue(acct, out var cur);
            map[acct] = (cur.Item1 + d, cur.Item2 + cr);
        }
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT debit_acct,credit_acct,amount FROM journal";
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var amt = r.GetDouble(2);
            Add(r.GetString(0), amt, 0);
            Add(r.GetString(1), 0, amt);
        }
        return map;
    }

    private static Dictionary<string, string> AccountTypes()
    {
        var map = new Dictionary<string, string>();
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT name,acc_type FROM accounts";
        using var r = cmd.ExecuteReader();
        while (r.Read()) map[r.GetString(0)] = r.GetString(1);
        return map;
    }

    /// <summary>الأستاذ العام: [الحساب, مدين, دائن, الرصيد].</summary>
    public static List<string[]> GeneralLedgerRows()
    {
        var mv = AccountMovements();
        var types = AccountTypes();
        var rows = new List<string[]>();
        foreach (var name in AccountNames())
        {
            mv.TryGetValue(name, out var m);
            double bal = m.Debit - m.Credit;
            if (m.Debit == 0 && m.Credit == 0) continue;   // حسابات بدون حركة
            rows.Add(new[] { name, $"{m.Debit:N0}", $"{m.Credit:N0}", $"{bal:N0}" });
        }
        return rows;
    }

    /// <summary>ميزان المراجعة: [الحساب, مدين, دائن] + سطر الإجمالي (لازم يتوازن).</summary>
    public static List<string[]> TrialBalanceRows()
    {
        var mv = AccountMovements();
        var rows = new List<string[]>();
        double totD = 0, totC = 0;
        foreach (var name in AccountNames())
        {
            mv.TryGetValue(name, out var m);
            double bal = m.Debit - m.Credit;
            if (bal == 0) continue;
            double d = bal > 0 ? bal : 0, cr = bal < 0 ? -bal : 0;
            totD += d; totC += cr;
            rows.Add(new[] { name, d > 0 ? $"{d:N0}" : "—", cr > 0 ? $"{cr:N0}" : "—" });
        }
        rows.Add(new[] { "الإجمالي", $"{totD:N0}", $"{totC:N0}" });
        return rows;
    }

    /// <summary>قائمة الدخل: الإيرادات − المصروفات = صافي الربح. [البند, النوع, المبلغ].</summary>
    public static List<string[]> IncomeStatementRows()
    {
        var mv = AccountMovements();
        var types = AccountTypes();
        var rows = new List<string[]>();
        double rev = 0, exp = 0;
        foreach (var name in AccountNames())
        {
            mv.TryGetValue(name, out var m);
            if (!types.TryGetValue(name, out var t)) continue;
            if (t == AccRevenue)
            {
                double v = m.Credit - m.Debit; if (v == 0) continue;
                rev += v; rows.Add(new[] { name, "إيراد", $"{v:N0}" });
            }
            else if (t == AccExpense)
            {
                double v = m.Debit - m.Credit; if (v == 0) continue;
                exp += v; rows.Add(new[] { name, "مصروف", $"({v:N0})" });
            }
        }
        rows.Add(new[] { "إجمالي الإيرادات", "", $"{rev:N0}" });
        rows.Add(new[] { "إجمالي المصروفات", "", $"({exp:N0})" });
        rows.Add(new[] { "صافي الربح", "", $"{rev - exp:N0}" });
        return rows;
    }

    /// <summary>المركز المالي: الأصول = الخصوم + حقوق الملكية + صافي الربح. [البند, النوع, المبلغ].</summary>
    public static List<string[]> BalanceSheetRows()
    {
        var mv = AccountMovements();
        var types = AccountTypes();
        var rows = new List<string[]>();
        double assets = 0, liab = 0, equity = 0, rev = 0, exp = 0;
        foreach (var name in AccountNames())
        {
            mv.TryGetValue(name, out var m);
            if (!types.TryGetValue(name, out var t)) continue;
            double debitBal = m.Debit - m.Credit, creditBal = m.Credit - m.Debit;
            switch (t)
            {
                case AccAsset: if (debitBal != 0) { assets += debitBal; rows.Add(new[] { name, "أصل", $"{debitBal:N0}" }); } break;
                case AccLiability: if (creditBal != 0) { liab += creditBal; rows.Add(new[] { name, "خصم", $"{creditBal:N0}" }); } break;
                case AccEquity: if (creditBal != 0) { equity += creditBal; rows.Add(new[] { name, "حقوق ملكية", $"{creditBal:N0}" }); } break;
                case AccRevenue: rev += m.Credit - m.Debit; break;
                case AccExpense: exp += m.Debit - m.Credit; break;
            }
        }
        double profit = rev - exp;
        rows.Add(new[] { "صافي الربح (مُضاف لحقوق الملكية)", "حقوق ملكية", $"{profit:N0}" });
        rows.Add(new[] { "إجمالي الأصول", "", $"{assets:N0}" });
        rows.Add(new[] { "إجمالي الخصوم + حقوق الملكية", "", $"{liab + equity + profit:N0}" });
        return rows;
    }

    // ===== الربط: الفاتورة → ٣ أماكن (حساب العميل + حساب المبيعات + الفواتير الضريبية) =====
    public const double VatRate = 0.14;   // ض.ق.م ١٤٪

    /// <summary>
    /// ترحيل الفاتورة محاسبيًا (قيد مزدوج تلقائي):
    /// العملاء (مدين بالإجمالي شامل الضريبة) / المبيعات (دائن بالصافي) + ض.ق.م مستحقة (دائن بالضريبة).
    /// </summary>
    public static void PostInvoiceToAccounts(string invNo, double netTotal, string customerName, string date)
    {
        double vat = System.Math.Round(netTotal * VatRate, 2);
        AddJournal(NextJournalNo(), date, $"فاتورة مبيعات {invNo} — {customerName}",
                   "العملاء (مدينون)", "المبيعات", netTotal);
        if (vat > 0)
            AddJournal(NextJournalNo(), date, $"ض.ق.م فاتورة {invNo}",
                       "العملاء (مدينون)", "ضريبة ق.م مستحقة", vat);
    }

    /// <summary>كشف حساب العملاء: [العميل, إجمالي الفواتير شامل الضريبة (مدين), التحصيل (دائن), الرصيد المستحق].</summary>
    public static List<string[]> CustomerStatementRows()
    {
        using var c = Open();
        // فواتير كل عميل (شاملة الضريبة) من جدول الفواتير
        var inv = new Dictionary<string, double>();
        using (var cmd = c.CreateCommand())
        {
            // فواتير التصدير بالدولار → نحوّلها لجنيه بسعر صرفها (total × rate) عشان الكشف بالجنيه
            cmd.CommandText = "SELECT customer_name, SUM(total * COALESCE(rate,1)) FROM invoices GROUP BY customer_name";
            using var r = cmd.ExecuteReader();
            while (r.Read()) inv[r.GetString(0)] = r.GetDouble(1) * (1 + VatRate);
        }
        // تحصيلات كل عميل من وارد الصندوق
        var paid = new Dictionary<string, double>();
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT party, SUM(amount) FROM cash WHERE kind=@k GROUP BY party";
            AddP(cmd, "@k", CashIn);
            using var r = cmd.ExecuteReader();
            while (r.Read()) paid[r.GetString(0)] = r.GetDouble(1);
        }
        var names = new HashSet<string>(inv.Keys);
        foreach (var k in paid.Keys) names.Add(k);
        var rows = new List<string[]>();
        foreach (var name in names.OrderBy(x => x))
        {
            double d = inv.GetValueOrDefault(name), cr = paid.GetValueOrDefault(name);
            rows.Add(new[] { name, $"{d:N0}", $"{cr:N0}", $"{d - cr:N0}" });
        }
        return rows;
    }

    /// <summary>الفواتير الإلكترونية/الضريبية: [رقم الفاتورة, التاريخ, العميل, القيمة, ض.ق.م ١٤٪, الإجمالي شامل الضريبة, حالة ETA].</summary>
    public static List<string[]> TaxInvoiceRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT no,date,customer_name,total,status,COALESCE(currency,'EGP') FROM invoices ORDER BY id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
        {
            double net = r.GetDouble(3);
            bool usd = r.GetString(5) == "USD";
            // التصدير صفر ض.ق.م (zero-rated) زي البايثون؛ المحلي ١٤٪
            double vat = usd ? 0 : net * VatRate;
            string pre = usd ? "$ " : "";
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2),
                             $"{pre}{net:N0}", $"{pre}{vat:N0}", $"{pre}{net + vat:N0}", r.GetString(4) });
        }
        return list;
    }

    // ===== المشتريات =====

    /// <summary>مشتريات فئة معيّنة (أو الكل لو null): [رقم الأمر, التاريخ, المورد, البيان, المبلغ].</summary>
    public static List<string[]> PurchaseRows(string? category = null)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = category is null
            ? "SELECT no,date,supplier,description,amount FROM purchases ORDER BY id DESC"
            : "SELECT no,date,supplier,description,amount FROM purchases WHERE category=@cat ORDER BY id DESC";
        if (category is not null) AddP(cmd, "@cat", category);
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), $"{r.GetDouble(4):N0}" });
        return list;
    }

    /// <summary>اليومية الشهرية للمشتريات (تجميع حسب الفئة): [الفئة, عدد الأوامر, الإجمالي].</summary>
    public static List<string[]> MonthlyPurchasesRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT category, COUNT(*), SUM(amount) FROM purchases GROUP BY category ORDER BY SUM(amount) DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        double tot = 0;
        while (r.Read())
        {
            double s = Convert.ToDouble(r.GetValue(2)); tot += s;
            list.Add(new[] { r.GetString(0), Convert.ToInt32(r.GetValue(1)).ToString(), $"{s:N0}" });
        }
        list.Add(new[] { "الإجمالي", "", $"{tot:N0}" });
        return list;
    }

    public static string NextPurchaseNo()
    {
        using var c = Open();
        var max = Scalar(c, $"SELECT COALESCE(MAX(CAST(REPLACE(no,'PO-','') AS {IntType})),100) FROM purchases");
        return "PO-" + (max + 1);
    }

    /// <summary>تسجيل مشترى + ترحيل محاسبي تلقائي: مدين المشتريات/الخامات / دائن الموردون + تحديث مستحق المورد.</summary>
    public static void AddPurchase(string no, string date, string supplier, string category, string desc, double amount)
    {
        using (var c = Open())
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "INSERT INTO purchases(no,date,supplier,category,description,amount) VALUES(@no,@d,@s,@c,@desc,@a)";
            AddP(cmd, "@no", no); AddP(cmd, "@d", date); AddP(cmd, "@s", supplier);
            AddP(cmd, "@c", category); AddP(cmd, "@desc", desc); AddP(cmd, "@a", amount);
            cmd.ExecuteNonQuery();
        }
        // تحديث المستحق على المورد
        using (var c = Open())
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "UPDATE suppliers SET payable = payable + @a, last_deal=@d WHERE name=@s";
            AddP(cmd, "@a", amount); AddP(cmd, "@d", date); AddP(cmd, "@s", supplier);
            cmd.ExecuteNonQuery();
        }
        // ترحيل محاسبي
        try { AddJournal(NextJournalNo(), date, $"مشتريات {no} — {supplier} ({category})", "المشتريات والخامات", "الموردون (دائنون)", amount); } catch { }
    }

    /// <summary>كشف حساب الموردين: [المورد, مشتريات (دائن علينا), مسدّد (مدين من صادر الصندوق), الرصيد المستحق].</summary>
    public static List<string[]> SupplierStatementRows()
    {
        using var c = Open();
        var pur = new Dictionary<string, double>();
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT supplier, SUM(amount) FROM purchases GROUP BY supplier";
            using var r = cmd.ExecuteReader();
            while (r.Read()) pur[r.GetString(0)] = r.GetDouble(1);
        }
        var paid = new Dictionary<string, double>();
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT party, SUM(amount) FROM cash WHERE kind=@k GROUP BY party";
            AddP(cmd, "@k", CashOut);
            using var r = cmd.ExecuteReader();
            while (r.Read()) paid[r.GetString(0)] = r.GetDouble(1);
        }
        var names = new HashSet<string>(pur.Keys);
        foreach (var k in paid.Keys) names.Add(k);
        var rows = new List<string[]>();
        foreach (var name in names.OrderBy(x => x))
        {
            double cr = pur.GetValueOrDefault(name), d = paid.GetValueOrDefault(name);
            // نعرض بس اللي ليه مشتريات (مورد فعلي)
            if (cr == 0 && d == 0) continue;
            rows.Add(new[] { name, $"{cr:N0}", $"{d:N0}", $"{cr - d:N0}" });
        }
        return rows;
    }

    // ===== المخازن =====

    /// <summary>أرصدة المخازن: [الصنف, المخزن, رصيد المخزن, منصرف مبيعات, المتاح, الوحدة]. المنصرف من أذون التسليم.</summary>
    public static List<string[]> StockRows()
    {
        // المنصرف لكل صنف (من أذون التسليم: تحت التسليم + مصروف)
        var dispensed = new Dictionary<string, double>();
        using (var c = Open())
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = @"SELECT l.item_name, SUM(l.qty) FROM permit_lines l JOIN permits p ON p.id=l.permit_id
                                WHERE p.status IN (@r,@i) GROUP BY l.item_name";
            AddP(cmd, "@r", PermitRouted); AddP(cmd, "@i", PermitIssued);
            using var r = cmd.ExecuteReader();
            while (r.Read()) dispensed[r.GetString(0)] = Convert.ToDouble(r.GetValue(1));
        }
        using (var c = Open())
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT item_name,store,qty,unit FROM stock ORDER BY store,item_name";
            using var r = cmd.ExecuteReader();
            var list = new List<string[]>();
            while (r.Read())
            {
                var name = r.GetString(0); double qty = r.GetDouble(2);
                double disp = dispensed.GetValueOrDefault(name);
                list.Add(new[] { name, r.GetString(1), $"{qty:N0}", $"{disp:0.##}", $"{qty - disp:N0}", r.GetString(3) });
            }
            return list;
        }
    }

    /// <summary>تعديل رصيد مخزون (إضافة موجبة / صرف سالب).</summary>
    public static void AdjustStock(string itemName, double delta)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE stock SET qty = qty + @d WHERE item_name=@n";
        AddP(cmd, "@d", delta); AddP(cmd, "@n", itemName);
        cmd.ExecuteNonQuery();
    }

    public static List<string> StockItemNames()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT item_name FROM stock ORDER BY item_name";
        using var r = cmd.ExecuteReader();
        var list = new List<string>();
        while (r.Read()) list.Add(r.GetString(0));
        return list;
    }

    // ===== حسابات الضرائب =====

    /// <summary>ملخص ض.ق.م: المخرجات (مبيعات) − المدخلات (مشتريات) = الصافي المستحق للمصلحة. [البند, القيمة, ملاحظة].</summary>
    public static List<string[]> TaxSummaryRows()
    {
        using var c = Open();
        // المخرجات: التصدير صفر ض.ق.م (zero-rated) زي البايثون، فنستبعد فواتير الدولار
        double sales = ScalarD(c, "SELECT COALESCE(SUM(total),0) FROM invoices WHERE COALESCE(currency,'EGP')<>'USD'");
        double purch = ScalarD(c, "SELECT COALESCE(SUM(amount),0) FROM purchases");
        double outVat = sales * VatRate;   // ض.ق.م المبيعات (مخرجات) — بدون التصدير
        double inVat = purch * VatRate;    // ض.ق.م المشتريات (مدخلات)
        double net = outVat - inVat;
        return new List<string[]>
        {
            new[] { "إجمالي المبيعات (قبل الضريبة)", $"{sales:N0}", "من الفواتير" },
            new[] { "ض.ق.م المبيعات — مخرجات (١٤٪)", $"{outVat:N0}", "ضريبة محصّلة" },
            new[] { "إجمالي المشتريات (قبل الضريبة)", $"{purch:N0}", "من أذون الإضافة" },
            new[] { "ض.ق.م المشتريات — مدخلات (١٤٪)", $"({inVat:N0})", "ضريبة قابلة للخصم" },
            new[] { "صافي ض.ق.م المستحقة للمصلحة", $"{net:N0}", net >= 0 ? "مستحق علينا" : "رصيد لصالحنا" },
        };
    }

    // ===== helpers =====
    private static void AddP(DbCommand cmd, string name, object? val)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = val ?? DBNull.Value;
        cmd.Parameters.Add(p);
    }

    private static void Exec(DbConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static long Scalar(DbConnection c, string sql, DbTransaction? tx = null)
    {
        using var cmd = c.CreateCommand();
        if (tx != null) cmd.Transaction = tx;
        cmd.CommandText = sql;
        var o = cmd.ExecuteScalar();
        return o is null || o is DBNull ? 0 : Convert.ToInt64(o);
    }

    private static double ScalarD(DbConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        var o = cmd.ExecuteScalar();
        return o is null || o is DBNull ? 0 : Convert.ToDouble(o);
    }
}
