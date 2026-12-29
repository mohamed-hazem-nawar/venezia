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

    // ----- إعداد الاتصال: SQLite محلي (افتراضي) أو SQL Server مركزي حسب connection.json -----
    private static DbConfig _cfg = DbConfig.Load();
    /// <summary>هل الاتصال الحالي على SQL Server مركزي؟ (غير كده = SQLite محلي)</summary>
    public static bool IsMssql => _cfg.IsMssql;
    /// <summary>يعيد تحميل إعداد الاتصال بعد ما المستخدم يغيّره من شاشة الاتصال.</summary>
    public static void ReloadConfig() => _cfg = DbConfig.Load();
    /// <summary>جملة إرجاع آخر id اتعمل — بتفرق بين SQLite و SQL Server.</summary>
    internal static string LastIdSql() => _cfg.IsMssql ? " SELECT CAST(SCOPE_IDENTITY() AS BIGINT);" : " SELECT last_insert_rowid();";

    public static DbConnection Open()
    {
        if (_cfg.IsMssql)
        {
            var sc = new SqlConnection(_cfg.SqlConnectionString());
            sc.Open();
            return sc;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);
        var c = new SqliteConnection($"Data Source={_dbPath}");
        c.Open();
        using (var pragma = c.CreateCommand()) { pragma.CommandText = "PRAGMA foreign_keys=ON;"; pragma.ExecuteNonQuery(); }
        return c;
    }

    public static void Init()
    {
        if (_cfg.IsMssql) { InitMssql(); return; }
        using var c = Open();
        foreach (var ddl in Schema())
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = ddl;
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// إنشاء الجداول في SQL Server لو مش موجودة — من نص مولّد من models.py (نفس سكيمة الويب بالظبط).
    /// السي شارب مستقل بذاته: لو اشتغل لوحده يعمل الجداول، ولو مع الويب الاتنين على نفس الجداول (IF NOT EXISTS).
    /// </summary>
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
            amount REAL DEFAULT 0, discount REAL DEFAULT 0, net REAL DEFAULT 0, notes TEXT DEFAULT '', sort INTEGER DEFAULT 0);";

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
            leave_date TEXT, national_id TEXT DEFAULT '', insurance_no TEXT DEFAULT '', insurance_job TEXT DEFAULT '',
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
            cmd.CommandText = @"INSERT OR REPLACE INTO items(code,gs1,name,size,category,kind,sorting,pricing_spec,color,tiles_per_box,meters_per_box,price,active,added_at)
                VALUES(@code,@gs1,@name,@size,@cat,@kind,@sort,@spec,@color,@tiles,@m,@price,@active,'')";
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

    /// <summary>
    /// صفوف شاشة فواتير المبيعات المحلية: [كود, اسم العميل, التاريخ, عدد الأصناف, الإجمالي, الحالة].
    /// عدد الأصناف = عدد أسطر الفاتورة الفعلية. RTL: الكود على اليمين.
    /// </summary>
    public static List<string[]> InvoiceRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT i.number, COALESCE(cu.name,''), i.date,
                                   (SELECT COUNT(*) FROM invoice_lines l WHERE l.invoice_id=i.id) AS cnt,
                                   i.total, i.status
                            FROM invoices i LEFT JOIN customers cu ON cu.id=i.customer_id
                            WHERE COALESCE(i.channel,'local')='local'
                            ORDER BY i.id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.Str(0), r.Str(1), r.Str(2),
                             r.Int(3).ToString(), $"{r.Dbl(4):N0}", r.Str(5) });
        return list;
    }

    /// <summary>دليل أصناف المبيعات: [كود, اسم الصنف, المقاس, م²/كرتونة, سعر المتر]. (من items زي البايثون)</summary>
    /// <summary>
    /// دليل الأصناف — نفس أعمدة COLS في البايثون:
    /// الكود، الاسم، المقاس، النوع، الفرز، اللون، م²/كرتونة، سعر المتر، مواصفات التسعير، GS1، الحالة.
    /// </summary>
    public static List<string[]> ItemRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT i.code,i.name,i.size,i.kind,i.sorting,i.color,i.meters_per_box,i.price,i.pricing_spec,i.gs1,i.active,
            COALESCE((SELECT SUM(sm.boxes) FROM stock_moves sm JOIN warehouses w ON w.id=sm.warehouse_id WHERE sm.item_id=i.id AND w.kind='finished'),0)
            FROM items i ORDER BY i.code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        string S(int i) => r.IsDBNull(i) ? "" : r.Str(i);
        while (r.Read())
            list.Add(new[] { S(0), S(1), S(2), S(3), S(4), S(5),
                             $"{r.Dbl(6):0.##}", $"{r.Dbl(7):N2}", S(8), S(9),
                             (r.IsDBNull(10) || r.Int(10) != 0) ? "نشط" : "معطل",
                             $"{r.Dbl(11):0.##}" });
        return list;
    }

    /// <summary>الوكلاء/العملاء المحلي: [كود, اسم العميل, الهاتف, المحافظة, الرصيد].
    /// الرصيد = فواتير الآجل النهائية (sale) زي customer_balance.</summary>
    public static List<string[]> CustomerRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT COALESCE(NULLIF(old_code,''),'C-'||id) AS code, name, phone, governorate,
                                   (SELECT COALESCE(SUM(total),0) FROM invoices i
                                    WHERE i.customer_id=cu.id AND i.kind='sale' AND i.status='نهائية' AND i.payment='آجل') AS bal
                            FROM customers cu WHERE COALESCE(kind,'local')='local' ORDER BY name";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.Str(0), r.Str(1), r.IsDBNull(2) ? "" : r.Str(2),
                             r.IsDBNull(3) ? "" : r.Str(3), $"{r.Dbl(4):N0}" });
        return list;
    }

    /// <summary>تصاريح مبيعات آجل: [رقم التصريح, التاريخ, العميل, الإجمالي, الحالة]. (من permits join customers)</summary>
    public static List<string[]> PermitRows() => PermitRowsByStatus();

    /// <summary>تصاريح آجل مع فلترة بالحالة (للاعتماد/التوجيه): فاضي = الكل.</summary>
    public static List<string[]> PermitRowsByStatus(params string[] statuses)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        string where = "COALESCE(p.channel,'local')='local' AND COALESCE(p.payment,'آجل')='آجل'";
        if (statuses.Length > 0)
        {
            var ps = statuses.Select((_, i) => "@s" + i);
            where += " AND p.status IN (" + string.Join(",", ps) + ")";
            for (int i = 0; i < statuses.Length; i++) { var p = cmd.CreateParameter(); p.ParameterName = "@s" + i; p.Value = statuses[i]; cmd.Parameters.Add(p); }
        }
        cmd.CommandText = $@"SELECT p.number, p.date, COALESCE(cu.name,''), p.total, p.status
                            FROM permits p LEFT JOIN customers cu ON cu.id=p.customer_id
                            WHERE {where} ORDER BY p.id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.Str(0), r.Str(1), r.Str(2), $"{r.Dbl(3):N0}", r.Str(4) });
        return list;
    }

    public static List<string[]> PermitDraft() => PermitRowsByStatus("مسودة", "مرفوض");
    public static List<string[]> PermitPending() => PermitRowsByStatus("بانتظار الاعتماد");
    public static List<string[]> PermitApproved() => PermitRowsByStatus("معتمد", "مصروف جزئي");

    /// <summary>اعتماد التصاريح — مراجعة مالية (مطابق ApprovalPage): رقم/وقت الإرسال/العميل/الكراتين/الإجمالي/
    /// رصيد العميل/حد الائتمان/الرصيد بعد التصريح/الحالة. الرصيد = فواتير آجل نهائية؛ بعد = رصيد + إجمالي التصريح.</summary>
    public static List<string[]> ApprovalRows()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT p.number, COALESCE(NULLIF(p.submitted_at,''),p.date), COALESCE(cu.name,''),
                                   p.boxes, p.total, COALESCE(cu.credit_limit,0),
                                   (SELECT COALESCE(SUM(i.total),0) FROM invoices i
                                      WHERE i.customer_id=p.customer_id AND i.kind='sale' AND i.status='نهائية' AND i.payment='آجل') AS bal
                            FROM permits p LEFT JOIN customers cu ON cu.id=p.customer_id
                            WHERE COALESCE(p.channel,'local')='local' AND p.status='بانتظار الاعتماد'
                            ORDER BY p.id DESC";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        while (r.Read())
        {
            double total = r.Dbl(4), limit = r.Dbl(5), bal = r.Dbl(6);
            double after = bal + total;
            bool exceeds = limit > 0 && after > limit + 0.01;
            list.Add(new[] { r.Str(0), (r.IsDBNull(1) ? "" : r.Str(1)).Replace("T", " "), r.Str(2),
                             $"{r.Dbl(3):N0}", $"{total:N0}", $"{bal:N0}",
                             limit > 0 ? $"{limit:N0}" : "مفيش حد",
                             (exceeds ? "⚠ " : "") + $"{after:N0}" });
        }
        return list;
    }

    /// <summary>دليل الأصناف (GS1): [كود, GS1, اسم الصنف, المقاس]. (من items)</summary>
    public static List<string[]> Gs1Rows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code, COALESCE(NULLIF(gs1,''),'—'), name, size FROM items WHERE COALESCE(active,1)=1 ORDER BY code";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read()) list.Add(new[] { r.Str(0), r.Str(1), r.Str(2), r.IsDBNull(3) ? "" : r.Str(3) });
        return list;
    }

    /// <summary>إذون التسليم (deliveries): [رقم الإذن, رقم CP, العميل, التاريخ, الحالة]. فلترة بالحالة.</summary>
    public static List<string[]> DeliveryRows(params string[] statuses)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        string where = "1=1";
        if (statuses.Length > 0)
        {
            var ps = statuses.Select((_, i) => "@s" + i);
            where = "d.status IN (" + string.Join(",", ps) + ")";
            for (int i = 0; i < statuses.Length; i++) { var p = cmd.CreateParameter(); p.ParameterName = "@s" + i; p.Value = statuses[i]; cmd.Parameters.Add(p); }
        }
        cmd.CommandText = $@"SELECT d.number, COALESCE(NULLIF(d.cp_number,''),'—'), COALESCE(cu.name,''), d.date, d.status
                            FROM deliveries d LEFT JOIN customers cu ON cu.id=d.customer_id
                            WHERE {where} ORDER BY d.id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read()) list.Add(new[] { r.Str(0), r.Str(1), r.Str(2), r.Str(3), r.Str(4) });
        return list;
    }
    public static List<string[]> DeliveryAll() => DeliveryRows();
    public static List<string[]> DeliveryReview() => DeliveryRows("خرجت");
    // شاشة الإصدار بتعرض الإذون اللي المخزن صرفها (بانتظار إذن التسليم والفاتورة = D_ISSUED) — زي البايثون
    public static List<string[]> DeliveryIssue() => DeliveryRows("بانتظار إذن التسليم والفاتورة");
    // بوابة الأمن بتعرض الإذون اللي اتطبعت وبانتظار الخروج (D_WAIT)
    public static List<string[]> DeliveryWait() => DeliveryRows("بانتظار الخروج");

    /// <summary>إذون التسليم مفلترة بالقناة (عبر تصريحها) + الحالة — للنقدي والتصدير.</summary>
    public static List<string[]> DeliveryRowsCh(string channel, params string[] statuses)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        string where = "COALESCE(p.channel,'local')=@ch";
        var pc = cmd.CreateParameter(); pc.ParameterName = "@ch"; pc.Value = channel; cmd.Parameters.Add(pc);
        if (statuses.Length > 0)
        {
            var ps = statuses.Select((_, i) => "@s" + i);
            where += " AND d.status IN (" + string.Join(",", ps) + ")";
            for (int i = 0; i < statuses.Length; i++) { var p = cmd.CreateParameter(); p.ParameterName = "@s" + i; p.Value = statuses[i]; cmd.Parameters.Add(p); }
        }
        cmd.CommandText = $@"SELECT d.number, COALESCE(NULLIF(d.cp_number,''),'—'), COALESCE(cu.name,''), d.date, d.status
                            FROM deliveries d LEFT JOIN permits p ON p.id=d.permit_id LEFT JOIN customers cu ON cu.id=d.customer_id
                            WHERE {where} ORDER BY d.id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read()) list.Add(new[] { r.Str(0), r.Str(1), r.Str(2), r.Str(3), r.Str(4) });
        return list;
    }

    // ---- النقدي: صفوف الدورة (نفس دوال الدورة في Db بتشتغل بالـid مهما كانت القناة) ----
    public static List<string[]> CashPermitApproved() => ChannelPermitsByStatus("cash", "معتمد", "مصروف جزئي");
    public static List<string[]> CashDeliveryIssue() => DeliveryRowsCh("cash", "بانتظار إذن التسليم والفاتورة");
    public static List<string[]> CashDeliveryWait() => DeliveryRowsCh("cash", "بانتظار الخروج");
    public static List<string[]> CashDeliveryReview() => DeliveryRowsCh("cash", "خرجت");

    /// <summary>إذون مخزن التصدير مجمّعة بالـCPS (مطابق cps_list): [CPS, التاريخ, العملاء, الدولة, العربية, السائق, الكراتين, الأمتار م², القيمة $].</summary>
    public static List<string[]> CpsRows()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT COALESCE(NULLIF(d.cp_number,''),'—') AS cps, MAX(d.date),
                                   GROUP_CONCAT(DISTINCT cu.name), MAX(COALESCE(cu.country,'')),
                                   MAX(COALESCE(d.car,'')), MAX(COALESCE(d.driver,'')),
                                   SUM(d.boxes), SUM(d.meters), SUM(d.total)
                            FROM deliveries d LEFT JOIN permits p ON p.id=d.permit_id LEFT JOIN customers cu ON cu.id=d.customer_id
                            WHERE COALESCE(p.channel,'local')='export' AND d.status<>'ملغى'
                            GROUP BY d.cp_number ORDER BY MAX(d.id) DESC";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        string S(int i) => r.IsDBNull(i) ? "" : r.Str(i);
        while (r.Read())
            list.Add(new[] { S(0), S(1), S(2), S(3) == "" ? "—" : S(3), S(4) == "" ? "—" : S(4), S(5) == "" ? "—" : S(5),
                             $"{r.Dbl(6):N0}", $"{r.Dbl(7):N2}", $"$ {r.Dbl(8):N2}" });
        return list;
    }

    // ---- التصدير: صفوف الدورة ----
    public static List<string[]> ExportPermitApproved() => ChannelPermitsByStatus("export", "معتمد", "مصروف جزئي");
    public static List<string[]> ExportDeliveryIssue() => DeliveryRowsCh("export", "بانتظار إذن التسليم والفاتورة");
    public static List<string[]> ExportDeliveryReview() => DeliveryRowsCh("export", "خرجت", "تمت الفوترة");

    /// <summary>دليل أصناف التصدير: [كود, الاسم, المقاس, الفرز, اللون, م²/كرتونة, سعر التصدير $, GS1, الحالة].
    /// أول/ثاني افتراضيًا؛ showAll يضيف التجاري والرابع (زي ItemPicker.show_all). activeOnly يفلتر النشط بس.</summary>
    public static List<string[]> ExportItemRowsFiltered(bool activeOnly = true, bool showAll = false)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        string sortWhere = showAll ? "1=1" : "i.sorting IN ('أول','ثاني')";
        string actWhere = activeOnly ? "AND COALESCE(i.active,1)=1" : "";
        cmd.CommandText = $@"SELECT i.code,i.name,i.size,i.sorting,i.color,i.meters_per_box,i.price_usd,i.gs1,i.active
                            FROM items i WHERE {sortWhere} {actWhere} ORDER BY i.code";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        string S(int i) => r.IsDBNull(i) ? "" : r.Str(i);
        while (r.Read())
            list.Add(new[] { S(0), S(1), S(2), S(3), S(4), $"{r.Dbl(5):0.##}", $"$ {r.Dbl(6):N2}", S(7),
                             (r.IsDBNull(8) || r.Int(8) != 0) ? "نشط" : "معطل" });
        return list;
    }
    public static List<string[]> ExportItemRows() => ExportItemRowsFiltered();

    /// <summary>قائمة أسعار التصدير: [كود, الصنف, المقاس, الفرز, سعر التصدير $].</summary>
    public static List<string[]> ExportPriceRows()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT code,name,size,sorting,price_usd FROM items WHERE sorting IN ('أول','ثاني') ORDER BY code";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        string S(int i) => r.IsDBNull(i) ? "" : r.Str(i);
        while (r.Read()) list.Add(new[] { S(0), S(1), S(2), S(3), $"$ {r.Dbl(4):N2}" });
        return list;
    }

    /// <summary>كشف الفروق (delivery_vs_permit): لكل صنف [الكود, مقاس/لون/فرز, تصريح كراتين, تصريح م², منصرف كراتين, منصرف م², فرق كراتين, فرق م², الحالة].</summary>
    public static List<string[]> DeliveryVsPermit(long deliveryId)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT pl.code, COALESCE(pl.size,'')||'/'||COALESCE(pl.color,'')||'/'||COALESCE(pl.sorting,''),
                                   pl.boxes, pl.qty,
                                   COALESCE(dl.boxes,0), COALESCE(dl.qty,0)
                            FROM permit_lines pl
                              JOIN deliveries d ON d.id=@did
                              LEFT JOIN delivery_lines dl ON dl.delivery_id=d.id AND (dl.permit_line_id=pl.id OR dl.code=pl.code)
                            WHERE pl.permit_id=d.permit_id ORDER BY pl.line_no";
        var a = cmd.CreateParameter(); a.ParameterName = "@did"; a.Value = deliveryId; cmd.Parameters.Add(a);
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        while (r.Read())
        {
            double pb = r.Dbl(2), pq = r.Dbl(3), db = r.Dbl(4), dq = r.Dbl(5);
            double fb = db - pb, fq = dq - pq;
            string st = (System.Math.Abs(fb) < 1e-6 && System.Math.Abs(fq) < 1e-6) ? "مطابق" : (fb < 0 ? "عجز/نقص" : "زيادة");
            list.Add(new[] { r.Str(0), r.Str(1), $"{pb:N0}", $"{pq:N2}", $"{db:N0}", $"{dq:N2}",
                             $"{fb:+0;-0;0}", $"{fq:+0.##;-0.##;0}", st });
        }
        return list;
    }

    /// <summary>بيان المبيعات بالمتر المربع (مطابق sales_statement_m2): لكل عميل م² بالفرز (أول/ثاني/تجاري/رابع) + الإجمالي.
    /// المصدر: إذون التسليم اللي خرجت فعلًا (خرجت/معتمد للفوترة/تمت الفوترة) قناة محلي.</summary>
    public static List<string[]> SalesStatementRows()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT COALESCE(cu.name,''),
              SUM(CASE WHEN dl.sorting='أول' THEN dl.qty ELSE 0 END),
              SUM(CASE WHEN dl.sorting='ثاني' THEN dl.qty ELSE 0 END),
              SUM(CASE WHEN dl.sorting='تجاري' THEN dl.qty ELSE 0 END),
              SUM(CASE WHEN dl.sorting NOT IN ('أول','ثاني','تجاري') THEN dl.qty ELSE 0 END),
              SUM(dl.qty)
            FROM delivery_lines dl
              JOIN deliveries d ON d.id=dl.delivery_id
              LEFT JOIN permits p ON p.id=d.permit_id
              LEFT JOIN customers cu ON cu.id=d.customer_id
            WHERE d.status IN ('خرجت','معتمد للفوترة','تمت الفوترة') AND COALESCE(p.channel,'local')='local'
            GROUP BY d.customer_id HAVING SUM(dl.qty) > 0 ORDER BY SUM(dl.qty) DESC";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.Str(0), $"{r.Dbl(1):N2}", $"{r.Dbl(2):N2}",
                             $"{r.Dbl(3):N2}", $"{r.Dbl(4):N2}", $"{r.Dbl(5):N2}" });
        return list;
    }

    /// <summary>سجل سعر صرف الدولار: [التاريخ, العملة, السعر (ج/$), بواسطة].</summary>
    public static List<string[]> ExchangeRateRows()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT COALESCE(date,''), COALESCE(currency,'USD'), rate, COALESCE(by,'') FROM exchange_rates ORDER BY id DESC";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        while (r.Read()) list.Add(new[] { r.Str(0), r.Str(1), $"{r.Dbl(2):N2}", r.Str(3) });
        return list;
    }

    /// <summary>تصاريح قناة معيّنة مفلترة بالحالة.</summary>
    private static List<string[]> ChannelPermitsByStatus(string channel, params string[] statuses)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        string where = "p.channel=@ch";
        var pc = cmd.CreateParameter(); pc.ParameterName = "@ch"; pc.Value = channel; cmd.Parameters.Add(pc);
        if (statuses.Length > 0)
        {
            var ps = statuses.Select((_, i) => "@s" + i);
            where += " AND p.status IN (" + string.Join(",", ps) + ")";
            for (int i = 0; i < statuses.Length; i++) { var p = cmd.CreateParameter(); p.ParameterName = "@s" + i; p.Value = statuses[i]; cmd.Parameters.Add(p); }
        }
        cmd.CommandText = $@"SELECT p.number,p.date,COALESCE(cu.name,''),p.total,p.status
                            FROM permits p LEFT JOIN customers cu ON cu.id=p.customer_id WHERE {where} ORDER BY p.id DESC";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        while (r.Read()) list.Add(new[] { r.Str(0), r.Str(1), r.Str(2), $"{r.Dbl(3):N0}", r.Str(4) });
        return list;
    }

    /// <summary>أرشيف إذون التسليم (مطابق archive_list): [رقم, المرجع, العميل, المحافظة, التاريخ, الإجمالي, حالة الخروج].</summary>
    public static List<string[]> ArchiveRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT number,ref,customer,governorate,date,total,exit_status FROM archive_deliveries ORDER BY id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.Str(0), r.IsDBNull(1)?"":r.Str(1), r.Str(2), r.IsDBNull(3)?"":r.Str(3),
                             r.IsDBNull(4)?"":r.Str(4), $"{r.Dbl(5):N0}", r.IsDBNull(6)?"":r.Str(6) });
        return list;
    }

    /// <summary>استعلام منصرف الأصناف بإذون (delivery_lines): [كود, الصنف, الكمية (م²), رقم الإذن].</summary>
    public static List<string[]> DispensedRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT l.code, l.description, l.qty, d.number
                            FROM delivery_lines l LEFT JOIN deliveries d ON d.id=l.delivery_id ORDER BY l.id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.IsDBNull(0)?"":r.Str(0), r.IsDBNull(1)?"":r.Str(1),
                             $"{r.Dbl(2):0.##}", r.IsDBNull(3)?"":r.Str(3) });
        return list;
    }

    /// <summary>المرتجعات (invoices kind=return): [رقم, العميل, الفاتورة الأصلية, القيمة, التاريخ].</summary>
    public static List<string[]> ReturnRows()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT i.number, COALESCE(cu.name,''), COALESCE((SELECT number FROM invoices o WHERE o.id=i.ref_invoice_id),'—'),
                                   i.total, i.date
                            FROM invoices i LEFT JOIN customers cu ON cu.id=i.customer_id
                            WHERE i.kind='return' ORDER BY i.id DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<string[]>();
        while (r.Read())
            list.Add(new[] { r.Str(0), r.Str(1), r.Str(2), $"{r.Dbl(3):N0}", r.Str(4) });
        return list;
    }

    // ===================== النقدية =====================
    public static List<string[]> CashInvoiceRows()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT i.number,COALESCE(cu.name,''),i.date,
                                   (SELECT COUNT(*) FROM invoice_lines l WHERE l.invoice_id=i.id), i.total, i.status
                            FROM invoices i LEFT JOIN customers cu ON cu.id=i.customer_id WHERE i.channel='cash' ORDER BY i.id DESC";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        while (r.Read()) list.Add(new[] { r.Str(0), r.Str(1), r.Str(2), r.Int(3).ToString(), $"{r.Dbl(4):N0}", r.Str(5) });
        return list;
    }
    public static List<string[]> CashPermitRows() => ChannelPermits("cash");

    // ===================== التصدير =====================
    /// <summary>فواتير التصدير بالدولار (currency=USD): [رقم, الوكيل, الدولة, التاريخ, الإجمالي $, الحالة].</summary>
    public static List<string[]> ExportInvoiceRows()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT i.number,COALESCE(cu.name,''),COALESCE(cu.country,''),i.date,i.total,i.status
                            FROM invoices i LEFT JOIN customers cu ON cu.id=i.customer_id WHERE i.channel='export' ORDER BY i.id DESC";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        while (r.Read()) list.Add(new[] { r.Str(0), r.Str(1), r.Str(2), r.Str(3), $"$ {r.Dbl(4):N0}", r.Str(5) });
        return list;
    }
    public static List<string[]> ExportAgentRows()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(NULLIF(old_code,''),'EX-'||id),name,country,phone FROM customers WHERE kind='export' ORDER BY name";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        while (r.Read()) list.Add(new[] { r.Str(0), r.Str(1), r.IsDBNull(2)?"":r.Str(2), r.IsDBNull(3)?"":r.Str(3) });
        return list;
    }
    public static List<string[]> ExportPermitRows() => ChannelPermits("export");

    private static List<string[]> ChannelPermits(string channel)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT p.number,p.date,COALESCE(cu.name,''),p.total,p.status
                            FROM permits p LEFT JOIN customers cu ON cu.id=p.customer_id WHERE p.channel=@ch ORDER BY p.id DESC";
        var pr = cmd.CreateParameter(); pr.ParameterName = "@ch"; pr.Value = channel; cmd.Parameters.Add(pr);
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        while (r.Read()) list.Add(new[] { r.Str(0), r.Str(1), r.Str(2), $"{r.Dbl(3):N0}", r.Str(4) });
        return list;
    }

    // ===================== المخازن =====================
    /// <summary>أرصدة المخزون: [كود, الصنف, الرصيد (م²)] = مجموع حركات الصنف (warehouses.wh balance).</summary>
    public static List<string[]> StockRows()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT it.code, it.name, COALESCE(SUM(m.qty),0)
                            FROM items it LEFT JOIN stock_moves m ON m.item_id=it.id
                            GROUP BY it.id ORDER BY it.code";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        while (r.Read()) list.Add(new[] { r.Str(0), r.Str(1), $"{r.Dbl(2):N0}" });
        return list;
    }

    // ===================== الشؤون (المرتب) — بالمنطق المتحقّق =====================
    /// <summary>المرتب الشهري (hr.compute_payroll المتحقّق): [كود, اسم الموظف, الشامل, الأداء, تأمين الموظف, الصافي].</summary>
    public static List<string[]> PayrollRows()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT e.code, e.name, p.taminat, p.shamel, p.adaa, p.arbah, p.company_ins,
                                   p.days_absence, p.delays, p.clinic, p.days_sick
                            FROM employees e JOIN payroll_entries p ON p.employee_id=e.id ORDER BY e.code";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        while (r.Read())
        {
            var inp = new VeneziaErp.Logic.Hr.SalaryInput
            {
                Taminat = r.Dbl(2), Shamel = r.Dbl(3), Adaa = r.Dbl(4), Arbah = r.Dbl(5),
                CompanyIns = r.Dbl(6), DaysAbsence = r.Dbl(7), Delays = r.Dbl(8),
                Clinic = r.Dbl(9), DaysSick = r.Dbl(10)
            };
            var p = VeneziaErp.Logic.Hr.ComputePayroll(inp);
            list.Add(new[] { r.Str(0), r.Str(1), $"{inp.Shamel:N0}", $"{inp.Adaa:N0}", $"{p.InsEmp:N2}", $"{p.Net:N2}" });
        }
        return list;
    }
    public static List<string[]> EmployeeRows()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT code,name,form_emp,job,shift FROM employees ORDER BY code";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        while (r.Read()) list.Add(new[] { r.Str(0), r.Str(1), r.IsDBNull(2)?"":r.Str(2), r.IsDBNull(3)?"":r.Str(3), r.IsDBNull(4)?"":r.Str(4) });
        return list;
    }

    // ===================== التكاليف — بالمنطق المتحقّق =====================
    /// <summary>حاسبة تكلفة التعبئة للمتر (costing.meter_cost_from_bom المتحقّق): [المقاس, كرتون/م², بالتة/م², إجمالي التعبئة/م²].</summary>
    public static List<string[]> CostBomRows()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT size,carton_price,carton_meters,cartons_per_pallet,pallet_price,waste_pct FROM cost_bom ORDER BY size";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        while (r.Read())
        {
            var m = VeneziaErp.Logic.Costing.MeterCostFromBom(r.Dbl(1), r.Dbl(2), r.Dbl(3), r.Dbl(4), r.Dbl(5));
            list.Add(new[] { r.Str(0), $"{m.CartonPerM:0.##}", $"{m.PalletPerM:0.##}", $"{m.TotalPerM:0.##}" });
        }
        return list;
    }

    // ===================== المالية — بالمنطق المتحقّق =====================
    /// <summary>الأصول الثابتة والإهلاك (finance.asset_depreciation المتحقّق): [رقم, الأصل, التكلفة, الشهري, المجمع, الدفترية].</summary>
    public static List<string[]> AssetRows()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT number,name,cost,salvage,life_years,purchase_date FROM fixed_assets WHERE status='مسجل' ORDER BY id";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        while (r.Read())
        {
            var pd = (r.IsDBNull(5) ? "2020-01" : r.Str(5)).Split('-');
            int py = pd.Length > 0 ? int.Parse(pd[0]) : 2020, pm = pd.Length > 1 ? int.Parse(pd[1]) : 1;
            var d = VeneziaErp.Logic.Finance.AssetDepreciation(r.Dbl(2), r.Dbl(3), r.Int(4), py, pm, 2026, 12);
            list.Add(new[] { r.Str(0), r.Str(1), $"{r.Dbl(2):N0}", $"{d.Monthly:N0}", $"{d.Accumulated:N0}", $"{d.Book:N0}" });
        }
        return list;
    }
    public static List<string[]> AccountRows()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT name,kind FROM account_nodes ORDER BY sort,id";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        while (r.Read()) list.Add(new[] { r.Str(0), r.Str(1) == "main" ? "رئيسي" : "فرعي" });
        return list;
    }

    // ================================================ إدخال التصريح (save_permit)
    /// <summary>بيانات صنف محلولة بالكود — للفورمة (fallback للسعر/المتر/الفرز).</summary>
    public sealed record ItemInfo(long Id, string Code, string Name, string Size, string Sorting,
        string Color, double MetersPerBox, double Price);

    /// <summary>قايمة العملاء للـ dropdown: (id, الاسم).</summary>
    public static List<(long Id, string Name)> CustomerList()
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,name FROM customers ORDER BY name";
        using var r = cmd.ExecuteReader(); var list = new List<(long, string)>();
        while (r.Read()) list.Add((r.Lng(0), r.Str(1)));
        return list;
    }

    /// <summary>إحصائيات الأصناف (item_stats): إجمالي، نشط، موقوف، أرضيات، حوائط، ديكور.</summary>
    public static (int Total, int Active, int Disabled, int Floors, int Walls, int Decor) ItemStats()
    {
        using var c = Open();
        int Cnt(string where)
        {
            using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT COUNT(*) FROM items" + (where.Length > 0 ? " WHERE " + where : "");
            return Convert.ToInt32(cmd.ExecuteScalar());
        }
        int total = Cnt(""), active = Cnt("COALESCE(active,1)=1");
        // تجميع حسب النوع
        int floors = 0, walls = 0, decor = 0;
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT COALESCE(kind,''), COUNT(*) FROM items GROUP BY kind";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                string k = r.Str(0); int n = r.Int(1);
                if (k.Contains("أرض") || k.Contains("ارض")) floors += n;
                if (k.Contains("حوائط") || k.Contains("حائط")) walls += n;
                if (k.Contains("ديكور")) decor += n;
            }
        }
        return (total, active, total - active, floors, walls, decor);
    }

    /// <summary>GS1 ناقص = فاضي أو مش أرقام أو أقل من 8 أرقام (gs1_missing).</summary>
    public static bool Gs1Missing(string? g)
    {
        g = (g ?? "").Trim();
        return !(g.Length >= 8 && g.All(char.IsDigit));
    }

    /// <summary>
    /// صفوف دليل الأصناف مع الفلاتر: النشط بس + من غير GS1 بس — نفس reload في بايثون.
    /// نفس أعمدة ItemRows.
    /// </summary>
    public static List<string[]> ItemRowsFiltered(bool activeOnly, bool noGs1)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT i.code,i.name,i.size,i.kind,i.sorting,i.color,i.meters_per_box,i.price,i.pricing_spec,i.gs1,i.active,
            COALESCE((SELECT SUM(sm.boxes) FROM stock_moves sm JOIN warehouses w ON w.id=sm.warehouse_id WHERE sm.item_id=i.id AND w.kind='finished'),0)
            FROM items i" + (activeOnly ? " WHERE COALESCE(i.active,1)=1" : "") + " ORDER BY i.code";
        using var r = cmd.ExecuteReader(); var list = new List<string[]>();
        string S(int i) => r.IsDBNull(i) ? "" : r.Str(i);
        while (r.Read())
        {
            string gs1 = S(9);
            if (noGs1 && !Gs1Missing(gs1)) continue;
            list.Add(new[] { S(0), S(1), S(2), S(3), S(4), S(5),
                $"{r.Dbl(6):0.##}", $"{r.Dbl(7):N2}", S(8), gs1,
                (r.IsDBNull(10) || r.Int(10) != 0) ? "نشط" : "معطل",
                $"{r.Dbl(11):0.##}" });
        }
        return list;
    }

    /// <summary>كل حقول صنف للتعديل (ItemDialog).</summary>
    public sealed class ItemFull
    {
        public long Id; public string Code = "", Gs1 = "", Name = "", Size = "", Category = "", Kind = "", Sorting = "", PricingSpec = "", Color = "";
        public double TilesPerBox, MetersPerBox, Price, PriceUsd, MinStock; public bool Active = true;
    }

    public static ItemFull? ItemFullById(long id)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT id,code,gs1,name,size,category,kind,sorting,pricing_spec,color,
            tiles_per_box,meters_per_box,price,price_usd,min_stock,active FROM items WHERE id=@id";
        var p = cmd.CreateParameter(); p.ParameterName = "@id"; p.Value = id; cmd.Parameters.Add(p);
        using var r = cmd.ExecuteReader(); if (!r.Read()) return null;
        string S(int i) => r.IsDBNull(i) ? "" : r.Str(i);
        double D(int i) => r.IsDBNull(i) ? 0 : r.Dbl(i);
        return new ItemFull { Id = r.Lng(0), Code = S(1), Gs1 = S(2), Name = S(3), Size = S(4), Category = S(5),
            Kind = S(6), Sorting = S(7), PricingSpec = S(8), Color = S(9), TilesPerBox = D(10), MetersPerBox = D(11),
            Price = D(12), PriceUsd = D(13), MinStock = D(14), Active = r.IsDBNull(15) || r.Int(15) != 0 };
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
                tiles_per_box,meters_per_box,price,price_usd,min_stock,active)
                VALUES(@code,@gs1,@name,@size,@cat,@kind,@sort,@spec,@color,@tiles,@m,@price,@usd,@min,@active)";
        else
            cmd.CommandText = @"UPDATE items SET code=@code,gs1=@gs1,name=@name,size=@size,category=@cat,kind=@kind,
                sorting=@sort,pricing_spec=@spec,color=@color,tiles_per_box=@tiles,meters_per_box=@m,
                price=@price,price_usd=@usd,min_stock=@min,active=@active WHERE id=@id";
        void A(string k, object v) { var p = cmd.CreateParameter(); p.ParameterName = k; p.Value = v; cmd.Parameters.Add(p); }
        A("@code", code); A("@gs1", gs1); A("@name", it.Name.Trim()); A("@size", it.Size.Trim()); A("@cat", it.Category.Trim());
        A("@kind", it.Kind.Trim()); A("@sort", sorting); A("@spec", it.PricingSpec.Trim()); A("@color", it.Color.Trim());
        A("@tiles", it.TilesPerBox); A("@m", it.MetersPerBox); A("@price", it.Price); A("@usd", it.PriceUsd);
        A("@min", it.MinStock); A("@active", it.Active ? 1 : 0);
        if (it.Id != 0) A("@id", it.Id);
        cmd.ExecuteNonQuery();
        return null;
    }

    static bool ItemHasMovements(DbConnection c, long id)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT EXISTS(SELECT 1 FROM invoice_lines WHERE item_id=@id)
            OR EXISTS(SELECT 1 FROM permit_lines WHERE item_id=@id)
            OR EXISTS(SELECT 1 FROM delivery_lines WHERE item_id=@id)
            OR EXISTS(SELECT 1 FROM stock_moves WHERE item_id=@id)";
        var p = cmd.CreateParameter(); p.ParameterName = "@id"; p.Value = id; cmd.Parameters.Add(p);
        return Convert.ToInt32(cmd.ExecuteScalar()) != 0;
    }

    /// <summary>
    /// حذف أصناف (delete_items): اللي عليهم حركات بيتعملوا «معطل» بدل الحذف. بيرجّع (محذوف، معطّل).
    /// </summary>
    public static (int Deleted, int Deactivated) DeleteItems(IEnumerable<long> ids)
    {
        using var c = Open(); using var tx = c.BeginTransaction();
        int deleted = 0, skipped = 0;
        foreach (var id in ids)
        {
            if (ItemHasMovements(c, id))
            {
                using var up = c.CreateCommand(); up.CommandText = "UPDATE items SET active=0 WHERE id=@id";
                var p = up.CreateParameter(); p.ParameterName = "@id"; p.Value = id; up.Parameters.Add(p);
                up.ExecuteNonQuery(); skipped++;
            }
            else
            {
                using var del = c.CreateCommand(); del.CommandText = "DELETE FROM items WHERE id=@id";
                var p = del.CreateParameter(); p.ParameterName = "@id"; p.Value = id; del.Parameters.Add(p);
                deleted += del.ExecuteNonQuery();
            }
        }
        tx.Commit();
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

    /// <summary>بحث صنف بالكود أو الباركود GS1 (زي scan_add).</summary>
    public static ItemInfo? ItemByCodeOrGs1(string text)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT id,code,name,size,sorting,color,meters_per_box,price FROM items
                            WHERE UPPER(code)=UPPER(@t) OR gs1=@t LIMIT 1";
        var p = cmd.CreateParameter(); p.ParameterName = "@t"; p.Value = text; cmd.Parameters.Add(p);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        return new ItemInfo(r.Lng(0), r.Str(1), r.IsDBNull(2) ? "" : r.Str(2),
            r.IsDBNull(3) ? "" : r.Str(3), r.IsDBNull(4) ? "" : r.Str(4),
            r.IsDBNull(5) ? "" : r.Str(5), r.IsDBNull(6) ? 0 : r.Dbl(6), r.IsDBNull(7) ? 0 : r.Dbl(7));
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

    static string Pref(DbConnection c, string key, string def)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT value FROM settings WHERE [key]=@k";
        var p = cmd.CreateParameter(); p.ParameterName = "@k"; p.Value = key; cmd.Parameters.Add(p);
        var v = cmd.ExecuteScalar() as string;
        return string.IsNullOrEmpty(v) ? def : v;
    }

    /// <summary>
    /// رقم تسلسلي تالي (نفس db.next_number): بادئة من الإعدادات + عدّاد، بيتخطّى أي رقم موجود
    /// في العمود المحدّد من الجدول المحدّد، وبيحدّث العدّاد.
    /// </summary>
    static string NextNumber(DbConnection c, string nextKey, string prefixKey,
        string defPrefix, string table, string col)
    {
        string prefix = Pref(c, prefixKey, defPrefix);
        int n;
        using (var g = c.CreateCommand())
        {
            g.CommandText = "SELECT value FROM settings WHERE [key]=@k";
            var pk = g.CreateParameter(); pk.ParameterName = "@k"; pk.Value = nextKey; g.Parameters.Add(pk);
            n = int.TryParse(g.ExecuteScalar() as string, out var x) ? x : 1;
        }
        while (true)
        {
            using var chk = c.CreateCommand();
            chk.CommandText = $"SELECT 1 FROM {table} WHERE {col}=@num LIMIT 1";
            var p = chk.CreateParameter(); p.ParameterName = "@num"; p.Value = $"{prefix}{n}"; chk.Parameters.Add(p);
            if (chk.ExecuteScalar() == null) break;
            n++;
        }
        string number = $"{prefix}{n}";
        using (var up = c.CreateCommand())
        {
            up.CommandText = _cfg.IsMssql
                ? "UPDATE settings SET value=@v WHERE [key]=@k; IF @@ROWCOUNT=0 INSERT INTO settings([key],value) VALUES(@k,@v);"
                : "INSERT INTO settings([key],value) VALUES(@k,@v) ON CONFLICT([key]) DO UPDATE SET value=@v";
            var pk = up.CreateParameter(); pk.ParameterName = "@k"; pk.Value = nextKey; up.Parameters.Add(pk);
            var pv = up.CreateParameter(); pv.ParameterName = "@v"; pv.Value = (n + 1).ToString(); up.Parameters.Add(pv);
            up.ExecuteNonQuery();
        }
        return number;
    }

    static string NextPermitNumber(DbConnection c)
        => NextNumber(c, "pe_next", "pe_prefix", "Pe-", "permits", "number");

    /// <summary>
    /// حفظ تصريح جديد — منقول من cycle.save_permit: بيبني الأرقام بـ Cycle.BuildPermit (المتحقّق)،
    /// بياخد رقم تصريح، بيدخل الهيدر والسطور في قاعدة البيانات. submit=true → بانتظار الاعتماد.
    /// بيرجّع (id, number). بيرمي CycleError لو التصريح فاضي أو فرز تصدير غلط.
    /// </summary>
    public static (long Id, string Number) SavePermit(string date, long customerId, string payment,
        string notes, string channel, IEnumerable<Logic.Cycle.PermitLineInput> inputs, bool submit, string userName = "")
    {
        var build = Logic.Cycle.BuildPermit(inputs, channel);   // بيتحقق ويحسب — قبل أي كتابة
        using var c = Open();
        using var tx = c.BeginTransaction();
        string number = NextPermitNumber(c);
        // النقدي والتصدير بيعتمدوا نفسهم عند الإرسال (instant_approve) — زي cycle.py؛ الآجل بيروح لاعتماد الحسابات
        string status = submit
            ? ((channel == "cash" || channel == "export") ? Logic.Cycle.P_APPROVED : Logic.Cycle.P_PENDING)
            : Logic.Cycle.P_DRAFT;
        string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        string currency = channel == "export" ? "USD" : "EGP";
        long id;
        using (var ins = c.CreateCommand())
        {
            ins.CommandText = @"INSERT INTO permits(number,date,customer_id,channel,payment,notes,currency,status,
                subtotal,discount,vat,total,boxes,meters,created_by,created_at,submitted_at)
                VALUES(@num,@date,@cust,@ch,@pay,@notes,@cur,@st,@sub,@disc,@vat,@tot,@bx,@mt,@by,@ca,@sa);" + LastIdSql();
            void A(string k, object v) { var p = ins.CreateParameter(); p.ParameterName = k; p.Value = v; ins.Parameters.Add(p); }
            A("@num", number); A("@date", date); A("@cust", customerId); A("@ch", channel); A("@pay", payment);
            A("@notes", notes ?? ""); A("@cur", currency); A("@st", status);
            A("@sub", build.Subtotal); A("@disc", build.Discount); A("@vat", build.Vat); A("@tot", build.Total);
            A("@bx", build.Boxes); A("@mt", build.Meters); A("@by", userName);
            A("@ca", now); A("@sa", submit ? now : (object)DBNull.Value);
            id = (long)(ins.ExecuteScalar() ?? 0L);
        }
        foreach (var ln in build.Lines)
        {
            var info = ItemByCode(ln.Code);
            using var li = c.CreateCommand();
            li.CommandText = @"INSERT INTO permit_lines(permit_id,line_no,item_id,code,description,size,sorting,color,tone,
                m_per_box,boxes,qty,unit_price,discount_pct,net,vat_rate,vat,total)
                VALUES(@pid,@no,@item,@code,@desc,@size,@sort,@color,@tone,@mpb,@bx,@qty,@price,@disc,@net,@vr,@vat,@tot)";
            void A(string k, object v) { var p = li.CreateParameter(); p.ParameterName = k; p.Value = v; li.Parameters.Add(p); }
            A("@pid", id); A("@no", ln.LineNo); A("@item", info != null ? info.Id : (object)DBNull.Value);
            A("@code", ln.Code); A("@desc", string.IsNullOrEmpty(ln.Description) ? (info?.Name ?? "") : ln.Description);
            A("@size", string.IsNullOrEmpty(ln.Size) ? (info?.Size ?? "") : ln.Size);
            A("@sort", ln.Sorting); A("@color", string.IsNullOrEmpty(ln.Color) ? (info?.Color ?? "") : ln.Color);
            A("@tone", ln.Tone); A("@mpb", ln.MPerBox); A("@bx", ln.Boxes); A("@qty", ln.Qty);
            A("@price", ln.UnitPrice); A("@disc", ln.DiscountPct); A("@net", ln.Net);
            A("@vr", ln.VatRate); A("@vat", ln.Vat); A("@tot", ln.Total);
            li.ExecuteNonQuery();
        }
        tx.Commit();
        return (id, number);
    }

    // ================================================ انتقالات الدورة (DB)
    static void SetPermitStatus(DbConnection c, long id, string status,
        string? extraSet = null, params (string, object)[] ps)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"UPDATE permits SET status=@st{(extraSet != null ? ", " + extraSet : "")} WHERE id=@id";
        var a = cmd.CreateParameter(); a.ParameterName = "@st"; a.Value = status; cmd.Parameters.Add(a);
        var b = cmd.CreateParameter(); b.ParameterName = "@id"; b.Value = id; cmd.Parameters.Add(b);
        foreach (var (k, v) in ps) { var p = cmd.CreateParameter(); p.ParameterName = k; p.Value = v; cmd.Parameters.Add(p); }
        cmd.ExecuteNonQuery();
    }

    static string PermitStatusOf(DbConnection c, long id)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT status FROM permits WHERE id=@id";
        var p = cmd.CreateParameter(); p.ParameterName = "@id"; p.Value = id; cmd.Parameters.Add(p);
        return cmd.ExecuteScalar() as string ?? "";
    }

    static string Now() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

    /// <summary>هيدر التصريح للفورمة: (رقم، اسم العميل، طريقة الدفع، معتمده).</summary>
    public static (string Number, string Customer, string Payment, string ApprovedBy) PermitHeader(long permitId)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT p.number, COALESCE(cu.name,''), COALESCE(p.payment,'آجل'), COALESCE(p.approved_by,'')
                            FROM permits p LEFT JOIN customers cu ON cu.id=p.customer_id WHERE p.id=@id";
        var pr = cmd.CreateParameter(); pr.ParameterName = "@id"; pr.Value = permitId; cmd.Parameters.Add(pr);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return ("", "", "آجل", "");
        return (r.Str(0), r.Str(1), r.Str(2), r.Str(3));
    }

    /// <summary>id التصريح من رقمه (للأزرار اللي بتشتغل على الصف المختار).</summary>
    public static long PermitIdByNumber(string number)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id FROM permits WHERE number=@n";
        var p = cmd.CreateParameter(); p.ParameterName = "@n"; p.Value = number; cmd.Parameters.Add(p);
        return cmd.ExecuteScalar() is long id ? id : 0;
    }

    /// <summary>id الفاتورة من رقمها.</summary>
    public static long InvoiceIdByNumber(string number)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id FROM invoices WHERE number=@n";
        var p = cmd.CreateParameter(); p.ParameterName = "@n"; p.Value = number; cmd.Parameters.Add(p);
        return cmd.ExecuteScalar() is long id ? id : 0;
    }

    /// <summary>id إذن التسليم من رقمه.</summary>
    public static long DeliveryIdByNumber(string number)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id FROM deliveries WHERE number=@n";
        var p = cmd.CreateParameter(); p.ParameterName = "@n"; p.Value = number; cmd.Parameters.Add(p);
        return cmd.ExecuteScalar() is long id ? id : 0;
    }

    /// <summary>تقديم تصريح للاعتماد (submit_permits): مسودة/مرفوض → بانتظار الاعتماد.</summary>
    public static void SubmitPermit(long permitId)
    {
        using var c = Open();
        string st = PermitStatusOf(c, permitId);
        Logic.Cycle.Submit(st);   // بيرمي لو الحالة غلط
        SetPermitStatus(c, permitId, Logic.Cycle.P_PENDING, "submitted_at=@sa", ("@sa", Now()));
    }

    /// <summary>اعتماد تصريح (approve_permits): بانتظار الاعتماد → معتمد.</summary>
    public static void ApprovePermit(long permitId, string user = "")
    {
        using var c = Open();
        string st = PermitStatusOf(c, permitId);
        Logic.Cycle.Approve(st);
        SetPermitStatus(c, permitId, Logic.Cycle.P_APPROVED, "approved_by=@by, approved_at=@at, reject_reason=''",
            ("@by", user), ("@at", Now()));
    }

    /// <summary>اعتماد كل التصاريح المحلية المنتظرة (اعتماد كل الظاهر) — بيرجّع عدد اللي اتعمد.</summary>
    public static int ApproveAllPendingLocal(string user = "")
    {
        using var c = Open();
        var ids = new List<long>();
        using (var q = c.CreateCommand())
        {
            q.CommandText = "SELECT id FROM permits WHERE COALESCE(channel,'local')='local' AND status='بانتظار الاعتماد'";
            using var r = q.ExecuteReader(); while (r.Read()) ids.Add(r.Lng(0));
        }
        int n = 0;
        foreach (var id in ids)
        {
            SetPermitStatus(c, id, Logic.Cycle.P_APPROVED, "approved_by=@by, approved_at=@at, reject_reason=''",
                ("@by", user), ("@at", Now()));
            n++;
        }
        return n;
    }

    /// <summary>رفض تصريح (reject_permit): → مرفوض بسبب.</summary>
    public static void RejectPermit(long permitId, string reason, string user = "")
    {
        using var c = Open();
        string st = PermitStatusOf(c, permitId);
        Logic.Cycle.Reject(st);
        SetPermitStatus(c, permitId, Logic.Cycle.P_REJECTED, "reject_reason=@r", ("@r", reason));
    }

    /// <summary>توجيه إذن الصرف للمخزن (direct_to_warehouse): معتمد/جزئي وغير موجّه → wh_released=1.</summary>
    public static bool DirectToWarehouse(long permitId, string user = "")
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"UPDATE permits SET wh_released=1, released_by=@by, released_at=@at
            WHERE id=@id AND status IN (@ap,@pa) AND COALESCE(wh_released,0)=0";
        void A(string k, object v) { var p = cmd.CreateParameter(); p.ParameterName = k; p.Value = v; cmd.Parameters.Add(p); }
        A("@by", user); A("@at", Now()); A("@id", permitId);
        A("@ap", Logic.Cycle.P_APPROVED); A("@pa", Logic.Cycle.P_PARTIAL);
        return cmd.ExecuteNonQuery() > 0;
    }

    /// <summary>سطور التصريح الباقية للصرف (permit_remaining) — لفورمة إذن التسليم.</summary>
    public static List<Logic.Cycle.DeliveryLineInput> PermitRemaining(long permitId)
    {
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT id,item_id,code,description,size,sorting,color,tone,m_per_box,boxes,qty,
            delivered_boxes,delivered_qty,unit_price,discount_pct,vat_rate FROM permit_lines WHERE permit_id=@id ORDER BY line_no";
        var p = cmd.CreateParameter(); p.ParameterName = "@id"; p.Value = permitId; cmd.Parameters.Add(p);
        using var r = cmd.ExecuteReader(); var list = new List<Logic.Cycle.DeliveryLineInput>();
        double D(int i) => r.IsDBNull(i) ? 0 : r.Dbl(i);
        string S(int i) => r.IsDBNull(i) ? "" : r.Str(i);
        while (r.Read())
            list.Add(new Logic.Cycle.DeliveryLineInput
            {
                LineId = r.Lng(0), ItemId = r.IsDBNull(1) ? 0 : r.Lng(1), Code = S(2),
                Description = S(3), Size = S(4), Sorting = S(5), Color = S(6), Tone = S(7),
                MPerBox = D(8), Boxes = D(9), Qty = D(10), DeliveredBoxes = D(11), DeliveredQty = D(12),
                UnitPrice = D(13), DiscountPct = D(14), VatRate = r.IsDBNull(15) ? 14 : r.Dbl(15),
            });
        return list;
    }

    /// <summary>
    /// إنشاء إذن تسليم (create_delivery): المخزن بيصرف — بيبني بـ BuildDelivery المتحقّق،
    /// بياخد رقم De- و CP-، بيدخل الإذن وسطوره، بيخصم من المخزون (stock_moves سالبة)،
    /// بيحدّث المصروف في سطور التصريح وحالته (جزئي/كامل). بيرجّع (id, number).
    /// </summary>
    public static (long Id, string Number) CreateDelivery(long permitId, Dictionary<long, double> boxesPerLine,
        string car = "", string driver = "", string driverPhone = "", string notes = "", string user = "")
    {
        using var c = Open();
        // الحالة لازم تكون معتمد/جزئي
        string st = PermitStatusOf(c, permitId);
        if (st != Logic.Cycle.P_APPROVED && st != Logic.Cycle.P_PARTIAL)
            throw new Logic.Cycle.CycleError($"التصريح حالته «{st}» — لازم يكون معتمد من الحسابات");

        var lines = PermitRemaining(permitId);
        foreach (var l in lines) l.DispenseBoxes = boxesPerLine.TryGetValue(l.LineId, out var b) ? b : 0;
        var build = Logic.Cycle.BuildDelivery(lines);   // بيتحقق ويحسب — قبل أي كتابة

        using var tx = c.BeginTransaction();
        string number = NextNumber(c, "de_next", "de_prefix", "De-", "deliveries", "number");
        string cp = NextNumber(c, "cp_next", "cp_prefix", "CP-", "deliveries", "cp_number");
        string date = DateTime.Today.ToString("yyyy-MM-dd");
        long whId = 1;
        long did;
        using (var ins = c.CreateCommand())
        {
            ins.CommandText = @"INSERT INTO deliveries(number,cp_number,permit_id,customer_id,warehouse_id,date,car,driver,
                driver_phone,notes,created_by,created_at,status,subtotal,discount,vat,total,boxes,meters)
                SELECT @num,@cp,@pid,customer_id,@wh,@date,@car,@drv,@ph,@notes,@by,@ca,@st,@sub,@disc,@vat,@tot,@bx,@mt
                FROM permits WHERE id=@pid;" + LastIdSql();
            void A(string k, object v) { var p = ins.CreateParameter(); p.ParameterName = k; p.Value = v; ins.Parameters.Add(p); }
            A("@num", number); A("@cp", cp); A("@pid", permitId); A("@wh", whId); A("@date", date);
            A("@car", car); A("@drv", driver); A("@ph", driverPhone); A("@notes", notes); A("@by", user); A("@ca", Now());
            A("@st", Logic.Cycle.D_ISSUED); A("@sub", build.Subtotal); A("@disc", build.Discount);
            A("@vat", build.Vat); A("@tot", build.Total); A("@bx", build.Boxes); A("@mt", build.Meters);
            did = (long)(ins.ExecuteScalar() ?? 0L);
        }
        int no = 0;
        foreach (var l in build.Lines)
        {
            no++;
            using (var li = c.CreateCommand())
            {
                li.CommandText = @"INSERT INTO delivery_lines(delivery_id,permit_line_id,line_no,item_id,code,description,size,
                    sorting,color,tone,m_per_box,boxes,qty,unit_price,discount_pct,net,vat_rate,vat,total)
                    VALUES(@d,@pl,@no,@item,@code,@desc,@size,@sort,@color,@tone,@mpb,@bx,@qty,@price,@disc,@net,@vr,@vat,@tot)";
                void A(string k, object v) { var p = li.CreateParameter(); p.ParameterName = k; p.Value = v; li.Parameters.Add(p); }
                A("@d", did); A("@pl", l.PermitLineId); A("@no", no); A("@item", l.ItemId == 0 ? (object)DBNull.Value : l.ItemId);
                A("@code", l.Code); A("@desc", l.Description); A("@size", l.Size); A("@sort", l.Sorting); A("@color", l.Color);
                A("@tone", l.Tone); A("@mpb", l.MPerBox); A("@bx", l.Boxes); A("@qty", l.Qty); A("@price", l.UnitPrice);
                A("@disc", l.DiscountPct); A("@net", l.Net); A("@vr", l.VatRate); A("@vat", l.Vat); A("@tot", l.Total);
                li.ExecuteNonQuery();
            }
            // تحديث المصروف في سطر التصريح
            using (var up = c.CreateCommand())
            {
                up.CommandText = "UPDATE permit_lines SET delivered_boxes=@db, delivered_qty=@dq WHERE id=@id";
                void A(string k, object v) { var p = up.CreateParameter(); p.ParameterName = k; p.Value = v; up.Parameters.Add(p); }
                A("@db", l.NewDeliveredBoxes); A("@dq", l.NewDeliveredQty); A("@id", l.PermitLineId);
                up.ExecuteNonQuery();
            }
            // خصم المخزون
            if (l.ItemId != 0)
            {
                using var sm = c.CreateCommand();
                sm.CommandText = @"INSERT INTO stock_moves(date,item_id,warehouse_id,qty,boxes,kind,notes,created_by,created_at)
                    VALUES(@date,@item,@wh,@qty,@bx,@kind,@notes,@by,@ca)";
                void A(string k, object v) { var p = sm.CreateParameter(); p.ParameterName = k; p.Value = v; sm.Parameters.Add(p); }
                A("@date", date); A("@item", l.ItemId); A("@wh", whId); A("@qty", l.StockQty); A("@bx", l.StockBoxes);
                A("@kind", "صرف تسليم"); A("@notes", $"{cp} / {number}"); A("@by", user); A("@ca", Now());
                sm.ExecuteNonQuery();
            }
        }
        SetPermitStatus(c, permitId, build.PermitStatus);
        tx.Commit();
        return (did, number);
    }

    static string DeliveryField(DbConnection c, long id, string col)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT {col} FROM deliveries WHERE id=@id";
        var p = cmd.CreateParameter(); p.ParameterName = "@id"; p.Value = id; cmd.Parameters.Add(p);
        return cmd.ExecuteScalar()?.ToString() ?? "";
    }

    /// <summary>
    /// المبيعات تطلّع الفاتورة (sales_issue): بتعمل فاتورة مسودة من إذن التسليم،
    /// والإذن يروح للأمن (بانتظار الخروج) أو للمراجعة لو خرج قبل كده. بيرجّع رقم الفاتورة.
    /// </summary>
    public static string SalesIssue(long deliveryId, string user = "")
    {
        using var c = Open();
        string st = DeliveryField(c, deliveryId, "status");
        if (st != Logic.Cycle.D_ISSUED) throw new Logic.Cycle.CycleError($"الإذن حالته «{st}»");
        using var tx = c.BeginTransaction();
        string number = MakeInvoiceFromDelivery(c, deliveryId, user, "مسودة");
        string exit = DeliveryField(c, deliveryId, "exit_at");
        string newSt = string.IsNullOrEmpty(exit) ? Logic.Cycle.D_WAIT : Logic.Cycle.D_OUT;
        using (var up = c.CreateCommand())
        {
            up.CommandText = "UPDATE deliveries SET status=@st WHERE id=@id";
            var a = up.CreateParameter(); a.ParameterName = "@st"; a.Value = newSt; up.Parameters.Add(a);
            var b = up.CreateParameter(); b.ParameterName = "@id"; b.Value = deliveryId; up.Parameters.Add(b);
            up.ExecuteNonQuery();
        }
        tx.Commit();
        return number;
    }

    /// <summary>بوابة الأمن: خروج الإذن (بانتظار الخروج → خرجت) + ختم وقت الخروج.</summary>
    public static void GateExit(long deliveryId, string user = "")
    {
        using var c = Open();
        string st = DeliveryField(c, deliveryId, "status");
        Logic.Cycle.GateExit(st);  // بيتحقق
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE deliveries SET status=@st, exit_by=@by, exit_at=@at WHERE id=@id";
        void A(string k, object v) { var p = cmd.CreateParameter(); p.ParameterName = k; p.Value = v; cmd.Parameters.Add(p); }
        A("@st", Logic.Cycle.D_OUT); A("@by", user); A("@at", Now()); A("@id", deliveryId);
        cmd.ExecuteNonQuery();
    }

    /// <summary>المراجعة تعتمد الإذن للفوترة (review_approve): خرجت → معتمد للفوترة.</summary>
    public static void ReviewApprove(long deliveryId, string user = "", string notes = "")
    {
        using var c = Open();
        string st = DeliveryField(c, deliveryId, "status");
        Logic.Cycle.Review(st);
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE deliveries SET status=@st, reviewed_by=@by, reviewed_at=@at, review_notes=@n WHERE id=@id";
        void A(string k, object v) { var p = cmd.CreateParameter(); p.ParameterName = k; p.Value = v; cmd.Parameters.Add(p); }
        A("@st", Logic.Cycle.D_APPROVED); A("@by", user); A("@at", Now()); A("@n", notes); A("@id", deliveryId);
        cmd.ExecuteNonQuery();
    }

    /// <summary>المراجعة ترجّع الإذن للتعديل (review_return): خرجت → مرتجع للمبيعات.</summary>
    public static void ReviewReturn(long deliveryId, string reason, string user = "")
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new Logic.Cycle.CycleError("اكتب سبب الرجوع");
        using var c = Open();
        string st = DeliveryField(c, deliveryId, "status");
        if (st != Logic.Cycle.D_OUT) throw new Logic.Cycle.CycleError($"الإذن حالته «{st}»");
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE deliveries SET status=@st, review_notes=@n, reviewed_by=@by, reviewed_at=@at WHERE id=@id";
        void A(string k, object v) { var p = cmd.CreateParameter(); p.ParameterName = k; p.Value = v; cmd.Parameters.Add(p); }
        A("@st", Logic.Cycle.D_FIX); A("@n", reason.Trim()); A("@by", user); A("@at", Now()); A("@id", deliveryId);
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// إصدار الفاتورة النهائية (issue_invoices/_finish): معتمد للفوترة → تمت الفوترة،
    /// والفاتورة المسودة تبقى نهائية بتاريخ اليوم. بيرجّع رقم الفاتورة.
    /// </summary>
    public static string IssueInvoice(long deliveryId, string user = "")
    {
        using var c = Open();
        string st = DeliveryField(c, deliveryId, "status");
        Logic.Cycle.Invoice(st);  // لازم معتمد للفوترة
        using var tx = c.BeginTransaction();
        string invId = DeliveryField(c, deliveryId, "invoice_id");
        string number;
        if (!string.IsNullOrEmpty(invId) && invId != "0")
        {
            // الفاتورة المسودة تبقى نهائية بتاريخ اليوم (_finish)
            using var up = c.CreateCommand();
            up.CommandText = "UPDATE invoices SET status='نهائية', date=@d WHERE id=@id AND status='مسودة'";
            var a = up.CreateParameter(); a.ParameterName = "@d"; a.Value = DateTime.Today.ToString("yyyy-MM-dd"); up.Parameters.Add(a);
            var b = up.CreateParameter(); b.ParameterName = "@id"; b.Value = long.Parse(invId); up.Parameters.Add(b);
            up.ExecuteNonQuery();
            number = InvoiceNumberById(c, long.Parse(invId));
        }
        else number = MakeInvoiceFromDelivery(c, deliveryId, user, "نهائية");

        using (var upd = c.CreateCommand())
        {
            upd.CommandText = "UPDATE deliveries SET status=@st WHERE id=@id";
            var a = upd.CreateParameter(); a.ParameterName = "@st"; a.Value = Logic.Cycle.D_INVOICED; upd.Parameters.Add(a);
            var b = upd.CreateParameter(); b.ParameterName = "@id"; b.Value = deliveryId; upd.Parameters.Add(b);
            upd.ExecuteNonQuery();
        }
        tx.Commit();
        return number;
    }

    static string InvoiceNumberById(DbConnection c, long id)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT number FROM invoices WHERE id=@id";
        var p = cmd.CreateParameter(); p.ParameterName = "@id"; p.Value = id; cmd.Parameters.Add(p);
        return cmd.ExecuteScalar() as string ?? "";
    }

    /// <summary>
    /// عمل فاتورة من إذن تسليم (_make_invoice): بتنسخ سطور وإجماليات الإذن للفاتورة،
    /// برقم حسب القناة (A- محلي، N- نقدي، E- تصدير)، وبتربط الإذن بالفاتورة.
    /// </summary>
    static string MakeInvoiceFromDelivery(DbConnection c, long deliveryId, string user, string status)
    {
        // بيانات الإذن + التصريح (القناة/الدفع/العملة)
        string channel, payment, currency; double rate; long customerId, whId;
        string cp, deNum, peNum; double sub, disc, vat, tot;
        using (var g = c.CreateCommand())
        {
            g.CommandText = @"SELECT d.customer_id,d.warehouse_id,d.cp_number,d.number,d.subtotal,d.discount,d.vat,d.total,
                COALESCE(p.channel,'local'),COALESCE(p.payment,'آجل'),COALESCE(p.currency,'EGP'),COALESCE(p.rate,1),COALESCE(p.number,'')
                FROM deliveries d LEFT JOIN permits p ON p.id=d.permit_id WHERE d.id=@id";
            var pp = g.CreateParameter(); pp.ParameterName = "@id"; pp.Value = deliveryId; g.Parameters.Add(pp);
            using var r = g.ExecuteReader(); r.Read();
            customerId = r.Lng(0); whId = r.IsDBNull(1) ? 1 : r.Lng(1); cp = r.Str(2); deNum = r.Str(3);
            sub = r.Dbl(4); disc = r.Dbl(5); vat = r.Dbl(6); tot = r.Dbl(7);
            channel = r.Str(8); payment = r.Str(9); currency = r.Str(10); rate = r.Dbl(11); peNum = r.Str(12);
        }
        (string nextKey, string prefKey, string def) = channel switch
        {
            "export" => ("exinv_next", "exinv_prefix", "E-"),
            "cash" => ("cashinv_next", "cashinv_prefix", "N-"),
            _ => ("inv_next", "inv_prefix", "A-"),
        };
        string number = NextNumber(c, nextKey, prefKey, def, "invoices", "number");
        string date = DateTime.Today.ToString("yyyy-MM-dd");
        long invId;
        using (var ins = c.CreateCommand())
        {
            ins.CommandText = @"INSERT INTO invoices(number,date,customer_id,warehouse_id,payment,status,notes,delivery_id,
                channel,currency,rate,subtotal,discount,vat,total,created_by,created_at)
                VALUES(@num,@date,@cust,@wh,@pay,@st,@notes,@did,@ch,@cur,@rate,@sub,@disc,@vat,@tot,@by,@ca);" + LastIdSql();
            void A(string k, object v) { var p = ins.CreateParameter(); p.ParameterName = k; p.Value = v; ins.Parameters.Add(p); }
            A("@num", number); A("@date", date); A("@cust", customerId); A("@wh", whId); A("@pay", payment); A("@st", status);
            A("@notes", $"إذن تسليم {deNum} / إذن مخزن {cp} / تصريح {peNum}"); A("@did", deliveryId); A("@ch", channel);
            A("@cur", currency); A("@rate", rate); A("@sub", sub); A("@disc", disc); A("@vat", vat); A("@tot", tot);
            A("@by", user); A("@ca", Now());
            invId = (long)(ins.ExecuteScalar() ?? 0L);
        }
        // نسخ السطور
        using (var cp2 = c.CreateCommand())
        {
            // gs1 بييجي من الصنف (زي _make_invoice: s.get(Item, item_id).gs1)
            cp2.CommandText = @"INSERT INTO invoice_lines(invoice_id,line_no,item_id,code,gs1,description,size,sorting,color,tone,
                boxes,qty,unit_price,discount_pct,net,vat_rate,vat,total)
                SELECT @inv,dl.line_no,dl.item_id,dl.code,COALESCE((SELECT gs1 FROM items WHERE id=dl.item_id),''),
                dl.description,dl.size,dl.sorting,dl.color,dl.tone,
                dl.boxes,dl.qty,dl.unit_price,dl.discount_pct,dl.net,dl.vat_rate,dl.vat,dl.total
                FROM delivery_lines dl WHERE dl.delivery_id=@did";
            var a = cp2.CreateParameter(); a.ParameterName = "@inv"; a.Value = invId; cp2.Parameters.Add(a);
            var b = cp2.CreateParameter(); b.ParameterName = "@did"; b.Value = deliveryId; cp2.Parameters.Add(b);
            cp2.ExecuteNonQuery();
        }
        using (var link = c.CreateCommand())
        {
            link.CommandText = "UPDATE deliveries SET invoice_id=@inv WHERE id=@did";
            var a = link.CreateParameter(); a.ParameterName = "@inv"; a.Value = invId; link.Parameters.Add(a);
            var b = link.CreateParameter(); b.ParameterName = "@did"; b.Value = deliveryId; link.Parameters.Add(b);
            link.ExecuteNonQuery();
        }
        return number;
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
        using var c = Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE account_nodes SET active=@a WHERE id=@i";
        var pa = cmd.CreateParameter(); pa.ParameterName = "@a"; pa.Value = active ? 1 : 0; cmd.Parameters.Add(pa);
        var pi = cmd.CreateParameter(); pi.ParameterName = "@i"; pi.Value = id; cmd.Parameters.Add(pi);
        cmd.ExecuteNonQuery();
    }

    /// <summary>يحذف الحساب (ومعاه فروعه لو رئيسي). الحركات القديمة ما بتتأثرش (بتحتفظ باسم التوجيه كنص).</summary>
    public static void DeleteAccount(long id)
    {
        using var c = Open();
        using (var del = c.CreateCommand()) { del.CommandText = "DELETE FROM account_nodes WHERE parent_id=@i"; var p = del.CreateParameter(); p.ParameterName = "@i"; p.Value = id; del.Parameters.Add(p); del.ExecuteNonQuery(); }
        using (var del = c.CreateCommand()) { del.CommandText = "DELETE FROM account_nodes WHERE id=@i"; var p = del.CreateParameter(); p.ParameterName = "@i"; p.Value = id; del.Parameters.Add(p); del.ExecuteNonQuery(); }
    }
}
