using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.Data.SqlClient;

namespace VeneziaErp.Data;

/// <summary>
/// طبقة البيانات — مطابقة لـ sales/models.py جدول بجدول وعمود بعمود (الـ67 جدول).
/// تحويل الأنواع: String(n)/Text/UnicodeText → TEXT، Float → REAL، Integer → INTEGER،
/// Boolean → INTEGER (0/1)، Date/DateTime → TEXT (ISO)، ForeignKey → INTEGER.
/// الأساس اللي كل منطق البرنامج هيبني عليه — صفر اختراع، كله من البايثون.
/// </summary>
public static class Db
{
    private static string _dbPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                     "VeneziaErp", "venezia.db");

    public static void SetDbPath(string path) => _dbPath = path;
    /// <summary>مسار ملف القاعدة المحلي الحالي (SQLite) — لاستخدامه كاقتراح افتراضي في النقل/الدمج.</summary>
    public static string CurrentPath => _dbPath;
    /// <summary>وصف القاعدة المتصلة حاليًا للعرض (الوجهة في شاشة النقل/الدمج). مقابل db.describe في البايثون.</summary>
    public static string Describe() => _cfg.IsMssql
        ? $"SQL Server مركزي — السيرفر: {_cfg.Server} · القاعدة: {(string.IsNullOrWhiteSpace(_cfg.Database) ? "CeramicaVenezia" : _cfg.Database)}"
        : $"SQLite محلي — {_dbPath}";

    // ----- إعداد الاتصال: SQLite محلي (افتراضي) أو SQL Server مركزي حسب connection.json -----
    private static DbConfig _cfg = DbConfig.Load();
    /// <summary>هل الاتصال الحالي على SQL Server مركزي؟ (غير كده = SQLite محلي)</summary>
    public static bool IsMssql => _cfg.IsMssql;
    /// <summary>للاختبار: يشاور على سيرفر معيّن من غير ملف الإعداد.</summary>
    public static void Use(DbConfig cfg) => _cfg = cfg;
    /// <summary>جملة إرجاع آخر id اتعمل — بتفرق بين SQLite و SQL Server.</summary>
    internal static string LastIdSql() => _cfg.IsMssql ? " SELECT CAST(SCOPE_IDENTITY() AS BIGINT);" : " SELECT last_insert_rowid();";

    public static DbConnection Open()
    {
        if (_cfg.IsMssql)
        {
            var sc = new MsConn(_cfg.SqlConnectionString());
            sc.Open();
            return sc;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);
        var c = new SqliteConnection($"Data Source={_dbPath}");
        c.Open();
        using (var pragma = c.CreateCommand()) { pragma.CommandText = "PRAGMA foreign_keys=ON;"; pragma.ExecuteNonQuery(); }
        return c;
    }

    public static void Init() { InitTables(); FixNames(); }
    /// <summary>أسماء مؤثرات كانت مكتوبة غلط (موافقة المستخدم 1-1-2027) — بتتصلّح في المتسجل كمان.</summary>
    static void FixNames()
    {
        try { using var c = Open(); foreach (var (a, b) in new[] { ("بدل إصابي", "بدل إصابة"), ("يوم مجموعة الأجر", "يوم مدفوع الأجر") }) { using var q = c.CreateCommand(); q.CommandText = $"UPDATE employee_effects SET effect=N'{b}' WHERE effect=N'{a}'"; if (!_cfg.IsMssql) q.CommandText = q.CommandText.Replace("N'", "'"); q.ExecuteNonQuery(); } } catch (DbException) { }
    }
    static void InitTables()
    {
        if (_cfg.IsMssql) { InitMssql(); return; }
        using var c = Open();
        foreach (var ddl in Schema())
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = ddl;
            cmd.ExecuteNonQuery();
        }
        // أعمدة اتضافت بعد كده: قاعدة اتعملت بإصدار أقدم
        foreach (var (t, col) in NewCols) { using var q = c.CreateCommand(); q.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{t}') WHERE name='{col}'"; if (Convert.ToInt64(q.ExecuteScalar()) > 0) continue; using var a = c.CreateCommand(); a.CommandText = $"ALTER TABLE {t} ADD COLUMN {col} NVARCHAR(200) NOT NULL DEFAULT ''"; a.ExecuteNonQuery(); }
        foreach (var (t, col) in NewDates) { using var q = c.CreateCommand(); q.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{t}') WHERE name='{col}'"; if (Convert.ToInt64(q.ExecuteScalar()) > 0) continue; using var a = c.CreateCommand(); a.CommandText = $"ALTER TABLE {t} ADD COLUMN {col} TEXT"; a.ExecuteNonQuery(); }
    }

    /// <summary>
    /// إنشاء الجداول في SQL Server لو مش موجودة — من نص مولّد من models.py (نفس سكيمة الويب بالظبط).
    /// السي شارب مستقل بذاته: لو اشتغل لوحده يعمل الجداول، ولو مع الويب الاتنين على نفس الجداول (IF NOT EXISTS).
    /// </summary>
    static readonly (string T, string C)[] NewCols = { ("routing_lines", "est_notes"), ("employees", "notes"), ("eta_send_log", "customer"), ("eta_send_log", "uuid"), ("eta_send_log", "file_name"), ("eta_send_log", "by_user"), ("eta_send_log", "err"), ("eta_send_log", "company") };
    /// <summary>أعمدة تاريخ اتضافت بعد كده (بتقبل الفاضي).</summary>
    static readonly (string T, string C)[] NewDates = { ("employees", "insurance_date") };
    static void InitMssql()
    {
        using var c = Open();
        var path = SeedFile("schema_mssql.sql");
        if (path == null) return;   // مش لاقي ملف السكيمة → نفترض إن الويب عملها
        var sql = File.ReadAllText(path);
        foreach (var stmt in sql.Split(new[] { "--GO--" }, StringSplitOptions.RemoveEmptyEntries))
        {
            var s = stmt.Trim();
            if (s.Length == 0) continue;
            using var cmd = c.CreateCommand();
            cmd.CommandText = s;
            cmd.ExecuteNonQuery();
        }
        foreach (var (t, col) in NewCols) { using var a = c.CreateCommand(); a.CommandText = $"IF COL_LENGTH('{t}','{col}') IS NULL ALTER TABLE {t} ADD {col} NVARCHAR(200) NOT NULL CONSTRAINT DF_{t}_{col} DEFAULT N''"; a.ExecuteNonQuery(); }
        foreach (var (t, col) in NewDates) { using var a = c.CreateCommand(); a.CommandText = $"IF COL_LENGTH('{t}','{col}') IS NULL ALTER TABLE {t} ADD {col} DATETIME NULL"; a.ExecuteNonQuery(); }
        // أي عمود إجباري من غير قيمة افتراضية ياخد واحدة (فاضي/صفر/دلوقتي) — إضافة بس، مابتغيّرش بيانات ولا بتأثر على البايثون
        using var df = c.CreateCommand(); df.CommandText = @"DECLARE @q NVARCHAR(MAX)=N''; SELECT @q=@q+N'ALTER TABLE '+QUOTENAME(t.name)+N' ADD DEFAULT '+CASE WHEN y.name IN('nvarchar','varchar','ntext','nchar') THEN N'(N'''')' WHEN y.name IN('date','datetime','datetime2') THEN N'(GETDATE())' ELSE N'(0)' END+N' FOR '+QUOTENAME(k.name)+N';'
            FROM sys.columns k JOIN sys.tables t ON t.object_id=k.object_id JOIN sys.types y ON y.user_type_id=k.user_type_id WHERE k.is_nullable=0 AND k.is_identity=0 AND k.default_object_id=0 AND NOT EXISTS(SELECT 1 FROM sys.index_columns ic JOIN sys.indexes i ON i.object_id=ic.object_id AND i.index_id=ic.index_id WHERE i.is_primary_key=1 AND ic.object_id=k.object_id AND ic.column_id=k.column_id); EXEC sp_executesql @q;";
        try { df.ExecuteNonQuery(); } catch (DbException) { /* المستخدم مالوش صلاحية ALTER — البرنامج بيكمّل */ }
    }

    /// <summary>عدد الجداول اللي اتعملت فعلاً في قاعدة البيانات.</summary>
    public static int TableCount()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = _cfg.IsMssql
            ? "SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE='BASE TABLE'"
            : "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    // ================================================================= الـ67 جدول (مطابقة models.py)
    public static IEnumerable<string> Schema()
    {
        // ---- الإعدادات والمستخدمين ----
        yield return @"CREATE TABLE IF NOT EXISTS settings(
            key TEXT PRIMARY KEY, value TEXT DEFAULT '');";

        yield return @"CREATE TABLE IF NOT EXISTS users(
            id INTEGER PRIMARY KEY, username TEXT UNIQUE, full_name TEXT DEFAULT '', pw_hash TEXT,
            is_admin INTEGER DEFAULT 0, perms TEXT DEFAULT '', screen_perms TEXT DEFAULT '',
            active INTEGER DEFAULT 1, created_at TEXT, review_shifts TEXT DEFAULT '', email TEXT DEFAULT '',
            job_title TEXT DEFAULT '', inv_scope TEXT DEFAULT 'both', photo TEXT DEFAULT '');";

        // ---- المبيعات والمخازن ----
        yield return @"CREATE TABLE IF NOT EXISTS warehouses(
            id INTEGER PRIMARY KEY, name TEXT UNIQUE, active INTEGER DEFAULT 1, kind TEXT DEFAULT '', sort INTEGER DEFAULT 0);";

        yield return @"CREATE TABLE IF NOT EXISTS customers(
            id INTEGER PRIMARY KEY, name TEXT, tax_id TEXT DEFAULT '', receiver_type TEXT DEFAULT 'P',
            extra TEXT DEFAULT '', governorate TEXT DEFAULT '', address TEXT DEFAULT '', phone TEXT DEFAULT '',
            notes TEXT DEFAULT '', active INTEGER DEFAULT 1, credit_limit REAL DEFAULT 0, nickname TEXT DEFAULT '',
            old_code TEXT DEFAULT '', since TEXT DEFAULT '', kind TEXT DEFAULT 'local', country TEXT DEFAULT '',
            country_code TEXT DEFAULT '');";

        yield return @"CREATE TABLE IF NOT EXISTS items(
            id INTEGER PRIMARY KEY, extra TEXT DEFAULT '', code TEXT UNIQUE, gs1 TEXT DEFAULT '', name TEXT DEFAULT '',
            size TEXT DEFAULT '', category TEXT DEFAULT '', kind TEXT DEFAULT '', sorting TEXT DEFAULT '',
            pricing_spec TEXT DEFAULT '', color TEXT DEFAULT '', tiles_per_box REAL DEFAULT 0, meters_per_box REAL DEFAULT 0,
            price REAL DEFAULT 0, active INTEGER DEFAULT 1, added_at TEXT DEFAULT '', price_usd REAL DEFAULT 0,
            min_stock REAL DEFAULT 0, cost REAL DEFAULT 0, barcode TEXT DEFAULT '');";

        yield return @"CREATE TABLE IF NOT EXISTS invoices(
            id INTEGER PRIMARY KEY, number TEXT UNIQUE, date TEXT, customer_id INTEGER, warehouse_id INTEGER,
            payment TEXT DEFAULT 'آجل', status TEXT DEFAULT 'مسودة', notes TEXT DEFAULT '', subtotal REAL DEFAULT 0,
            discount REAL DEFAULT 0, vat REAL DEFAULT 0, total REAL DEFAULT 0, created_by TEXT DEFAULT '', created_at TEXT,
            kind TEXT DEFAULT 'sale', ref_invoice_id INTEGER, eta_status TEXT DEFAULT '', eta_uuid TEXT DEFAULT '',
            eta_submission TEXT DEFAULT '', eta_error TEXT DEFAULT '', eta_env TEXT DEFAULT '', eta_sent_at TEXT,
            delivery_id INTEGER, channel TEXT DEFAULT 'local', currency TEXT DEFAULT 'EGP', rate REAL DEFAULT 1);";

        yield return @"CREATE TABLE IF NOT EXISTS invoice_lines(
            id INTEGER PRIMARY KEY, invoice_id INTEGER, line_no INTEGER DEFAULT 1, item_id INTEGER, code TEXT DEFAULT '',
            gs1 TEXT DEFAULT '', description TEXT DEFAULT '', size TEXT DEFAULT '', sorting TEXT DEFAULT '', color TEXT DEFAULT '',
            tone TEXT DEFAULT '', boxes REAL DEFAULT 0, qty REAL DEFAULT 0, unit_price REAL DEFAULT 0, discount_pct REAL DEFAULT 0,
            net REAL DEFAULT 0, vat_rate REAL DEFAULT 14, vat REAL DEFAULT 0, total REAL DEFAULT 0);";

        yield return @"CREATE TABLE IF NOT EXISTS stock_moves(
            id INTEGER PRIMARY KEY, date TEXT, item_id INTEGER, warehouse_id INTEGER, qty REAL DEFAULT 0, boxes REAL DEFAULT 0,
            kind TEXT DEFAULT '', invoice_id INTEGER, notes TEXT DEFAULT '', supplier TEXT DEFAULT '', ref_no TEXT DEFAULT '',
            unit_cost REAL DEFAULT 0, created_by TEXT DEFAULT '', created_at TEXT);";

        // ---- الدورة المستندية ----
        yield return @"CREATE TABLE IF NOT EXISTS permits(
            id INTEGER PRIMARY KEY, number TEXT UNIQUE, date TEXT, customer_id INTEGER, channel TEXT DEFAULT 'local',
            payment TEXT DEFAULT 'آجل', sale_type TEXT DEFAULT 'بيع عادي', extra TEXT DEFAULT '', currency TEXT DEFAULT 'EGP',
            rate REAL DEFAULT 1, status TEXT DEFAULT 'مسودة', notes TEXT DEFAULT '', subtotal REAL DEFAULT 0, discount REAL DEFAULT 0,
            vat REAL DEFAULT 0, total REAL DEFAULT 0, boxes REAL DEFAULT 0, meters REAL DEFAULT 0, created_by TEXT DEFAULT '',
            created_at TEXT, submitted_at TEXT, approved_by TEXT DEFAULT '', approved_at TEXT, reject_reason TEXT DEFAULT '',
            wh_released INTEGER DEFAULT 0, released_by TEXT DEFAULT '', released_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS permit_lines(
            id INTEGER PRIMARY KEY, permit_id INTEGER, line_no INTEGER DEFAULT 1, item_id INTEGER, code TEXT DEFAULT '',
            description TEXT DEFAULT '', size TEXT DEFAULT '', sorting TEXT DEFAULT '', color TEXT DEFAULT '', tone TEXT DEFAULT '',
            m_per_box REAL DEFAULT 0, boxes REAL DEFAULT 0, qty REAL DEFAULT 0, unit_price REAL DEFAULT 0, discount_pct REAL DEFAULT 0,
            net REAL DEFAULT 0, vat_rate REAL DEFAULT 14, vat REAL DEFAULT 0, total REAL DEFAULT 0,
            delivered_boxes REAL DEFAULT 0, delivered_qty REAL DEFAULT 0);";

        yield return @"CREATE TABLE IF NOT EXISTS deliveries(
            id INTEGER PRIMARY KEY, number TEXT UNIQUE, cp_number TEXT DEFAULT '', permit_id INTEGER, customer_id INTEGER,
            warehouse_id INTEGER, date TEXT, car TEXT DEFAULT '', driver TEXT DEFAULT '', driver_phone TEXT DEFAULT '',
            trailer TEXT DEFAULT '', rep TEXT DEFAULT '', country TEXT DEFAULT '', container TEXT DEFAULT '',
            port_loading TEXT DEFAULT '', port_discharge TEXT DEFAULT '', net_weight TEXT DEFAULT '', gross_weight TEXT DEFAULT '',
            stands TEXT DEFAULT '', pallets TEXT DEFAULT '', notes TEXT DEFAULT '', status TEXT DEFAULT 'بانتظار الخروج',
            subtotal REAL DEFAULT 0, discount REAL DEFAULT 0, vat REAL DEFAULT 0, total REAL DEFAULT 0, boxes REAL DEFAULT 0,
            meters REAL DEFAULT 0, created_by TEXT DEFAULT '', created_at TEXT, exit_by TEXT DEFAULT '', exit_at TEXT,
            reviewed_by TEXT DEFAULT '', reviewed_at TEXT, review_notes TEXT DEFAULT '', invoice_id INTEGER);";

        yield return @"CREATE TABLE IF NOT EXISTS delivery_lines(
            id INTEGER PRIMARY KEY, delivery_id INTEGER, permit_line_id INTEGER, line_no INTEGER DEFAULT 1, item_id INTEGER,
            code TEXT DEFAULT '', description TEXT DEFAULT '', size TEXT DEFAULT '', sorting TEXT DEFAULT '', color TEXT DEFAULT '',
            tone TEXT DEFAULT '', m_per_box REAL DEFAULT 0, boxes REAL DEFAULT 0, qty REAL DEFAULT 0, unit_price REAL DEFAULT 0,
            discount_pct REAL DEFAULT 0, net REAL DEFAULT 0, vat_rate REAL DEFAULT 14, vat REAL DEFAULT 0, total REAL DEFAULT 0);";

        yield return @"CREATE TABLE IF NOT EXISTS price_log(
            id INTEGER PRIMARY KEY, at TEXT, batch TEXT DEFAULT '', item_id INTEGER, code TEXT DEFAULT '', name TEXT DEFAULT '',
            old_price REAL DEFAULT 0, new_price REAL DEFAULT 0, method TEXT DEFAULT '', user TEXT DEFAULT '');";

        yield return @"CREATE TABLE IF NOT EXISTS item_changes(
            id INTEGER PRIMARY KEY, at TEXT, item_id INTEGER, code TEXT DEFAULT '', name TEXT DEFAULT '', side TEXT DEFAULT '', action TEXT DEFAULT '',
            field TEXT DEFAULT '', old_value TEXT DEFAULT '', new_value TEXT DEFAULT '', user TEXT DEFAULT '');";
        yield return @"CREATE TABLE IF NOT EXISTS customer_changes(
            id INTEGER PRIMARY KEY, at TEXT, customer_id INTEGER, name TEXT DEFAULT '', action TEXT DEFAULT '', field TEXT DEFAULT '',
            old_value TEXT DEFAULT '', new_value TEXT DEFAULT '', user TEXT DEFAULT '');";
        yield return @"CREATE TABLE IF NOT EXISTS purchase_requests(
            id INTEGER PRIMARY KEY, number TEXT UNIQUE, date TEXT, dept TEXT DEFAULT '', requester TEXT DEFAULT '', wh TEXT DEFAULT '', notes TEXT DEFAULT '',
            status TEXT DEFAULT '', done_ref TEXT DEFAULT '', reason TEXT DEFAULT '', user TEXT DEFAULT '', at TEXT);";
        yield return @"CREATE TABLE IF NOT EXISTS purchase_request_lines(
            id INTEGER PRIMARY KEY, request_id INTEGER, code TEXT DEFAULT '', name TEXT DEFAULT '', unit TEXT DEFAULT '', stock REAL DEFAULT 0, qty REAL DEFAULT 0, notes TEXT DEFAULT '');";
        yield return @"CREATE TABLE IF NOT EXISTS paytax_lines(
            id INTEGER PRIMARY KEY, year INTEGER, month INTEGER, code TEXT DEFAULT '', name TEXT DEFAULT '', national_id TEXT DEFAULT '', mobile TEXT DEFAULT '', ins_job TEXT DEFAULT '',
            company TEXT DEFAULT '', ins_no TEXT DEFAULT '', ins_date TEXT DEFAULT '', base REAL DEFAULT 0, allowances REAL DEFAULT 0, increments REAL DEFAULT 0, emp_share REAL DEFAULT 0,
            exemption REAL DEFAULT 0, manual INTEGER DEFAULT 0, by_user TEXT DEFAULT '', at TEXT, UNIQUE(year,month,code));";
        yield return @"CREATE TABLE IF NOT EXISTS daily_balances(
            id INTEGER PRIMARY KEY, date TEXT, warehouse_id INTEGER, item_id INTEGER, boxes REAL DEFAULT 0, qty REAL DEFAULT 0, by_user TEXT DEFAULT '', at TEXT, UNIQUE(date,warehouse_id,item_id));";
        yield return @"CREATE TABLE IF NOT EXISTS qty_requests(
            id INTEGER PRIMARY KEY, at TEXT, delivery_id INTEGER, delivery_line_id INTEGER, code TEXT DEFAULT '', name TEXT DEFAULT '',
            old_boxes REAL DEFAULT 0, new_boxes REAL DEFAULT 0, reason TEXT DEFAULT '', user TEXT DEFAULT '', status TEXT DEFAULT '', decided_by TEXT DEFAULT '', decided_at TEXT,
            place TEXT DEFAULT '', mgr TEXT DEFAULT '', mgr_by TEXT DEFAULT '', mgr_at TEXT, note TEXT DEFAULT '', seen INTEGER DEFAULT 0);";
        yield return @"CREATE TABLE IF NOT EXISTS transfer_requests(
            id INTEGER PRIMARY KEY, number TEXT DEFAULT '', at TEXT, from_id INTEGER, to_id INTEGER, notes TEXT DEFAULT '', user TEXT DEFAULT '', status TEXT DEFAULT '',
            loc TEXT DEFAULT '', loc_by TEXT DEFAULT '', loc_at TEXT, exp TEXT DEFAULT '', exp_by TEXT DEFAULT '', exp_at TEXT, reason TEXT DEFAULT '', done_at TEXT, seen INTEGER DEFAULT 0);";
        yield return @"CREATE TABLE IF NOT EXISTS transfer_lines(
            id INTEGER PRIMARY KEY, request_id INTEGER, item_id INTEGER, code TEXT DEFAULT '', name TEXT DEFAULT '', boxes REAL DEFAULT 0, qty REAL DEFAULT 0, from_before REAL DEFAULT 0, to_before REAL DEFAULT 0);";
        yield return @"CREATE TABLE IF NOT EXISTS account_nodes(
            id INTEGER PRIMARY KEY, name TEXT DEFAULT '', kind TEXT DEFAULT 'main', parent_id INTEGER, active INTEGER DEFAULT 1,
            sort INTEGER DEFAULT 0);";

        yield return @"CREATE TABLE IF NOT EXISTS eta_send_log(
            id INTEGER PRIMARY KEY, number TEXT DEFAULT '', kind TEXT DEFAULT 'local', env TEXT DEFAULT '', status TEXT DEFAULT '',
            total REAL DEFAULT 0, source TEXT DEFAULT 'app', sent_at TEXT, day TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS archive_deliveries(
            id INTEGER PRIMARY KEY, number TEXT DEFAULT '', ref TEXT DEFAULT '', customer TEXT DEFAULT '', governorate TEXT DEFAULT '',
            date TEXT, boxes REAL DEFAULT 0, meters REAL DEFAULT 0, before_tax REAL DEFAULT 0, total REAL DEFAULT 0,
            exit_status TEXT DEFAULT '', responsible TEXT DEFAULT '');";

        yield return @"CREATE TABLE IF NOT EXISTS import_log(
            id INTEGER PRIMARY KEY, at TEXT, username TEXT DEFAULT '', page TEXT DEFAULT '', file_name TEXT DEFAULT '',
            added INTEGER DEFAULT 0, updated INTEGER DEFAULT 0, computer TEXT DEFAULT '', win_user TEXT DEFAULT '', ip TEXT DEFAULT '',
            result TEXT DEFAULT '', note TEXT DEFAULT '');";

        // ---- الموردين والمشتريات ----
        yield return @"CREATE TABLE IF NOT EXISTS suppliers(
            id INTEGER PRIMARY KEY, extra TEXT DEFAULT '', code TEXT DEFAULT '', name TEXT DEFAULT '', phone TEXT DEFAULT '',
            contact TEXT DEFAULT '', tax_id TEXT DEFAULT '', reg_no TEXT DEFAULT '', category TEXT DEFAULT '', activity TEXT DEFAULT '',
            governorate TEXT DEFAULT '', address TEXT DEFAULT '', opening REAL DEFAULT 0, notes TEXT DEFAULT '', active INTEGER DEFAULT 1,
            created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS purchases(
            id INTEGER PRIMARY KEY, extra TEXT DEFAULT '', number TEXT DEFAULT '', date TEXT, supplier_id INTEGER, warehouse_id INTEGER,
            ref TEXT DEFAULT '', total REAL DEFAULT 0, kind TEXT DEFAULT '', deal_type TEXT DEFAULT '', supplier_tax TEXT DEFAULT '',
            before_tax REAL DEFAULT 0, vat_rate REAL DEFAULT 0, vat REAL DEFAULT 0, wht_rate REAL DEFAULT 0, wht REAL DEFAULT 0,
            notes TEXT DEFAULT '', status TEXT DEFAULT '', cancel_reason TEXT DEFAULT '', created_by TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS purchase_lines(
            id INTEGER PRIMARY KEY, purchase_id INTEGER, item_id INTEGER, code TEXT DEFAULT '', description TEXT DEFAULT '',
            boxes REAL DEFAULT 0, qty REAL DEFAULT 0, unit_cost REAL DEFAULT 0, total REAL DEFAULT 0);";

        yield return @"CREATE TABLE IF NOT EXISTS supplier_payments(
            id INTEGER PRIMARY KEY, number TEXT DEFAULT '', date TEXT, supplier_id INTEGER, amount REAL DEFAULT 0, method TEXT DEFAULT '',
            ref TEXT DEFAULT '', notes TEXT DEFAULT '', status TEXT DEFAULT '', cancel_reason TEXT DEFAULT '', created_by TEXT DEFAULT '',
            created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS expenses(
            id INTEGER PRIMARY KEY, extra TEXT DEFAULT '', number TEXT DEFAULT '', date TEXT, category TEXT DEFAULT '', amount REAL DEFAULT 0,
            method TEXT DEFAULT '', account TEXT DEFAULT '', ref TEXT DEFAULT '', notes TEXT DEFAULT '', status TEXT DEFAULT '',
            cancel_reason TEXT DEFAULT '', created_by TEXT DEFAULT '', created_at TEXT, approved INTEGER DEFAULT 0, approved_by TEXT DEFAULT '',
            approved_at TEXT, print_count INTEGER DEFAULT 0, deleted INTEGER DEFAULT 0, deleted_by TEXT DEFAULT '', deleted_at TEXT,
            delete_reason TEXT DEFAULT '', edit_unlocked INTEGER DEFAULT 0, edit_unlocked_by TEXT DEFAULT '');";

        yield return @"CREATE TABLE IF NOT EXISTS cash_moves(
            id INTEGER PRIMARY KEY, extra TEXT DEFAULT '', number TEXT DEFAULT '', date TEXT, direction TEXT DEFAULT '', amount REAL DEFAULT 0,
            reason TEXT DEFAULT '', account TEXT DEFAULT '', ref TEXT DEFAULT '', status TEXT DEFAULT '', created_by TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS bank_moves(
            id INTEGER PRIMARY KEY, number TEXT DEFAULT '', date TEXT, bank TEXT DEFAULT '', direction TEXT DEFAULT '', amount REAL DEFAULT 0,
            account_no TEXT DEFAULT '', ref TEXT DEFAULT '', cash_move_number TEXT DEFAULT '', notes TEXT DEFAULT '', created_by TEXT DEFAULT '',
            created_at TEXT);";

        // ---- قطع الغيار ----
        yield return @"CREATE TABLE IF NOT EXISTS spare_parts(
            id INTEGER PRIMARY KEY, extra TEXT DEFAULT '', code TEXT DEFAULT '', name TEXT DEFAULT '', unit TEXT DEFAULT '',
            category TEXT DEFAULT '', location TEXT DEFAULT '', min_stock REAL DEFAULT 0, cost REAL DEFAULT 0, opening REAL DEFAULT 0,
            notes TEXT DEFAULT '', active INTEGER DEFAULT 1, created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS spare_part_moves(
            id INTEGER PRIMARY KEY, number TEXT DEFAULT '', date TEXT, part_id INTEGER, direction TEXT DEFAULT '', qty REAL DEFAULT 0,
            cost REAL DEFAULT 0, supplier TEXT DEFAULT '', recipient TEXT DEFAULT '', ref TEXT DEFAULT '', reason TEXT DEFAULT '',
            created_by TEXT DEFAULT '', created_at TEXT);";

        // ---- المحاسبة ----
        yield return @"CREATE TABLE IF NOT EXISTS routing_lines(
            id INTEGER PRIMARY KEY, doc_type TEXT DEFAULT '', doc_id INTEGER, main_account TEXT DEFAULT '', sub_account TEXT DEFAULT '',
            amount REAL DEFAULT 0, discount REAL DEFAULT 0, net REAL DEFAULT 0, notes TEXT DEFAULT '', est_notes TEXT DEFAULT '', sort INTEGER DEFAULT 0);";

        yield return @"CREATE TABLE IF NOT EXISTS journal_entries(
            id INTEGER PRIMARY KEY, number TEXT DEFAULT '', date TEXT, description TEXT DEFAULT '', status TEXT DEFAULT '',
            cancel_reason TEXT DEFAULT '', created_by TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS journal_lines(
            id INTEGER PRIMARY KEY, entry_id INTEGER, account TEXT DEFAULT '', sub TEXT DEFAULT '', debit REAL DEFAULT 0,
            credit REAL DEFAULT 0, notes TEXT DEFAULT '', sort INTEGER DEFAULT 0);";

        yield return @"CREATE TABLE IF NOT EXISTS fixed_assets(
            id INTEGER PRIMARY KEY, number TEXT DEFAULT '', name TEXT DEFAULT '', category TEXT DEFAULT '', cost REAL DEFAULT 0,
            salvage REAL DEFAULT 0, life_years INTEGER DEFAULT 0, purchase_date TEXT, method TEXT DEFAULT '', status TEXT DEFAULT '',
            notes TEXT DEFAULT '', created_by TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS payments(
            id INTEGER PRIMARY KEY, extra TEXT DEFAULT '', number TEXT DEFAULT '', date TEXT, customer_id INTEGER, amount REAL DEFAULT 0,
            currency TEXT DEFAULT '', method TEXT DEFAULT '', ref TEXT DEFAULT '', bank TEXT DEFAULT '', account TEXT DEFAULT '',
            due_date TEXT, notes TEXT DEFAULT '', status TEXT DEFAULT '', cancel_reason TEXT DEFAULT '', check_state TEXT DEFAULT '',
            created_by TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS audit_log(
            id INTEGER PRIMARY KEY, at TEXT, username TEXT DEFAULT '', action TEXT DEFAULT '', target TEXT DEFAULT '',
            details TEXT DEFAULT '', result TEXT DEFAULT '', computer TEXT DEFAULT '', ip TEXT DEFAULT '');";

        yield return @"CREATE TABLE IF NOT EXISTS export_price_rules(
            id INTEGER PRIMARY KEY, sizes TEXT DEFAULT '', spec TEXT DEFAULT '', label TEXT DEFAULT '', first REAL DEFAULT 0,
            second REAL DEFAULT 0, sort_order INTEGER DEFAULT 0);";

        yield return @"CREATE TABLE IF NOT EXISTS trash(
            id INTEGER PRIMARY KEY, at TEXT, username TEXT DEFAULT '', mode TEXT DEFAULT '', section TEXT DEFAULT '', kind TEXT DEFAULT '', title TEXT DEFAULT '',
            reason TEXT DEFAULT '', table_name TEXT DEFAULT '', row_id INTEGER DEFAULT 0, payload TEXT DEFAULT '', old INTEGER DEFAULT 0, restored_at TEXT, restored_by TEXT DEFAULT '');";

        yield return @"CREATE TABLE IF NOT EXISTS exchange_rates(
            id INTEGER PRIMARY KEY, currency TEXT DEFAULT 'USD', rate REAL DEFAULT 0, date TEXT, by TEXT DEFAULT '', at TEXT,
            source TEXT DEFAULT '');";

        yield return @"CREATE TABLE IF NOT EXISTS withhold_lines(
            id INTEGER PRIMARY KEY, period TEXT DEFAULT '', date TEXT, name TEXT DEFAULT '', tax_no TEXT DEFAULT '',
            deal_type TEXT DEFAULT '', base REAL DEFAULT 0, rate REAL DEFAULT 0, amount REAL DEFAULT 0, ref TEXT DEFAULT '',
            notes TEXT DEFAULT '', status TEXT DEFAULT '', cancel_reason TEXT DEFAULT '', created_by TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS chat_messages(
            id INTEGER PRIMARY KEY, sender_id INTEGER, recipient_id INTEGER, body TEXT DEFAULT '', created_at TEXT, read_at TEXT);";

        // ---- الموارد البشرية ----
        yield return @"CREATE TABLE IF NOT EXISTS employees(
            id INTEGER PRIMARY KEY, extra TEXT DEFAULT '', code TEXT DEFAULT '', name TEXT DEFAULT '', factory TEXT DEFAULT '',
            form_emp TEXT DEFAULT '', sub_form_emp TEXT DEFAULT '', job TEXT DEFAULT '', hire_date TEXT, hire_date_old TEXT,
            leave_date TEXT, national_id TEXT DEFAULT '', insurance_no TEXT DEFAULT '', insurance_job TEXT DEFAULT '', insurance_date TEXT,
            education TEXT DEFAULT '', marital TEXT DEFAULT '', address TEXT DEFAULT '', box_no TEXT DEFAULT '', phone TEXT DEFAULT '',
            mobile TEXT DEFAULT '', specialty TEXT DEFAULT '', card_code TEXT DEFAULT '', contract TEXT DEFAULT '', contract_end TEXT,
            shift TEXT DEFAULT '', status TEXT DEFAULT '', status_note TEXT DEFAULT '', photo TEXT DEFAULT '',
            managers_gate INTEGER DEFAULT 0, leave_blocked INTEGER DEFAULT 0, pay_method TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS employee_effects(
            id INTEGER PRIMARY KEY, employee_id INTEGER, date TEXT, effect TEXT DEFAULT '', shift TEXT DEFAULT '',
            late_minutes INTEGER DEFAULT 0, log_in TEXT DEFAULT '', out_time TEXT DEFAULT '', note TEXT DEFAULT '', extra TEXT DEFAULT '',
            created_by TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS employee_balances(
            id INTEGER PRIMARY KEY, employee_id INTEGER, annual_total REAL DEFAULT 0, casual_total REAL DEFAULT 0, year INTEGER DEFAULT 0,
            updated_at TEXT);";

        // رصيد الإجازات لكل سنة لوحدها (2025 و 2026 و 2027…) — employee_balances فيها آخر سنة بس
        yield return @"CREATE TABLE IF NOT EXISTS leave_years(
            id INTEGER PRIMARY KEY, employee_id INTEGER, year INTEGER DEFAULT 0, annual REAL DEFAULT 0, casual REAL DEFAULT 0,
            carry INTEGER DEFAULT 0, used_a REAL DEFAULT 0, used_c REAL DEFAULT 0, updated_at TEXT);";
        yield return "CREATE INDEX IF NOT EXISTS ix_leave_years_emp ON leave_years(employee_id);";

        yield return @"CREATE TABLE IF NOT EXISTS employee_salaries(
            id INTEGER PRIMARY KEY, employee_id INTEGER, shamel REAL DEFAULT 0, adaa REAL DEFAULT 0, arbah REAL DEFAULT 0,
            tamayoz REAL DEFAULT 0, taqyeem REAL DEFAULT 0, shahri REAL DEFAULT 0, tamayoz1 REAL DEFAULT 0, tamayoz2 REAL DEFAULT 0,
            tamayoz3 REAL DEFAULT 0, tamayoz20 REAL DEFAULT 0, extra TEXT DEFAULT '', locked INTEGER DEFAULT 0, created_by TEXT DEFAULT '',
            updated_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS salary_edit_logs(
            id INTEGER PRIMARY KEY, employee_id INTEGER, emp_code TEXT DEFAULT '', emp_name TEXT DEFAULT '', field TEXT DEFAULT '',
            old_value REAL DEFAULT 0, new_value REAL DEFAULT 0, by_user TEXT DEFAULT '', seen INTEGER DEFAULT 0, created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS salary_edit_permits(
            id INTEGER PRIMARY KEY, employee_id INTEGER, emp_code TEXT DEFAULT '', requested_by TEXT DEFAULT '', reason TEXT DEFAULT '',
            status TEXT DEFAULT '', approved_by TEXT DEFAULT '', created_at TEXT, approved_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS cashbox_receipts(
            id INTEGER PRIMARY KEY, employee_id INTEGER, code TEXT DEFAULT '', name TEXT DEFAULT '', dept TEXT DEFAULT '',
            amount REAL DEFAULT 0, reason TEXT DEFAULT '', note TEXT DEFAULT '', seq INTEGER DEFAULT 0, created_by TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS income_fields(
            id INTEGER PRIMARY KEY, key TEXT DEFAULT '', label TEXT DEFAULT '', grp TEXT DEFAULT '', ord INTEGER DEFAULT 0,
            active INTEGER DEFAULT 1, builtin INTEGER DEFAULT 0);";

        yield return @"CREATE TABLE IF NOT EXISTS employee_income_values(
            id INTEGER PRIMARY KEY, employee_id INTEGER, field_key TEXT DEFAULT '', value REAL DEFAULT 0);";

        yield return @"CREATE TABLE IF NOT EXISTS leave_reconciles(
            id INTEGER PRIMARY KEY, employee_id INTEGER, emp_code TEXT DEFAULT '', emp_name TEXT DEFAULT '', dept TEXT DEFAULT '',
            year INTEGER DEFAULT 0, annual REAL DEFAULT 0, casual REAL DEFAULT 0, note TEXT DEFAULT '', by_user TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS warnings(
            id INTEGER PRIMARY KEY, extra TEXT DEFAULT '', employee_id INTEGER, emp_code TEXT DEFAULT '', emp_name TEXT DEFAULT '',
            dept TEXT DEFAULT '', factory TEXT DEFAULT '', kind TEXT DEFAULT '', reason TEXT DEFAULT '', date TEXT, penalty TEXT DEFAULT '',
            by_user TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS certificates(
            id INTEGER PRIMARY KEY, extra TEXT DEFAULT '', employee_id INTEGER, emp_code TEXT DEFAULT '', emp_name TEXT DEFAULT '',
            dept TEXT DEFAULT '', kind TEXT DEFAULT '', to_whom TEXT DEFAULT '', date TEXT, by_user TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS card_swipes(
            id INTEGER PRIMARY KEY, card_code TEXT DEFAULT '', employee_id INTEGER, station TEXT DEFAULT '', shift TEXT DEFAULT '',
            kind TEXT DEFAULT '', swipe_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS stations(
            id INTEGER PRIMARY KEY, code TEXT DEFAULT '', name TEXT DEFAULT '', factory TEXT DEFAULT '', active INTEGER DEFAULT 1);";

        yield return @"CREATE TABLE IF NOT EXISTS it_custody(
            id INTEGER PRIMARY KEY, extra TEXT DEFAULT '', employee_id INTEGER, item TEXT DEFAULT '', serial TEXT DEFAULT '',
            qty INTEGER DEFAULT 1, given_at TEXT, returned_at TEXT, note TEXT DEFAULT '', status TEXT DEFAULT '');";

        yield return @"CREATE TABLE IF NOT EXISTS clinic_visits(
            id INTEGER PRIMARY KEY, extra TEXT DEFAULT '', employee_id INTEGER, date TEXT, complaint TEXT DEFAULT '',
            diagnosis TEXT DEFAULT '', treatment TEXT DEFAULT '', rest_days INTEGER DEFAULT 0, by_user TEXT DEFAULT '');";

        yield return @"CREATE TABLE IF NOT EXISTS postal_letters(
            id INTEGER PRIMARY KEY, extra TEXT DEFAULT '', to_name TEXT DEFAULT '', governorate TEXT DEFAULT '', gov_no TEXT DEFAULT '',
            address TEXT DEFAULT '', phone TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS employee_exits(
            id INTEGER PRIMARY KEY, extra TEXT DEFAULT '', employee_id INTEGER, date TEXT, reason TEXT DEFAULT '', out_time TEXT DEFAULT '',
            back_time TEXT DEFAULT '', kind TEXT DEFAULT 'مهمة عمل', by_user TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS employee_shift_days(
            id INTEGER PRIMARY KEY, employee_id INTEGER, date TEXT, shift TEXT DEFAULT '', modified_by TEXT DEFAULT '', modified_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS employee_documents(
            id INTEGER PRIMARY KEY, employee_id INTEGER, doc_type TEXT DEFAULT '', file_path TEXT DEFAULT '', note TEXT DEFAULT '',
            uploaded_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS equipment(
            id INTEGER PRIMARY KEY, code TEXT DEFAULT '', name TEXT DEFAULT '', etype TEXT DEFAULT '', factory TEXT DEFAULT '',
            active INTEGER DEFAULT 1, created_by TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS spare_suppliers(
            id INTEGER PRIMARY KEY, code TEXT DEFAULT '', name TEXT DEFAULT '', phone TEXT DEFAULT '', note TEXT DEFAULT '',
            active INTEGER DEFAULT 1, created_by TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS contractors(
            id INTEGER PRIMARY KEY, name TEXT DEFAULT '', national_id TEXT DEFAULT '', phone TEXT DEFAULT '', job TEXT DEFAULT '',
            party TEXT DEFAULT '', active INTEGER DEFAULT 1, created_by TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS custodies(
            id INTEGER PRIMARY KEY, number TEXT DEFAULT '', date TEXT, recipient TEXT DEFAULT '', recipient_type TEXT DEFAULT '',
            role TEXT DEFAULT '', item_desc TEXT DEFAULT '', count INTEGER DEFAULT 0, status TEXT DEFAULT '', serial TEXT DEFAULT '',
            notes TEXT DEFAULT '', created_by TEXT DEFAULT '', created_at TEXT);";

        // ---- التكاليف ----
        yield return @"CREATE TABLE IF NOT EXISTS cost_items(
            id INTEGER PRIMARY KEY, code TEXT DEFAULT '', name TEXT DEFAULT '', grp TEXT DEFAULT '', section TEXT DEFAULT '',
            unit TEXT DEFAULT '', opening_qty REAL DEFAULT 0, opening_price REAL DEFAULT 0, balance REAL DEFAULT 0, avg_price REAL DEFAULT 0,
            active INTEGER DEFAULT 1, created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS cost_moves(
            id INTEGER PRIMARY KEY, item_id INTEGER, date TEXT, kind TEXT DEFAULT '', permit_no TEXT DEFAULT '', party TEXT DEFAULT '',
            qty REAL DEFAULT 0, price REAL DEFAULT 0, priced INTEGER DEFAULT 0, bal_after REAL DEFAULT 0, avg_after REAL DEFAULT 0,
            notes TEXT DEFAULT '', created_by TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS cost_bom(
            id INTEGER PRIMARY KEY, size TEXT DEFAULT '', carton_item TEXT DEFAULT '', carton_price REAL DEFAULT 0,
            carton_meters REAL DEFAULT 0, cartons_per_pallet REAL DEFAULT 0, pallet_price REAL DEFAULT 0, waste_pct REAL DEFAULT 0,
            notes TEXT DEFAULT '');";

        yield return @"CREATE TABLE IF NOT EXISTS design_cards(
            id INTEGER PRIMARY KEY, code TEXT DEFAULT '', name TEXT DEFAULT '', size TEXT DEFAULT '', machine TEXT DEFAULT '',
            total_grmq REAL DEFAULT 0, colors TEXT DEFAULT '', ink_cost_m2 REAL DEFAULT 0, active INTEGER DEFAULT 1);";

        yield return @"CREATE TABLE IF NOT EXISTS production_runs(
            id INTEGER PRIMARY KEY, date TEXT, line TEXT DEFAULT '', design TEXT DEFAULT '', size TEXT DEFAULT '', first REAL DEFAULT 0,
            second REAL DEFAULT 0, commercial REAL DEFAULT 0, fourth REAL DEFAULT 0, notes TEXT DEFAULT '', created_by TEXT DEFAULT '', created_at TEXT);";

        yield return @"CREATE TABLE IF NOT EXISTS recipes(
            id INTEGER PRIMARY KEY, code TEXT DEFAULT '', name TEXT DEFAULT '', kind TEXT DEFAULT '', components TEXT DEFAULT '',
            notes TEXT DEFAULT '');";

        yield return @"CREATE TABLE IF NOT EXISTS penalty_entries(
            id INTEGER PRIMARY KEY AUTOINCREMENT, employee_id INTEGER NOT NULL, kind TEXT DEFAULT 'جزاء', date TEXT, value REAL DEFAULT 0,
            reason TEXT DEFAULT '', location TEXT DEFAULT '', note TEXT DEFAULT '', created_by TEXT DEFAULT '', created_at TEXT)";
        yield return @"CREATE TABLE IF NOT EXISTS tamayoz_entries(
            id INTEGER PRIMARY KEY AUTOINCREMENT, employee_id INTEGER NOT NULL, year INTEGER, month INTEGER, shamel REAL DEFAULT 0,
            tamayoz_fixed REAL DEFAULT 0, tamayoz_prev REAL DEFAULT 0, tax REAL DEFAULT 0, penalty_days REAL DEFAULT 0,
            pay_method TEXT DEFAULT 'بنك', left_work INTEGER DEFAULT 0, note TEXT DEFAULT '', created_at TEXT)";
        // كشوف الصرف بره المرتب: الإضافي، التكليف، حافز الإنتاج، تميز 2/20/3
        yield return @"CREATE TABLE IF NOT EXISTS pay_runs(
            id INTEGER PRIMARY KEY, kind TEXT DEFAULT '', year INTEGER DEFAULT 0, month INTEGER DEFAULT 0, title TEXT DEFAULT '', params TEXT DEFAULT '',
            created_by TEXT DEFAULT '', created_at TEXT);";
        yield return @"CREATE TABLE IF NOT EXISTS pay_run_lines(
            id INTEGER PRIMARY KEY, run_id INTEGER NOT NULL, employee_id INTEGER DEFAULT 0, code TEXT DEFAULT '', name TEXT DEFAULT '', dept TEXT DEFAULT '', cat TEXT DEFAULT '',
            base REAL DEFAULT 0, days TEXT DEFAULT '', h1 REAL DEFAULT 0, h2 REAL DEFAULT 0, h3 REAL DEFAULT 0, d_abs REAL DEFAULT 0, d_ann REAL DEFAULT 0, d_nopay REAL DEFAULT 0,
            d_sick REAL DEFAULT 0, d_inj REAL DEFAULT 0, d_clin REAL DEFAULT 0, amount REAL DEFAULT 0, tax_mode TEXT DEFAULT '', tax_val REAL DEFAULT 0, tax_f TEXT DEFAULT '',
            pay_method TEXT DEFAULT '', removed INTEGER DEFAULT 0, note TEXT DEFAULT '');";
        yield return "CREATE INDEX IF NOT EXISTS ix_pay_run_lines_run ON pay_run_lines(run_id);";
        yield return @"CREATE TABLE IF NOT EXISTS payroll_entries(
            id INTEGER PRIMARY KEY, employee_id INTEGER, year INTEGER DEFAULT 0, month INTEGER DEFAULT 0, taminat REAL DEFAULT 0,
            shamel REAL DEFAULT 0, adaa REAL DEFAULT 0, arbah REAL DEFAULT 0, company_ins REAL DEFAULT 0, tax REAL DEFAULT 0,
            zamala REAL DEFAULT 0, prev_period REAL DEFAULT 0, talafyat REAL DEFAULT 0, other REAL DEFAULT 0, salafyat REAL DEFAULT 0,
            note TEXT DEFAULT '', days_absence REAL DEFAULT 0, days_sick REAL DEFAULT 0, days_injury REAL DEFAULT 0, no_pay REAL DEFAULT 0,
            delays REAL DEFAULT 0, clinic REAL DEFAULT 0, admin_penalty REAL DEFAULT 0, pay_method TEXT DEFAULT '', left_work INTEGER DEFAULT 0);";
    }

    private static void Exec(DbConnection c, string sql)
    {
        using var cmd = c.CreateCommand(); cmd.CommandText = sql; cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// بيانات عرض تجريبية للمعاينة فقط (زي ما البرنامج الفعلي بيبدأ فاضي وبيتملأ بالاستيراد/الإدخال).
    /// مش منطق ولا معادلات — مجرد سجلات عشان الشاشة تعرض بيانات حقيقية من قاعدة البيانات.
    /// </summary>
    // ================================================ seed أول تشغيل (الداتا الحقيقية من بايثون)
    static int RowCount(string table)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM {table}";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    static string? SeedFile(string name)
    {
        foreach (var dir in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var p = Path.Combine(dir, "assets", name);
            if (File.Exists(p)) return p;
        }
        // fallback: مضمّن جوه الـexe — عشان البرنامج يشتغل حتى لو اتنزّل الـexe لوحده من غير فولدر assets
        try
        {
            var asm = System.Reflection.Assembly.GetExecutingAssembly();
            var res = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(name, StringComparison.OrdinalIgnoreCase));
            if (res != null)
            {
                using var s = asm.GetManifestResourceStream(res);
                if (s != null)
                {
                    var tmp = Path.Combine(Path.GetTempPath(), "venezia_seed_" + name);
                    using (var fs = File.Create(tmp)) s.CopyTo(fs);
                    return tmp;
                }
            }
        }
        catch { }
        return null;
    }

    static double Fnum(string s) => double.TryParse((s ?? "").Trim(), System.Globalization.NumberStyles.Any,
        System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;

    // تقسيم سطر CSV (بيدعم القيَم اللي فيها فاصلة جوه "")
    static string[] CsvSplit(string line)
    {
        var outp = new List<string>(); var sb = new System.Text.StringBuilder(); bool q = false;
        for (int i = 0; i < line.Length; i++)
        {
            char ch = line[i];
            if (q) { if (ch == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; } else q = false; } else sb.Append(ch); }
            else { if (ch == '"') q = true; else if (ch == ',') { outp.Add(sb.ToString()); sb.Clear(); } else sb.Append(ch); }
        }
        outp.Add(sb.ToString());
        return outp.ToArray();
    }

    /// <summary>
    /// seed أول تشغيل — زي seed_items_if_empty / seed_customers_if_empty في بايثون:
    /// لو جدول الأصناف فاضي → يحمّل الـ12,933 صنف (+GS1) من items_seed.csv،
    /// ولو جدول العملاء فاضي → يحمّل الـ116 عميل من customers_seed.csv.
    /// </summary>
    public static (int Items, int Customers) SeedCatalog()
    {
        int items = 0, custs = 0;
        using var c = Open();
        if (RowCount("items") == 0 && SeedFile("items_seed.csv") is { } ip)
        {
            using var tx = c.BeginTransaction();
            using var cmd = c.CreateCommand();
            // OR REPLACE: لو الكود متكرر في الملف ياخد آخر سطر (زي import_items في بايثون)
            cmd.CommandText = (_cfg.IsMssql ? "IF NOT EXISTS(SELECT 1 FROM items WHERE code=@code) INSERT" : "INSERT OR REPLACE") + @" INTO items(code,gs1,name,size,category,kind,sorting,pricing_spec,color,tiles_per_box,meters_per_box,price,active,added_at)
                VALUES(@code,@gs1,@name,@size,@cat,@kind,@sort,@spec,@color,@tiles,@m,@price,@active," + (_cfg.IsMssql ? "GETDATE())" : "'')");
            var ps = new Dictionary<string, DbParameter>();
            foreach (var k in new[] { "@code", "@gs1", "@name", "@size", "@cat", "@kind", "@sort", "@spec", "@color", "@tiles", "@m", "@price", "@active" })
            { var p = cmd.CreateParameter(); p.ParameterName = k; cmd.Parameters.Add(p); ps[k] = p; }
            bool head = true;
            foreach (var line in File.ReadLines(ip))
            {
                if (head) { head = false; continue; }
                if (line.Length == 0) continue;
                var f = CsvSplit(line);
                if (f.Length < 13 || f[0].Trim().Length == 0) continue;
                ps["@code"].Value = f[0]; ps["@gs1"].Value = f[1]; ps["@name"].Value = f[2]; ps["@size"].Value = f[3];
                ps["@cat"].Value = f[4]; ps["@kind"].Value = f[5]; ps["@sort"].Value = f[6]; ps["@spec"].Value = f[7];
                ps["@color"].Value = f[8]; ps["@tiles"].Value = Fnum(f[9]); ps["@m"].Value = Fnum(f[10]);
                ps["@price"].Value = Fnum(f[11]); ps["@active"].Value = f[12].Trim() == "0" ? 0 : 1;
                cmd.ExecuteNonQuery(); items++;
            }
            tx.Commit();
        }
        if (RowCount("customers") == 0 && SeedFile("customers_seed.csv") is { } cp)
        {
            using var tx = c.BeginTransaction();
            using var cmd = c.CreateCommand();
            cmd.CommandText = @"INSERT INTO customers(name,tax_id,receiver_type,governorate,address,phone,nickname,old_code,kind)
                VALUES(@name,@tax,@rt,@gov,@addr,@phone,@nick,@old,'local')";
            var ps = new Dictionary<string, DbParameter>();
            foreach (var k in new[] { "@name", "@tax", "@rt", "@gov", "@addr", "@phone", "@nick", "@old" })
            { var p = cmd.CreateParameter(); p.ParameterName = k; cmd.Parameters.Add(p); ps[k] = p; }
            bool head = true;
            foreach (var line in File.ReadLines(cp))
            {
                if (head) { head = false; continue; }
                if (line.Length == 0) continue;
                var f = CsvSplit(line);
                if (f.Length < 8 || f[0].Trim().Length == 0) continue;
                ps["@name"].Value = f[0]; ps["@tax"].Value = f[1]; ps["@rt"].Value = f[2]; ps["@gov"].Value = f[3];
                ps["@addr"].Value = f[4]; ps["@phone"].Value = f[5]; ps["@nick"].Value = f[6]; ps["@old"].Value = f[7];
                cmd.ExecuteNonQuery(); custs++;
            }
            tx.Commit();
        }
        return (items, custs);
    }

    public static void SeedDemo()
    {
        SeedCatalog();   // الداتا الحقيقية أول تشغيل
        if (_cfg.IsMssql) return;   // الديمو للمعاينة المحلية بس — عمرها ما تتكتب على سيرفر الشركة
        using var c = Open();
        using (var cmd = c.CreateCommand()) { cmd.CommandText = "SELECT COUNT(*) FROM invoices"; if (Convert.ToInt32(cmd.ExecuteScalar()) > 0) return; }
        // معاملات ديمو للمعاينة فقط (بتشير لعملاء وأصناف حقيقيين). البرنامج الحقيقي بيبدأ بمعاملات فاضية.
        Exec(c, @"INSERT INTO permits(id,number,date,customer_id,total,status,channel,payment) VALUES
            (1,'Pe-305','٢٨/١٢',1,84930,'مسودة','local','آجل'),
            (2,'Pe-304','٢٧/١٢',2,43548,'بانتظار الاعتماد','local','آجل'),
            (3,'Pe-303','٢٦/١٢',3,22572,'معتمد','local','آجل');");
        Exec(c, @"INSERT INTO deliveries(id,number,cp_number,permit_id,customer_id,date,status) VALUES
            (1,'De-303','CP-303',3,3,'٢٦/١٢','خرجت'),
            (2,'De-302','CP-302',2,2,'٢٥/١٢','معتمد للفوترة'),
            (3,'De-301','CP-301',1,1,'٢٤/١٢','تمت الفوترة');");
        Exec(c, @"INSERT INTO delivery_lines(delivery_id,line_no,code,description,qty) VALUES
            (1,1,'P-6060','بورسلين ٦٠×٦٠ أبيض',120),(1,2,'P-4040','سيراميك ٤٠×٤٠ بيج',80),
            (2,1,'P-3060','حوائط ٣٠×٦٠ رمادي',60);");
        Exec(c, @"INSERT INTO archive_deliveries(number,ref,customer,governorate,date,total,exit_status) VALUES
            ('De-250','CPF-250','معرض الحرمين للسيراميك','القاهرة','١٠/١٢',54300,'خرجت'),
            ('De-249','CPF-249','شركة البناء الحديث','الإسكندرية','٠٨/١٢',31800,'خرجت');");
        Exec(c, @"INSERT INTO invoices(id,number,date,customer_id,total,status,channel,payment,kind,ref_invoice_id) VALUES
            (6,'RT-31','٢٧/١٢',3,3200,'نهائية','local','آجل','return',3);");
        // نقدي + تصدير (بيشير لعملاء حقيقيين موجودين)
        Exec(c, @"INSERT INTO invoices(id,number,date,customer_id,total,status,channel,payment,currency,rate) VALUES
            (7,'N-120','٢٨/١٢',6,12500,'نهائية','cash','نقدي','EGP',1),
            (8,'EX-55','٢٧/١٢',7,47025,'نهائية','export','آجل','USD',49.5);");
        Exec(c, @"INSERT INTO permits(id,number,date,customer_id,total,status,channel,payment,currency,rate) VALUES
            (4,'CN-50','٢٨/١٢',6,12500,'تحت التسليم (إذن صرف)','cash','نقدي','EGP',1),
            (5,'EX-11','٢٦/١٢',7,47025,'معتمد','export','آجل','USD',49.5);");
        // المخزون (حركات)
        Exec(c, @"INSERT INTO warehouses(id,name,kind) VALUES(1,'مخزن الإنتاج التام','finished');");
        Exec(c, @"INSERT INTO stock_moves(item_id,warehouse_id,qty,kind) VALUES
            (1,1,5000,'رصيد افتتاحي'),(1,1,-320,'مبيعات'),(2,1,3000,'رصيد افتتاحي'),
            (3,1,2000,'رصيد افتتاحي'),(4,1,1500,'رصيد افتتاحي');");
        // الموظفين + المرتبات
        Exec(c, @"INSERT INTO employees(id,code,name,factory,form_emp,job,shift,status) VALUES
            (1,'1001','محمد عامر السيد','فينيسيا ١','الإنتاج','فني تشغيل','الأولى','بالعمل'),
            (2,'1002','أحمد علي حسن','فينيسيا ٢','الصيانة','فني صيانة','الثانية','بالعمل'),
            (3,'1003','سيد إبراهيم محمود','فينيسيا ١','الجودة','مراقب جودة','الأولى','بالعمل');");
        // صفوف المرتب الشهري (compute_payroll بيشتغل على payroll_entries)
        Exec(c, @"INSERT INTO payroll_entries(employee_id,year,month,taminat,shamel,adaa,arbah,company_ins,days_absence,delays,clinic) VALUES
            (1,2026,12,2000,5000,1000,300,220,0,0,0),
            (2,2026,12,1800,4500,900,250,198,2,8,4),
            (3,2026,12,2200,5500,1100,350,242,0,0,0);");
        // الأصول الثابتة
        Exec(c, @"INSERT INTO fixed_assets(id,number,name,category,cost,salvage,life_years,purchase_date,method,status) VALUES
            (1,'FA-01','خط إنتاج رقم 1','آلات',100000,10000,5,'2020-01','قسط ثابت','مسجل'),
            (2,'FA-02','ونش شوكة','معدات',70000,0,10,'2024-06','قسط ثابت','مسجل');");
        // BOM التكاليف
        Exec(c, @"INSERT INTO cost_bom(size,carton_item,carton_price,carton_meters,cartons_per_pallet,pallet_price,waste_pct) VALUES
            ('٦٠×٦٠','كرتون ٦٠×٦٠',50,1.44,40,80,2),('٤٠×٤٠','كرتون ٤٠×٤٠',32,1.6,48,70,2),
            ('٣٠×٦٠','كرتون ٣٠×٦٠',28,1.44,50,70,2),('٢٥×٢٥','كرتون ٢٥×٢٥',18,1.5,60,65,3);");
        // شجرة الحسابات
        Exec(c, @"INSERT INTO account_nodes(name,kind,sort) VALUES
            ('الخزينة (نقدية)','main',1),('البنك','main',2),('العملاء (مدينون)','main',3),
            ('الموردون (دائنون)','main',4),('المبيعات','main',5),('ض.ق.م المستحقة','main',6);");
        Exec(c, @"INSERT INTO invoices(id,number,date,customer_id,total,status,channel,payment) VALUES
            (1,'10478','٢٥/١٢',5,61200,'نهائية','local','آجل'),
            (2,'10479','٢٦/١٢',4,15900,'مسودة','local','آجل'),
            (3,'10480','٢٦/١٢',3,22572,'نهائية','local','آجل'),
            (4,'10481','٢٧/١٢',2,43548,'نهائية','local','آجل'),
            (5,'10482','٢٨/١٢',1,84930,'نهائية','local','آجل');");
        // أسطر (عشان عدد الأصناف يبقى حقيقي من الجدول): 10482=3، 10481=2، 10480=4، 10479=1، 10478=5
        int[] counts = { 3, 2, 4, 1, 5 }; int[] inv = { 5, 4, 3, 2, 1 };
        for (int k = 0; k < inv.Length; k++)
            for (int j = 1; j <= counts[k]; j++)
                Exec(c, $"INSERT INTO invoice_lines(invoice_id,line_no,description,qty) VALUES({inv[k]},{j},'صنف {j}',10);");
    }






























    // ================================================ إدخال التصريح (save_permit)
    /// <summary>بيانات صنف محلولة بالكود — للفورمة (fallback للسعر/المتر/الفرز).</summary>
    public sealed record ItemInfo(long Id, string Code, string Name, string Size, string Sorting,
        string Color, double MetersPerBox, double Price);





    /// <summary>كل حقول صنف للتعديل (ItemDialog).</summary>
    public sealed class ItemFull
    {
        public long Id; public string Code = "", Gs1 = "", Name = "", Size = "", Category = "", Kind = "", Sorting = "", PricingSpec = "", Color = "";
        public double TilesPerBox, MetersPerBox, Price, PriceUsd, MinStock; public bool Active = true;
    }


    /// <summary>
    /// حفظ صنف (ItemDialog.save): الكود مطلوب، GS1 أرقام بس، الكود مش متكرر، الفرز بـ canon_sorting.
    /// بيرجّع رسالة خطأ أو null لو نجح. id=0 → صنف جديد.
    /// </summary>
    public static string? SaveItem(ItemFull it)
    {
        string code = it.Code.Trim();
        if (code.Length == 0) return "الكود مطلوب";
        string gs1 = it.Gs1.Trim();
        if (gs1.Length > 0 && !gs1.All(char.IsDigit)) return "باركود GS1 لازم أرقام بس";
        using var c = Open();
        using (var dup = c.CreateCommand())
        {
            dup.CommandText = "SELECT id FROM items WHERE code=@code";
            var p = dup.CreateParameter(); p.ParameterName = "@code"; p.Value = code; dup.Parameters.Add(p);
            if (dup.ExecuteScalar() is long exId && exId != it.Id) return "الكود ده موجود";
        }
        string sorting = Logic.Services.CanonSorting(it.Sorting);
        using var cmd = c.CreateCommand();
        if (it.Id == 0)
            cmd.CommandText = @"INSERT INTO items(code,gs1,name,size,category,kind,sorting,pricing_spec,color,
                tiles_per_box,meters_per_box,price,price_usd,min_stock,active,extra,added_at,cost,barcode)
                VALUES(@code,@gs1,@name,@size,@cat,@kind,@sort,@spec,@color,@tiles,@m,@price,@usd,@min,@active,'','',0,'')";
        else
            cmd.CommandText = @"UPDATE items SET code=@code,gs1=@gs1,name=@name,size=@size,category=@cat,kind=@kind,
                sorting=@sort,pricing_spec=@spec,color=@color,tiles_per_box=@tiles,meters_per_box=@m,
                price=@price,price_usd=@usd,min_stock=@min,active=@active WHERE id=@id";
        void A(string k, object v) { var p = cmd.CreateParameter(); p.ParameterName = k; p.Value = v; cmd.Parameters.Add(p); }
        A("@code", code); A("@gs1", gs1); A("@name", it.Name.Trim()); A("@size", it.Size.Trim()); A("@cat", it.Category.Trim());
        A("@kind", it.Kind.Trim()); A("@sort", sorting); A("@spec", it.PricingSpec.Trim()); A("@color", it.Color.Trim());
        A("@tiles", it.TilesPerBox); A("@m", it.MetersPerBox); A("@price", it.Price); A("@usd", it.PriceUsd);
        A("@min", it.MinStock); A("@active", it.Active ? 1 : 0);
        bool was = true; if (it.Id != 0) using (var s0 = new Fin.Sess()) was = s0.Num("SELECT active FROM items WHERE id=@i", ("i", it.Id)) != 0;
        if (it.Id != 0) A("@id", it.Id);
        cmd.ExecuteNonQuery();
        if (it.Id != 0 && was != it.Active) { using var s1 = new Fin.Sess(true); if (it.Active) Fin.Trash.Close(s1, "items", it.Id); else Fin.Trash.Hidden(s1, Fin.Trash.Stop, "المبيعات المحلية", "صنف", $"{code} — {it.Name.Trim()}", "items", it.Id, "active", true); s1.Commit(); }
        return null;
    }

    /// <summary>
    /// حذف أصناف (delete_items): اللي عليهم حركات بيتعملوا «معطل» بدل الحذف. بيرجّع (محذوف، معطّل).
    /// </summary>
    public static (int Deleted, int Deactivated) DeleteItems(IEnumerable<long> ids)
    {
        using var s = new Fin.Sess(true); int deleted = 0, skipped = 0; var all = ids.ToList(); ids = all; var snap = Fin.Sa.ItemSnap(s, all);
        foreach (var id in ids)
        {
            var x = s.All("SELECT code,name,active FROM items WHERE id=@i", r => (t: $"{r.Str(0)} — {r.Str(1)}", on: r.Lng(2) != 0), ("i", id)); if (x.Count == 0) continue;
            if (new[] { "invoice_lines", "permit_lines", "delivery_lines", "stock_moves", "purchase_lines" }.Any(tb => s.One($"SELECT MIN(id) FROM {tb} WHERE item_id=@i", ("i", id)) != null))
            {
                if (x[0].on) { Fin.Trash.Hidden(s, Fin.Trash.Stop, "المبيعات المحلية", "صنف", x[0].t, "items", id, "active", true); s.Exec("UPDATE items SET active=0 WHERE id=@i", ("i", id)); }
                skipped++;
            }
            else { Fin.Trash.Deleted(s, "المبيعات المحلية", "صنف", x[0].t, "items", id); deleted += s.Exec("DELETE FROM items WHERE id=@i", ("i", id)); }
        }
        Fin.Sa.ItemDiff(s, snap, Fin.Sa.ItemSnap(s, all), Session.Name); s.Commit();
        return (deleted, skipped);
    }

    /// <summary>كل الأصناف النشطة — لنافذة البحث ItemPicker (كود/اسم/مقاس/فرز/لون/متر/سعر).</summary>
    public static List<ItemInfo> AllItems()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT id,code,name,size,sorting,color,meters_per_box,price
                            FROM items WHERE COALESCE(active,1)=1 ORDER BY code";
        using var r = cmd.ExecuteReader(); var list = new List<ItemInfo>();
        while (r.Read())
            list.Add(new ItemInfo(r.Lng(0), r.Str(1), r.IsDBNull(2) ? "" : r.Str(2),
                r.IsDBNull(3) ? "" : r.Str(3), r.IsDBNull(4) ? "" : r.Str(4),
                r.IsDBNull(5) ? "" : r.Str(5), r.IsDBNull(6) ? 0 : r.Dbl(6), r.IsDBNull(7) ? 0 : r.Dbl(7)));
        return list;
    }


    /// <summary>بحث صنف بالكود (زي select(Item).where(code==code)).</summary>
    public static ItemInfo? ItemByCode(string code)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,code,name,size,sorting,color,meters_per_box,price FROM items WHERE code=@c LIMIT 1";
        var p = cmd.CreateParameter(); p.ParameterName = "@c"; p.Value = code; cmd.Parameters.Add(p);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        return new ItemInfo(r.Lng(0), r.Str(1), r.IsDBNull(2) ? "" : r.Str(2),
            r.IsDBNull(3) ? "" : r.Str(3), r.IsDBNull(4) ? "" : r.Str(4),
            r.IsDBNull(5) ? "" : r.Str(5), r.IsDBNull(6) ? 0 : r.Dbl(6), r.IsDBNull(7) ? 0 : r.Dbl(7));
    }







    static string Now() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");












    static string DeliveryField(DbConnection c, long id, string col)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT {col} FROM deliveries WHERE id=@id";
        var p = cmd.CreateParameter(); p.ParameterName = "@id"; p.Value = id; cmd.Parameters.Add(p);
        return cmd.ExecuteScalar()?.ToString() ?? "";
    }


    /// <summary>بوابة الأمن: خروج الإذن (بانتظار الخروج → خرجت) + ختم وقت الخروج.</summary>
    public static void GateExit(long deliveryId, string user = "")
    {
        using (var c = Open()) Logic.Cycle.GateExit(DeliveryField(c, deliveryId, "status"));  // بيتحقق
        Fin.Hd.GateExit(new[] { deliveryId }, user);      // التصدير بيخلص على طول، والمحلي/النقدي للمراجعة
    }






    // ================================================================= المالية: شجرة التوجيه الحسابي (مطابق finance.py)
    public sealed class AcctNode { public long Id; public string Name = ""; public bool Active; public List<AcctNode> Subs = new(); }

    static readonly string[] DefaultMainAccounts = {
        "حساب رئيسي", "حساب العملاء", "حساب موردين", "موردين", "مدينون", "دائنون",
        "المرتبات", "إيرادات متنوعة", "توريد", "حساب شخصي", "حساب مصروفات تشغيل",
        "م إدارية وعمومية", "إدارة عموم", "مبالغ تحت التسوية", "مباني وإنشاءات",
        "وسائل نقل وانتقال", "صيانة وإصلاحات", "مصاريف بنكية",
    };

    public static void SeedAccountsIfEmpty()
    {
        using var c = Open();
        using (var chk = c.CreateCommand()) { chk.CommandText = "SELECT COUNT(*) FROM account_nodes"; if (Convert.ToInt64(chk.ExecuteScalar()) > 0) return; }
        for (int i = 0; i < DefaultMainAccounts.Length; i++)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = "INSERT INTO account_nodes(name,kind,parent_id,active,sort) VALUES(@n,'main',NULL,1,@s)";
            var pn = cmd.CreateParameter(); pn.ParameterName = "@n"; pn.Value = DefaultMainAccounts[i]; cmd.Parameters.Add(pn);
            var ps = cmd.CreateParameter(); ps.ParameterName = "@s"; ps.Value = i; cmd.Parameters.Add(ps);
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>الشجرة كاملة: كل حساب رئيسي ومعاه فروعه (مراكز التكلفة) — مرتّبة بـ sort ثم id.</summary>
    public static List<AcctNode> AccountTree()
    {
        SeedAccountsIfEmpty();
        using var c = Open();
        var mains = new List<AcctNode>();
        var subsByParent = new Dictionary<long, List<AcctNode>>();
        var order = new List<(AcctNode node, long? parent)>();
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT id,name,active,parent_id FROM account_nodes ORDER BY sort,id";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var node = new AcctNode { Id = r.Lng(0), Name = r.Str(1), Active = r.Lng(2) != 0 };
                long? parent = r.IsDBNull(3) ? (long?)null : r.Lng(3);
                order.Add((node, parent));
            }
        }
        foreach (var (node, parent) in order)
        {
            if (parent == null) mains.Add(node);
            else { if (!subsByParent.TryGetValue(parent.Value, out var l)) subsByParent[parent.Value] = l = new(); l.Add(node); }
        }
        foreach (var m in mains) if (subsByParent.TryGetValue(m.Id, out var subs)) m.Subs = subs;
        return mains;
    }

    /// <summary>قائمة مسطّحة للتوجيه الحسابي: الفرعي يظهر «الرئيسي ← الفرعي».</summary>
    public static List<(long Id, string Label)> AccountOptions(bool activeOnly = true)
    {
        SeedAccountsIfEmpty();
        using var c = Open();
        var names = new Dictionary<long, string>();
        var rows = new List<(long id, string name, bool active, long? parent)>();
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT id,name,active,parent_id FROM account_nodes ORDER BY sort,id";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                long id = r.Lng(0); string nm = r.Str(1);
                names[id] = nm;
                rows.Add((id, nm, r.Lng(2) != 0, r.IsDBNull(3) ? (long?)null : r.Lng(3)));
            }
        }
        var outp = new List<(long, string)>();
        foreach (var n in rows)
        {
            if (activeOnly && !n.active) continue;
            outp.Add(n.parent == null ? (n.id, n.name) : (n.id, $"{(names.TryGetValue(n.parent.Value, out var pn) ? pn : "")} ← {n.name}"));
        }
        return outp;
    }

    public static long AddAccount(string name, bool sub, long? parentId)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) throw new ArgumentException("اكتب اسم الحساب");
        using var c = Open();
        long mx;
        using (var g = c.CreateCommand()) { g.CommandText = "SELECT COALESCE(MAX(sort),0) FROM account_nodes"; mx = Convert.ToInt64(g.ExecuteScalar()); }
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO account_nodes(name,kind,parent_id,active,sort) VALUES(@n,@k,@p,1,@s);" + LastIdSql();
        var pn = cmd.CreateParameter(); pn.ParameterName = "@n"; pn.Value = name; cmd.Parameters.Add(pn);
        var pk = cmd.CreateParameter(); pk.ParameterName = "@k"; pk.Value = sub ? "sub" : "main"; cmd.Parameters.Add(pk);
        var pp = cmd.CreateParameter(); pp.ParameterName = "@p"; pp.Value = (object?)parentId ?? DBNull.Value; cmd.Parameters.Add(pp);
        var ps = cmd.CreateParameter(); ps.ParameterName = "@s"; ps.Value = mx + 1; cmd.Parameters.Add(ps);
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    public static void RenameAccount(long id, string name)
    {
        name = (name ?? "").Trim(); if (name.Length == 0) return;
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE account_nodes SET name=@n WHERE id=@i";
        var pn = cmd.CreateParameter(); pn.ParameterName = "@n"; pn.Value = name; cmd.Parameters.Add(pn);
        var pi = cmd.CreateParameter(); pi.ParameterName = "@i"; pi.Value = id; cmd.Parameters.Add(pi);
        cmd.ExecuteNonQuery();
    }

    public static void ToggleAccount(long id, bool active)
    {
        using var s = new Fin.Sess(true); string n = s.One("SELECT name FROM account_nodes WHERE id=@i", ("i", id)) as string ?? "";
        if (s.Exec("UPDATE account_nodes SET active=@a WHERE id=@i AND active<>@a", ("a", active), ("i", id)) > 0) { if (active) Fin.Trash.Close(s, "account_nodes", id); else Fin.Trash.Hidden(s, Fin.Trash.Stop, Fin.Trash.FinSec, "حساب توجيه", n, "account_nodes", id, "active", true); }
        s.Commit();
    }

    /// <summary>يحذف الحساب (ومعاه فروعه لو رئيسي). الحركات القديمة ما بتتأثرش (بتحتفظ باسم التوجيه كنص).</summary>
    public static void DeleteAccount(long id)
    {
        using var s = new Fin.Sess(true); string n = s.One("SELECT name FROM account_nodes WHERE id=@i", ("i", id)) as string ?? ""; if (n == "") return;
        Fin.Trash.Deleted(s, Fin.Trash.FinSec, "حساب توجيه", n, "account_nodes", id, "", ("account_nodes", "parent_id"));      // الحساب وفروعه بيرجعوا مع بعض
        s.Exec("DELETE FROM account_nodes WHERE parent_id=@i", ("i", id)); s.Exec("DELETE FROM account_nodes WHERE id=@i", ("i", id)); s.Commit();
    }
}
