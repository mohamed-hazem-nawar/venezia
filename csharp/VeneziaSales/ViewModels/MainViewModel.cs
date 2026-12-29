using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VeneziaSales.Data;

namespace VeneziaSales.ViewModels;

public partial class ScreenTab : ObservableObject
{
    public string Name { get; set; } = "";
    public bool Locked { get; set; }
    [ObservableProperty] private bool _isActive;
}

public partial class RowVM : ObservableObject
{
    public string[] Cells { get; set; } = System.Array.Empty<string>();
    [ObservableProperty] private bool _isSelected;
}

/// <summary>خيار في قائمة فلتر الأعمدة (زي AutoFilter).</summary>
public partial class FilterOption : ObservableObject
{
    public string Text { get; set; } = "";
    [ObservableProperty] private bool _checked = true;
}

/// <summary>بطاقة مؤشر في لوحة المدير.</summary>
public class DashKpi
{
    public string Label { get; set; } = "";
    public string Value { get; set; } = "";
    public IBrush Color { get; set; } = Brushes.Black;
}

/// <summary>عمود في الرسم البياني الأصلي (الارتفاع بالبكسل).</summary>
public class DashBar
{
    public string Label { get; set; } = "";
    public string Value { get; set; } = "";
    public double Height { get; set; }
    public IBrush Color { get; set; } = Brushes.Black;
}

public class CycleDef
{
    public string Name { get; set; } = "";
    public string Sub { get; set; } = "";
    public string Icon { get; set; } = "";
    public IBrush Accent { get; set; } = Brushes.Black;
    public IBrush Tint { get; set; } = Brushes.White;
    public List<string> Screens { get; set; } = new();
}

public class Col
{
    public string Header { get; set; } = "";
    public double Width { get; set; } = 120;
    public bool Star { get; set; }
    public Col() { }
    public Col(string h, double w, bool star = false) { Header = h; Width = w; Star = star; }
}

public class ScreenDef
{
    public string Name { get; set; } = "";
    public List<Col> Columns { get; set; } = new();
    public List<string[]> Rows { get; set; } = new();
    public List<string> Tools { get; set; } = new();
}

public partial class MainViewModel : ViewModelBase
{
    private static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));

    // icon paths (24x24)
    private const string ICart = "M2,3 H5 L7.5,15 H18.5 L20.5,7 H6.5 M8,19.5 a1.4,1.4 0 1,0 0.1,0 M17,19.5 a1.4,1.4 0 1,0 0.1,0";
    private const string IBox  = "M3,7 L12,3 L21,7 L12,11 Z M3,7 V17 L12,21 L21,17 V7";
    private const string IBank = "M3,6 H21 V18 H3 Z M3,10 H21 M7,14 H11";
    private const string ICalc = "M5,3 H19 V21 H5 Z M8,7 H16 M8,11 H16 M8,15 H13";
    private const string IPeople = "M9,8 a3.4,3.4 0 1,0 0.1,0 M2.5,20 a6.5,6.5 0 0,1 13,0 M17,12 a3,3 0 1,0 0,-6";
    private const string IReceipt = "M4,4 H20 V10 H4 Z M4,14 H20 V20 H4 Z M8,7 h0.01 M8,17 h0.01";
    private const string IShield = "M12,2 L20,5 V11 C20,16 16,20 12,22 C8,20 4,16 4,11 V5 Z";
    private const string IGlobe = "M12,3 a9,9 0 1,0 0.1,0 M3,12 H21 M12,3 C9,7 9,17 12,21 M12,3 C15,7 15,17 12,21";
    private const string ICoins = "M12,6 a7,3 0 1,0 0.1,0 M5,6 V12 a7,3 0 0,0 14,0 V6 M5,12 V17 a7,3 0 0,0 14,0 V12";
    private const string IGear = "M12,9 a3,3 0 1,0 0.1,0 M12,2 V5 M12,19 V22 M2,12 H5 M19,12 H22 M5,5 L7.2,7.2 M16.8,16.8 L19,19 M19,5 L16.8,7.2 M7.2,16.8 L5,19";
    private const string IPlus = "M12,4 a8,8 0 1,0 0.1,0 M12,8 V16 M8,12 H16";

    [ObservableProperty] private bool _loggedIn;
    [ObservableProperty] private bool _inCycle;
    [ObservableProperty] private CycleDef? _current;
    [ObservableProperty] private string? _currentScreen;
    [ObservableProperty] private ScreenDef? _screenDef;

    // ===== db status =====
    [ObservableProperty] private string _dbStatusLabel = "SQLite محلي";
    [ObservableProperty] private IBrush _dbDotColor = B("#FFC24B");
    private bool _dbReady = true;

    // ===== permissions =====
    [ObservableProperty] private string _loginUser = "";
    public string CurrentUser { get; private set; } = "admin";
    public bool IsAdmin { get; private set; } = true;

    /// <summary>شاشات سرّية لا تظهر إلا للأدمن (المصرّح له).</summary>
    public static readonly HashSet<string> RestrictedScreens = new()
    {
        "الاستحقاقات", "المرتب الشهري", "المستخدمين والصلاحيات", "تحليل التسكين (داش بورد)"
    };

    public ObservableCollection<ScreenTab> Tabs { get; } = new();
    public ObservableCollection<RowVM> FilteredRows { get; } = new();
    [ObservableProperty] private string _searchText = "";

    // ===== فلتر الأعمدة بمربعات اختيار (زي AutoFilter في إكسيل) =====
    [ObservableProperty] private bool _filterOpen;
    [ObservableProperty] private string _filterSearch = "";
    [ObservableProperty] private string _filterTitle = "تصفية";
    public ObservableCollection<FilterOption> FilterItems { get; } = new();
    private List<FilterOption> _allFilterOptions = new();
    private HashSet<string>? _allowedNames;   // null = من غير تصفية بالقائمة

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnFilterSearchChanged(string value) => RebuildFilterItems();

    /// <summary>عمود الاسم اللي بنفلتر بيه (العمود الممدود Star، وإلا العمود التاني).</summary>
    private int NameColIndex()
    {
        if (ScreenDef is null) return 0;
        int i = ScreenDef.Columns.FindIndex(c => c.Star);
        if (i >= 0) return i;
        return System.Math.Min(1, System.Math.Max(0, ScreenDef.Columns.Count - 1));
    }

    private void ApplyFilter()
    {
        FilteredRows.Clear();
        var rows = ScreenDef?.Rows;
        if (rows is null) return;
        var q = (SearchText ?? "").Trim();
        int idx = NameColIndex();
        foreach (var r in rows)
        {
            bool nameOk = _allowedNames is null || (idx < r.Length && _allowedNames.Contains(r[idx]));
            bool searchOk = q.Length == 0 || r.Any(c => c != null && c.Contains(q));
            if (nameOk && searchOk) FilteredRows.Add(new RowVM { Cells = r });
        }
    }

    /// <summary>يفتح قائمة الفلتر (F2): بيبني قيم عمود الاسم بمربعات اختيار.</summary>
    [RelayCommand] private void OpenFilter()
    {
        if (ScreenDef is null) return;
        int idx = NameColIndex();
        FilterTitle = "تصفية: " + (idx < ScreenDef.Columns.Count ? ScreenDef.Columns[idx].Header : "الاسم");
        var distinct = ScreenDef.Rows
            .Select(r => idx < r.Length ? r[idx] : "")
            .Distinct().OrderBy(s => s).ToList();
        _allFilterOptions = distinct
            .Select(v => new FilterOption { Text = v, Checked = _allowedNames is null || _allowedNames.Contains(v) })
            .ToList();
        FilterSearch = "";
        RebuildFilterItems();
        FilterOpen = true;
    }

    private void RebuildFilterItems()
    {
        FilterItems.Clear();
        var q = (FilterSearch ?? "").Trim();
        foreach (var o in _allFilterOptions)
            if (q.Length == 0 || o.Text.Contains(q)) FilterItems.Add(o);
    }

    [RelayCommand] private void FilterCheckAll() { foreach (var o in FilterItems) o.Checked = true; }
    [RelayCommand] private void FilterUncheckAll() { foreach (var o in FilterItems) o.Checked = false; }

    /// <summary>يطبّق التصفية بالمحدد (Enter / زر تطبيق).</summary>
    [RelayCommand] private void ApplyChecklistFilter()
    {
        var picked = _allFilterOptions.Where(o => o.Checked).Select(o => o.Text).ToHashSet();
        _allowedNames = picked.Count == _allFilterOptions.Count ? null : picked;   // الكل = بدون تصفية
        FilterOpen = false;
        ApplyFilter();
    }

    [RelayCommand] private void ClearFilter()
    {
        _allowedNames = null;
        FilterOpen = false;
        if (!string.IsNullOrEmpty(SearchText)) SearchText = ""; else ApplyFilter();
        foreach (var r in FilteredRows) r.IsSelected = false;
    }

    [RelayCommand] private void SelectAll()
    {
        foreach (var r in FilteredRows) r.IsSelected = true;
    }

    /// <summary>مفاتيح الصفوف المحددة (العمود الأول = الكود/الرقم). بيستخدمها الاعتماد وإصدار الفاتورة.</summary>
    public System.Collections.Generic.List<string> SelectedRowKeys()
        => FilteredRows.Where(r => r.IsSelected && r.Cells.Length > 0).Select(r => r.Cells[0]).ToList();

    /// <summary>Raised when a screen toolbar button is pressed (label). Handled by the view to open forms.</summary>
    public event Action<string>? ToolInvoked;

    public MainViewModel()
    {
        try { Db.Init(); _dbReady = true; } catch { _dbReady = false; }
        RefreshDbStatus();
    }

    /// <summary>يحدّث مؤشر قاعدة البيانات في الشريط العلوي حسب الإعدادات الحالية.</summary>
    public void RefreshDbStatus(bool? ready = null)
    {
        if (ready.HasValue) _dbReady = ready.Value;
        var cfg = Db.Config;
        if (!_dbReady)
        {
            DbStatusLabel = cfg.IsMssql
                ? $"SQL Server متعذّر — {(string.IsNullOrWhiteSpace(cfg.Server) ? "راجع الإعدادات" : cfg.Server)}"
                : "قاعدة محلية — خطأ";
            DbDotColor = B("#EA5345");   // أحمر
        }
        else if (cfg.IsMssql)
        {
            DbStatusLabel = $"SQL Server: {(string.IsNullOrWhiteSpace(cfg.Server) ? "الرئيسي" : cfg.Server)}";
            DbDotColor = B("#16A34A");   // أخضر — متصل بالرئيسي
        }
        else
        {
            DbStatusLabel = "SQLite محلي";
            DbDotColor = B("#FFC24B");   // أصفر — محلي مش الرئيسي
        }
    }

    [RelayCommand]
    private void Login()
    {
        CurrentUser = string.IsNullOrWhiteSpace(LoginUser) ? "admin" : LoginUser.Trim();
        // الأدمن (محمد/admin) يشوف كل حاجة؛ أي مستخدم تاني مش بيشوف الشاشات السرّية
        IsAdmin = CurrentUser is "admin" or "محمد" or "mohamed";
        LoggedIn = true;
    }

    [RelayCommand] private void Logout() { LoggedIn = false; InCycle = false; Current = null; }
    [RelayCommand] private void Tool(string? label) { if (!string.IsNullOrEmpty(label)) ToolInvoked?.Invoke(label); }

    partial void OnCurrentScreenChanged(string? value) => ReloadScreen();

    public void ReloadScreen()
    {
        // شاشة فيها رسم بياني أصلي بدل الجدول
        IsDashboard = CurrentScreen is "لوحة المدير" or "التقارير";
        if (IsDashboard) { ScreenDef = null; BuildDashboard(); }
        else ScreenDef = CurrentScreen is null ? null : BuildScreen(CurrentScreen);
        foreach (var t in Tabs) t.IsActive = t.Name == CurrentScreen;
        _searchText = "";
        OnPropertyChanged(nameof(SearchText));
        _allowedNames = null;      // تصفية القائمة بتتصفّر مع كل شاشة
        FilterOpen = false;
        ApplyFilter();
    }

    // ===== لوحة المدير: رسم بياني أصلي بالسي شارب =====
    [ObservableProperty] private bool _isDashboard;
    public ObservableCollection<DashKpi> DashKpis { get; } = new();
    public ObservableCollection<DashBar> DashBars { get; } = new();
    [ObservableProperty] private string _dashBarsTitle = "المبيعات حسب العميل";

    private void BuildDashboard()
    {
        DashKpis.Clear(); DashBars.Clear();

        var invoices = Db.InvoiceRows();
        double sales = invoices.Sum(r => ParseNum(r[4]));
        var purRows = Db.MonthlyPurchasesRows();
        double purchases = purRows.Count > 0 ? ParseNum(purRows[^1][2]) : 0;
        double cash = Db.CashBalance();
        int custCount = Db.CustomerRows().Count;

        DashKpis.Add(new DashKpi { Label = "عدد الفواتير", Value = $"{invoices.Count}", Color = B("#5B4BE0") });
        DashKpis.Add(new DashKpi { Label = "إجمالي المبيعات", Value = $"{sales:N0}", Color = B("#16A34A") });
        DashKpis.Add(new DashKpi { Label = "إجمالي المشتريات", Value = $"{purchases:N0}", Color = B("#FF6A5A") });
        DashKpis.Add(new DashKpi { Label = "رصيد الخزينة", Value = $"{cash:N0}", Color = B("#FFC24B") });

        // أعمدة: المبيعات حسب العميل (أعلى 6)
        var stmt = Db.SalesStatementRows()
            .Select(r => (Name: r[0], Val: ParseNum(r[2])))
            .OrderByDescending(x => x.Val).Take(6).ToList();
        double max = stmt.Count > 0 ? stmt.Max(x => x.Val) : 1;
        if (max <= 0) max = 1;
        var colors = new[] { "#5B4BE0", "#7C6FF0", "#FF6A5A", "#FFC24B", "#16A34A", "#17103F" };
        for (int i = 0; i < stmt.Count; i++)
            DashBars.Add(new DashBar
            {
                Label = stmt[i].Name,
                Value = $"{stmt[i].Val:N0}",
                Height = 20 + stmt[i].Val / max * 240,   // أقصى ارتفاع 260
                Color = B(colors[i % colors.Length])
            });
    }

    private static double ParseNum(string s)
    {
        s = (s ?? "").Replace("٬", "").Replace(",", "").Replace("٪", "").Trim();
        return double.TryParse(s, out var v) ? v : 0;
    }

    /// <summary>تعريف موحّد لشاشة تصاريح/أذون (نفس أعمدة التصريح).</summary>
    private static ScreenDef PermitDef(string name, string mainTool) => new()
    {
        Name = name,
        Tools = mainTool.Contains("تصدير") ? new() { "⤓ تصدير Excel" } : new() { mainTool, "⤓ تصدير Excel" },
        Columns = new() { new("رقم التصريح", 120), new("التاريخ", 100), new("العميل", 0, true), new("عدد الأصناف", 110), new("الإجمالي (ج.م)", 140), new("الحالة", 150), new("الفاتورة", 110) },
        Rows = new()
    };

    /// <summary>تعريف موحّد لشاشة تصاريح تصدير (الإجمالي بالدولار).</summary>
    private static ScreenDef ExportPermitDef(string name, string mainTool) => new()
    {
        Name = name,
        Tools = mainTool.Contains("تصدير Excel") ? new() { "⤓ تصدير Excel" } : new() { mainTool, "⤓ تصدير Excel" },
        Columns = new() { new("رقم التصريح", 120), new("التاريخ", 100), new("الوكيل", 0, true), new("عدد الأصناف", 110), new("الإجمالي ($)", 140), new("الحالة", 150), new("الفاتورة", 110) },
        Rows = new()
    };

    /// <summary>تعريف موحّد لشاشة مشتريات فئة (نفس الأعمدة لكل الفئات).</summary>
    private static ScreenDef PurchaseDef(string name) => new()
    {
        Name = name,
        Tools = new() { "＋ أمر شراء", "⤓ تصدير Excel" },
        Columns = new() { new("رقم الأمر", 120), new("التاريخ", 100), new("المورد", 0, true), new("البيان", 260), new("المبلغ (ج.م)", 150) },
        Rows = new()
    };

    /// <summary>فحص دخان: يبني كل شاشة ويتأكد إن كل صف طوله = عدد الأعمدة. يرجّع قائمة المشاكل.</summary>
    public List<string> SmokeTestAllScreens()
    {
        var problems = new List<string>();
        int checkedCount = 0;
        foreach (var cyc in Cycles)
            foreach (var screen in cyc.Screens)
            {
                checkedCount++;
                // شاشات لوحة المدير/التقارير بتعرض الداش بورد مش جدول
                if (screen == "لوحة المدير" || screen == "التقارير") continue;
                try
                {
                    var def = BuildScreen(screen);
                    if (def is null) { problems.Add($"[{screen}] لا يوجد تعريف"); continue; }
                    int cols = def.Columns.Count;
                    for (int i = 0; i < def.Rows.Count; i++)
                        if (def.Rows[i].Length != cols)
                        { problems.Add($"[{screen}] صف {i}: {def.Rows[i].Length} خلية ≠ {cols} عمود"); break; }
                }
                catch (System.Exception ex) { problems.Add($"[{screen}] استثناء: {ex.Message}"); }
            }
        problems.Insert(0, $"تم فحص {checkedCount} شاشة");
        return problems;
    }

    private ScreenDef? BuildScreen(string name)
    {
        // DB-backed screens load live rows
        if (Screens.TryGetValue(name, out var def))
        {
            List<string[]>? rows = name switch
            {
                "فواتير المبيعات المحلية" => Db.InvoiceRows(),
                "الوكلاء محلي (العملاء)" => Db.CustomerRows(),
                "دليل أصناف المبيعات" => Db.ItemRows(),
                "تصاريح مبيعات آجل" => Db.PermitRows(),
                "تصاريح مبيعات نقدي" => Db.PermitRowsCash(),
                "إنشاء تصريح نقدي" => Db.PermitRowsByStatusCash(Db.PermitNew),
                "توجيه إذن الصرف للمخزن (نقدي)" => Db.PermitRowsByStatusCash(Db.PermitNew),
                "إصدار إذن التسليم والفاتورة نقدي" => Db.PermitRowsByStatusCash(Db.PermitRouted),
                "مراجعة وفوترة النقدي" => Db.PermitRowsByStatusCash(Db.PermitRouted),
                "إنشاء تصريح آجل" => Db.PermitRowsByStatus(Db.PermitNew, Db.PermitPending),
                "اعتماد تصاريح البيع المحلي" => Db.PermitRowsByStatus(Db.PermitPending),
                "توجيه إذن الصرف للمخزن" => Db.PermitRowsByStatus(Db.PermitApproved),
                "إذون تسليم مبيعات محلي" => Db.PermitRowsByStatus(Db.PermitRouted, Db.PermitExited, Db.PermitReviewed, Db.PermitIssued),
                "مراجعة إذون تسليم المبيعات آجل" => Db.PermitRowsByStatus(Db.PermitExited),      // خرجت → مراجعة
                "إصدار إذن التسليم والفاتورة" => Db.PermitRowsByStatus(Db.PermitReviewed),       // معتمد للفوترة → فاتورة
                "إذون تسليم محلي (الأرشيف)" => Db.PermitRowsByStatus(Db.PermitIssued),
                "استعلام منصرف الأصناف بإذون" => Db.DispensedItemsRows(),
                "تعديل أسعار الأصناف" => Db.ItemRows(),
                "دليل أصناف المبيعات (GS1)" => Db.Gs1ItemRows(),
                "المرتجعات" => Db.ReturnRows(),
                "بيان المبيعات" => Db.SalesStatementRows(),
                "يومية حركة الخزينة" => Db.CashJournalRows(),
                "وارد الصندوق" => Db.CashInRows(),
                "صادر الصندوق" => Db.CashOutRows(),
                "دليل وحسابات الموردين" => Db.SupplierRows(),
                "سجل الموردين الموحّد" => Db.SupplierRows(),
                "شجرة التوجيه الحسابي" => Db.AccountRows(),
                "قيود اليومية" => Db.JournalRows(),
                "الأستاذ العام" => Db.GeneralLedgerRows(),
                "ميزان المراجعة" => Db.TrialBalanceRows(),
                "قائمة الدخل" => Db.IncomeStatementRows(),
                "المركز المالي" => Db.BalanceSheetRows(),
                "كشف حساب العملاء" => Db.CustomerStatementRows(),
                "حسابات العملاء وكشف الحركات" => Db.CustomerStatementRows(),
                "حساب المبيعات" => Db.TaxInvoiceRows(),
                "الفواتير الإلكترونية" => Db.TaxInvoiceRows(),
                "كشف حساب الموردين" => Db.SupplierStatementRows(),
                "مشتريات المواد الخام" => Db.PurchaseRows(Db.PurRaw),
                "مشتريات قطع الغيار" => Db.PurchaseRows(Db.PurSpare),
                "مشتريات الزيوت والمحروقات" => Db.PurchaseRows(Db.PurOil),
                "مشتريات التعبئة والتغليف" => Db.PurchaseRows(Db.PurPack),
                "مشتريات الصيانة والإصلاح" => Db.PurchaseRows(Db.PurMaint),
                "مشتريات الكتابة والطباعة" => Db.PurchaseRows(Db.PurStat),
                "اليومية الشهرية للمشتريات" => Db.MonthlyPurchasesRows(),
                "حاسبة تكلفة المتر المربع" => Db.CostRows(),
                // ===== التكاليف: مخازن المواد (بيانات حية) =====
                "دليل وتسعير الخامات" => Db.MaterialRows(Db.MatRaw),
                "دليل وأرصدة أصناف الكرتون" => Db.MaterialRows(Db.MatCarton),
                "دليل وتقييم أصناف الزيوت" => Db.MaterialRows(Db.MatOil),
                "تسعير أذونات الخامات" => Db.UnpricedReceiptRows(Db.MatRaw),
                "تسعير أذونات إضافة الكرتون" => Db.UnpricedReceiptRows(Db.MatCarton),
                "تسعير أذونات الزيوت" => Db.UnpricedReceiptRows(Db.MatOil),
                "تسعير أذونات الإضافة (قطع غيار)" => Db.UnpricedReceiptRows(Db.MatSpare),
                "كارتة صنف الخامات" => Db.MaterialCardRows(Db.MatRaw),
                "كارتة صنف المهمات والتعبئة" => Db.MaterialCardRows(Db.MatCarton),
                "كارتة الصنف بالمتوسط" => Db.MaterialCardRows(Db.MatOil),
                "كارتة الصنف المالية (قطع غيار)" => Db.MaterialCardRows(Db.MatSpare),
                "سجل أذونات وتوريدات المخزن" => Db.MaterialMovesRows(),
                "سجل أذون الإضافة والصرف (زيوت)" => Db.MaterialMovesRows(Db.MatOil),
                "بيان تكلفة منصرف قطع الغيار" => Db.MaterialMovesRows(Db.MatSpare, "صرف"),
                "تسعير منصرف الكرتون والمهمات" => Db.MaterialPricingRows(Db.MatCarton, "صرف"),
                "أذونات منصرف التكاليف" => Db.MaterialMovesRows(null, "صرف"),
                "مجمع تكاليف الأقسام" => Db.DeptCostPoolRows(),
                "الأرصدة والتكاليف الافتتاحية" => Db.OpeningBalanceRows(),
                "سجل رقابة وتدقيق التكاليف" => Db.MaterialMovesRows(),
                "سجل بطاقات التكلفة المحفوظة" => Db.CostRows(),
                "مطابقة إضافات المخزن (CPS)" => Db.CpsMatchRows(),
                "تسعير إضافة الأدوات والمطبوعات" => Db.UnpricedReceiptRows(Db.MatTools),
                "بطاقات الخلطات والمعايير" => Db.MixCardRows(),
                "تسجيل خلط المبخور" => Db.MixCardRows("مبخور"),
                "معايير تكلفة التعبئة للمتر" => Db.BomRows(),
                "استيراد شيت إكسيل الإنتاج" => Db.ImportPreviewRows(),
                "الموافقة على تصاريح الصرف" => Db.DisbursementRows(),
                "مراسلات الموظفين (QR)" => Db.PostalLetterRows(),
                "الشهادات والمستخرجات" => Db.CertificateRows(),
                "الرسائل والمحادثات" => Db.MessageRows(),
                "الحقول الإضافية" => Db.CustomFieldRows(),
                // ===== المالية: أصول ثابتة + بنوك (بيانات حية) =====
                "الأصول الثابتة والإهلاك" => Db.FixedAssetRows(),
                "المقبوضات البنكية" => Db.BankMoveRows("مقبوضات", "تحويل وارد"),
                "الإيداعات البنكية (خزنة ← بنك)" => Db.BankMoveRows("إيداع"),
                "وارد الشيكات (أوراق القبض)" => Db.BankMoveRows("شيك وارد"),
                "إقرار الخصم (نموذج 41)" => Db.Form41Rows(),
                "لوحة حصر الإنتاج التام" => Db.ProductionRows(),
                "حصر الرقابة الفنية" => Db.ProductionRows(),
                "كارتة تكلفة المتر المربع" => Db.CostPerMeterRows(),
                "حساب مسحوبات العملاء" => Db.CustomerStatementRows(),
                "وارد الصندوق - عملاء آجل" => Db.CashInRows(),
                "توجيهات صادر الصندوق" => Db.CashOutRows(),
                "الرقابة والتدقيق" => Db.JournalRows(),
                "العيادة والخدمات الطبية" => Db.ClinicRows(),
                "عهد تكنولوجيا المعلومات" => Db.ItCustodyRows(),
                "اعتماد خروج الشحنات" => Db.AllChannelPermitRows(Db.PermitRouted),
                // ===== الشؤون الإدارية (بيانات حية) =====
                "لوحة التنبيهات" => Db.HrAlertRows(),
                "تحليل التسكين (داش بورد)" => Db.StaffingRows(),
                "من بالداخل الآن" => Db.InsideNowRows(),
                "مؤثرات الموظفين" => Db.HrActionRows(),
                "تسجيل المؤثرات والجزاءات" => Db.HrActionRows(),
                "استعلام المؤثرات" => Db.HrActionRows(),
                "إحصائيات المؤثرات" => Db.HrActionStatsRows(),
                "حركة الموظفين والغياب" => Db.AttendanceRows(),
                "أرصدة إجازات الموظفين" => Db.LeaveRows(),
                "ورديات الموظفين" => Db.ShiftRows(),
                // ===== الإدارة + الأمن (بيانات حية) =====
                "الإعدادات" => Db.SettingsRows(),
                "المستخدمين والصلاحيات" => Db.UserRows(),
                "بيان منصرف مكتب أمن البوابة" => Db.MaterialMovesRows(null, "صرف"),
                "تسجيل كروت الموظفين" => Db.EmployeeCardRows(),
                "محطة الحضور (الكارت)" => Db.EmployeeCardRows(),
                "ضبط ماكينة الحضور والانصراف" => Db.EmployeeCardRows(),
                "تسجيل التأخيرات" => Db.LateRows(),
                "تسجيل الانصراف والخروج" => Db.ExitRows(),
                "إذن خروج وعودة" => Db.EmployeeExitRows(),
                "نسيان ضرب الكارت" => Db.MissingPunchRows(),
                "التقرير الشامل" => Db.WorkReportRows(),
                "كشوف وبطاقات" => Db.EmployeeCardListRows(),
                "سجل الإنذارات والجزاءات" => Db.SanctionRows(),
                "سجل التدقيق" => Db.AuditTrailRows(),
                "سجل الحركات" => Db.AuditTrailRows(),
                "سيارات التصدير بالدول (خروج)" => Db.ExportVehicleRows(),
                "بيان دخول الموظفين (حضور)" => Db.GateEntryRows(),
                "المرتب الشهري" => Db.PayrollRows(),
                "الاستحقاقات" => Db.EntitlementRows(),
                "صحيفة الإجازات ومطابقة الرصيد" => Db.LeaveSheetRows(),
                "الملف الشخصي" => Db.ProfileRows(),
                "دليل شؤون الموظفين" => Db.EmployeeRows(),
                "المخازن (كل المخازن)" => Db.StockRows(),
                "صرف وتسليم المبيعات" => Db.DispensedItemsRows(),
                "حسابات الضرائب" => Db.TaxSummaryRows(),
                "الوكلاء تصدير (العملاء)" => Db.ExportAgentRows(),
                "دليل أصناف التصدير" => Db.ExportItemRows(),
                "قائمة أسعار التصدير" => Db.ExportItemRows(),
                "سعر صرف العملة (الدولار)" => Db.ExchangeRateRows(),
                "تصاريح مبيعات التصدير" => Db.ExportPermitRows(),
                "إنشاء تصريح تصدير" => Db.ExportPermitRows(Db.PermitNew),
                "إذون مخزن التصدير (CPS)" => Db.ExportPermitRows(Db.PermitNew),
                "مراجعة وفوترة التصدير" => Db.ExportPermitRows(Db.PermitRouted),
                "مراجعة التصدير (المالية)" => Db.ExportPermitRows(Db.PermitIssued),
                _ => null
            };
            if (rows is not null)
                return new ScreenDef { Name = def.Name, Columns = def.Columns, Tools = def.Tools, Rows = rows };
            return def;
        }
        return null;
    }

    [RelayCommand]
    private void Open(CycleDef? c)
    {
        if (c is null) return;
        Current = c;
        InCycle = true;
        Tabs.Clear();
        string? first = null;
        foreach (var s in c.Screens)
        {
            bool locked = RestrictedScreens.Contains(s);
            if (locked && !IsAdmin) continue;          // مخفية عن غير المصرّح له
            Tabs.Add(new ScreenTab { Name = s, Locked = locked });
            first ??= s;
        }
        CurrentScreen = first;
    }

    [RelayCommand] private void OpenScreen(string? s) { if (!string.IsNullOrEmpty(s)) CurrentScreen = s; }
    [RelayCommand] private void Back() { InCycle = false; Current = null; }

    // ===== Cycles — mirrors the Python app NAV exactly =====
    public List<CycleDef> Cycles { get; } = new()
    {
        new CycleDef { Name="المبيعات المحلية", Sub="تصاريح · إذون · فواتير محلي", Accent=B("#16A34A"), Tint=B("#E8FBF2"), Icon=ICart,
            Screens=new(){"دليل أصناف المبيعات","تعديل أسعار الأصناف","دليل أصناف المبيعات (GS1)","الوكلاء محلي (العملاء)","تصاريح مبيعات آجل","إنشاء تصريح آجل","اعتماد تصاريح البيع المحلي","توجيه إذن الصرف للمخزن","إذون تسليم مبيعات محلي","إصدار إذن التسليم والفاتورة","إذون تسليم محلي (الأرشيف)","استعلام منصرف الأصناف بإذون","مراجعة إذون تسليم المبيعات آجل","فواتير المبيعات المحلية","بيان المبيعات","المرتجعات"} },
        new CycleDef { Name="المبيعات النقدية", Sub="تصاريح وفوترة نقدي", Accent=B("#16A34A"), Tint=B("#E8FBF2"), Icon=ICoins,
            Screens=new(){"تصاريح مبيعات نقدي","إنشاء تصريح نقدي","توجيه إذن الصرف للمخزن (نقدي)","إصدار إذن التسليم والفاتورة نقدي","مراجعة وفوترة النقدي"} },
        new CycleDef { Name="مبيعات التصدير", Sub="وكلاء · إذون CPS · فوترة", Accent=B("#5B4BE0"), Tint=B("#EDEBFB"), Icon=IGlobe,
            Screens=new(){"الوكلاء تصدير (العملاء)","دليل أصناف التصدير","تصاريح مبيعات التصدير","إنشاء تصريح تصدير","إذون مخزن التصدير (CPS)","مراجعة وفوترة التصدير","مراجعة التصدير (المالية)","سعر صرف العملة (الدولار)","قائمة أسعار التصدير"} },
        new CycleDef { Name="المخازن", Sub="٦ مخازن · صرف وتسليم", Accent=B("#FF6A5A"), Tint=B("#FFEEEC"), Icon=IBox,
            Screens=new(){"صرف وتسليم المبيعات","المخازن (كل المخازن)"} },
        new CycleDef { Name="الإدارة المالية والحسابات", Sub="خزينة · بنوك · حسابات · مشتريات", Accent=B("#5B4BE0"), Tint=B("#EDEBFB"), Icon=IBank,
            Screens=new(){"شجرة التوجيه الحسابي","وارد الصندوق","صادر الصندوق","توجيهات صادر الصندوق","الموافقة على تصاريح الصرف","الرقابة والتدقيق","الأستاذ العام","ميزان المراجعة","قائمة الدخل","المركز المالي","الأصول الثابتة والإهلاك","قيود اليومية","يومية حركة الخزينة","وارد الشيكات (أوراق القبض)","المقبوضات البنكية","الإيداعات البنكية (خزنة ← بنك)","حسابات العملاء وكشف الحركات","كشف حساب العملاء","كشف حساب الموردين","حساب المبيعات","حساب مسحوبات العملاء","وارد الصندوق - عملاء آجل","سجل الموردين الموحّد","دليل وحسابات الموردين","مشتريات المواد الخام","مشتريات قطع الغيار","مشتريات الزيوت والمحروقات","مشتريات التعبئة والتغليف","مشتريات الصيانة والإصلاح","مشتريات الكتابة والطباعة","اليومية الشهرية للمشتريات","إقرار الخصم (نموذج 41)"} },
        new CycleDef { Name="التكاليف", Sub="قطع غيار · خامات · كرتون · زيوت · إنتاج", Accent=B("#E6A52A"), Tint=B("#FFF6E4"), Icon=ICalc,
            Screens=new(){"الأرصدة والتكاليف الافتتاحية","تسعير أذونات الإضافة (قطع غيار)","كارتة الصنف المالية (قطع غيار)","بيان تكلفة منصرف قطع الغيار","دليل وتسعير الخامات","تسعير أذونات الخامات","كارتة صنف الخامات","حاسبة تكلفة المتر المربع","بطاقات الخلطات والمعايير","سجل بطاقات التكلفة المحفوظة","دليل وأرصدة أصناف الكرتون","تسعير أذونات إضافة الكرتون","تسعير إضافة الأدوات والمطبوعات","كارتة صنف المهمات والتعبئة","تسعير منصرف الكرتون والمهمات","معايير تكلفة التعبئة للمتر","سجل أذونات وتوريدات المخزن","دليل وتقييم أصناف الزيوت","تسعير أذونات الزيوت","كارتة الصنف بالمتوسط","سجل أذون الإضافة والصرف (زيوت)","مجمع تكاليف الأقسام","لوحة حصر الإنتاج التام","حصر الرقابة الفنية","استيراد شيت إكسيل الإنتاج","كارتة تكلفة المتر المربع","مطابقة إضافات المخزن (CPS)","تسجيل خلط المبخور","أذونات منصرف التكاليف","سجل رقابة وتدقيق التكاليف"} },
        new CycleDef { Name="الشؤون الإدارية", Sub="حضور · مؤثرات · إجازات · مرتبات", Accent=B("#5B4BE0"), Tint=B("#EDEBFB"), Icon=IPeople,
            Screens=new(){"دليل شؤون الموظفين","لوحة التنبيهات","تحليل التسكين (داش بورد)","تسجيل كروت الموظفين","محطة الحضور (الكارت)","نسيان ضرب الكارت","من بالداخل الآن","مراسلات الموظفين (QR)","التقرير الشامل","مؤثرات الموظفين","تسجيل المؤثرات والجزاءات","إحصائيات المؤثرات","حركة الموظفين والغياب","تسجيل التأخيرات","استعلام المؤثرات","تسجيل الانصراف والخروج","إذن خروج وعودة","أرصدة إجازات الموظفين","صحيفة الإجازات ومطابقة الرصيد","سجل الإنذارات والجزاءات","الشهادات والمستخرجات","كشوف وبطاقات","ورديات الموظفين","سجل التدقيق","الاستحقاقات","المرتب الشهري"} },
        new CycleDef { Name="الضرائب", Sub="فاتورة إلكترونية · ETA", Accent=B("#FF6A5A"), Tint=B("#FFEEEC"), Icon=IReceipt,
            Screens=new(){"الفواتير الإلكترونية","حسابات الضرائب"} },
        new CycleDef { Name="مكتب الأمن", Sub="حضور · بوابة · شحنات", Accent=B("#221B5E"), Tint=B("#E8EEF5"), Icon=IShield,
            Screens=new(){"بيان دخول الموظفين (حضور)","ضبط ماكينة الحضور والانصراف","اعتماد خروج الشحنات","بيان منصرف مكتب أمن البوابة","سيارات التصدير بالدول (خروج)"} },
        new CycleDef { Name="العيادة والخدمات الطبية", Sub="كشف · أدوية · إصابات", Accent=B("#5B4BE0"), Tint=B("#F0ECFB"), Icon=IPlus,
            Screens=new(){"العيادة والخدمات الطبية"} },
        new CycleDef { Name="عهد تكنولوجيا المعلومات", Sub="أجهزة · عُهد", Accent=B("#221B5E"), Tint=B("#E8EEF5"), Icon=IBox,
            Screens=new(){"عهد تكنولوجيا المعلومات"} },
        new CycleDef { Name="الإدارة", Sub="مستخدمين · صلاحيات · إعدادات", Accent=B("#6E7196"), Tint=B("#EFEFF6"), Icon=IGear,
            Screens=new(){"لوحة المدير","الرسائل والمحادثات","الملف الشخصي","التقارير","المستخدمين والصلاحيات","الحقول الإضافية","سجل الحركات","الإعدادات"} },
    };

    // ===== Screen definitions (sample data tables) — keyed to the Python screen names =====
    public Dictionary<string, ScreenDef> Screens { get; } = new()
    {
        ["دليل شؤون الموظفين"] = new ScreenDef {
            Name = "دليل شؤون الموظفين",
            Tools = new(){ "＋ إضافة موظف", "⤓ تصدير Excel", "🗑 حذف" },
            Columns = new(){ new("الكود",90), new("اسم الموظف",0,true), new("القسم",140), new("المصنع",120), new("الوظيفة",150), new("الوردية",100), new("الحالة",150) },
            Rows = new()
        },
        ["حركة الموظفين والغياب"] = new ScreenDef {
            Name = "حركة الموظفين والغياب",
            Tools = new(){ "⤓ تصدير Excel", "🔄 تحديث" },
            Columns = new(){ new("الكود",90), new("اسم الموظف",0,true), new("التاريخ",120), new("حضور",100), new("انصراف",100), new("التأخير",100), new("الحالة",120) },
            Rows = new(){
                new[]{"1001","محمد عامر السيد","٢٨/١٢","٠٧:٥٨","١٦:٠٥","—","منتظم"},
                new[]{"1002","أحمد علي حسن","٢٨/١٢","١٥:٢٠","—","—","داخل الآن"},
                new[]{"1003","سيد إبراهيم محمود","٢٨/١٢","٠٨:١٢","١٦:٠٠","٥ د","تأخير"},
                new[]{"1007","هاني رمضان عطية","٢٨/١٢","—","—","—","غياب"},
            }
        },
        ["مؤثرات الموظفين"] = new ScreenDef {
            Name = "مؤثرات الموظفين",
            Tools = new(){ "＋ تسجيل مؤثر", "⤓ تصدير Excel", "📖 دليل الحركات" },
            Columns = new(){ new("الكود",90), new("اسم الموظف",0,true), new("التاريخ",120), new("الحركة",170), new("ملاحظات",0,true) },
            Rows = new(){
                new[]{"1004","خالد عبد الله فتحي","٢٨/١٢","إجازة سنوية","ضمن الرصيد"},
                new[]{"1007","هاني رمضان عطية","٢٨/١٢","غياب بدون إذن","خصم يوم"},
                new[]{"1002","أحمد علي حسن","٢٧/١٢","مأمورية","مصنع فينيسيا ٢"},
            }
        },
        ["تسجيل التأخيرات"] = new ScreenDef {
            Name = "تسجيل التأخيرات",
            Tools = new(){ "⤓ تصدير Excel", "💾 حفظ التعديلات" },
            Columns = new(){ new("الكود",90), new("اسم الموظف",0,true), new("التاريخ",120), new("الوردية",110), new("ميعاد الدخول",130), new("دخل الساعة",120), new("التأخير (دقيقة)",140) },
            Rows = new(){
                new[]{"1003","سيد إبراهيم محمود","٢٨/١٢","الأولى","٠٨:٠٠","٠٨:١٢","١٢"},
                new[]{"1006","عمرو سمير توفيق","٢٧/١٢","الثانية","١٥:٠٠","١٥:١٨","١٨"},
            }
        },
        ["صحيفة الإجازات ومطابقة الرصيد"] = new ScreenDef {
            Name = "صحيفة الإجازات ومطابقة الرصيد",
            Tools = new(){ "＋ تسجيل إجازة", "🎯 توزيع أرصدة أول السنة", "⤓ تصدير Excel" },
            // مطابق hr.leave_sheet: مطابقة رصيد السنوي والعارضة + إجمالي المستخدم (RTL: الكود يمين)
            Columns = new(){ new("كود",90), new("اسم الموظف",0,true), new("رصيد سنوي",95), new("مستخدم سنوي",95), new("باقي سنوي",90), new("رصيد عارضة",95), new("مستخدم عارضة",95), new("باقي عارضة",90), new("إجمالي المستخدم",110) },
            Rows = new()
        },
        ["سجل الإنذارات والجزاءات"] = new ScreenDef {
            Name = "سجل الإنذارات والجزاءات",
            Tools = new(){ "＋ إصدار إنذار", "🖨 طباعة خطاب", "⤓ تصدير Excel" },
            // مطابق hr.warnings_list: كود, اسم, القسم, النوع, السبب, التاريخ, الجزاء, بواسطة (RTL: الكود يمين)
            Columns = new(){ new("كود",90), new("اسم الموظف",0,true), new("القسم",140), new("النوع",130), new("السبب",0,true), new("التاريخ",110), new("الجزاء",120), new("بواسطة",120) },
            Rows = new()
        },
        ["الشهادات والمستخرجات"] = new ScreenDef {
            Name = "الشهادات والمستخرجات",
            Tools = new(){ "＋ إصدار شهادة", "🖨 طباعة / PDF", "⤓ تصدير Word" },
            // مطابق hr.certificates_list: كود, اسم, القسم, النوع, موجهة إلى, التاريخ, بواسطة (RTL: الكود يمين)
            Columns = new(){ new("كود",90), new("اسم الموظف",0,true), new("القسم",140), new("نوع الشهادة",150), new("موجهة إلى",0,true), new("التاريخ",110), new("بواسطة",120) },
            Rows = new()
        },
        ["ورديات الموظفين"] = new ScreenDef {
            Name = "ورديات الموظفين",
            Tools = new(){ "＋ تعيين وردية", "🗑 حذف مجمّع", "⬆ استيراد الورديات", "⤓ تصدير Excel" },
            // مطابق hr.shifts_list: كود, اسم, المصنع, القسم, الوردية (RTL: الكود يمين)
            Columns = new(){ new("كود",90), new("اسم الموظف",0,true), new("المصنع",150), new("القسم",160), new("الوردية",130) },
            Rows = new()
        },
        ["الاستحقاقات"] = new ScreenDef {
            Name = "الاستحقاقات (سرّي)",
            Tools = new(){ "⬆ استيراد التميز", "⬆ استيراد إجمالي الدخل", "✏ تعديل أسامي البنود", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",90), new("اسم الموظف",0,true), new("الشامل",110), new("الأداء",100), new("الأرباح",100), new("تأمين الموظف",120), new("إجمالي الخصومات",140), new("الصافي",120) },
            Rows = new(){
                new[]{"1001","محمد عامر السيد","٥٬٠٠٠","١٬٠٠٠","٣٠٠","٢٠٠","٦٬٥٠٠","٧٬٣٠٠"},
                new[]{"1002","أحمد علي حسن","٤٬٨٠٠","٩٠٠","٣٠٠","١٥٠","٦٬١٥٠","٦٬٩٠٠"},
            }
        },
        ["المرتب الشهري"] = new ScreenDef {
            Name = "المرتب الشهري",
            Tools = new(){ "🧮 احتساب المرتبات", "🖨 كشف المرتبات", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",90), new("اسم الموظف",0,true), new("الشامل",120), new("الأداء",110), new("الأرباح",110), new("إجمالي الخصومات",150), new("صافي المرتب (ج.م)",150) },
            Rows = new(){
                new[]{"1001","محمد عامر السيد","٥٬٠٠٠","١٬٥٠٠","٣٠٠","٥٥٠","٥٬٦٥٠"},
                new[]{"1002","أحمد علي حسن","٤٬٨٠٠","١٬٢٠٠","٤٠٠","٥٢٠","٥٬٠٨٠"},
            }
        },

        // ===== المبيعات المحلية — الدورة المستندية =====
        ["تصاريح مبيعات آجل"] = new ScreenDef {
            Name = "تصاريح مبيعات آجل",
            Tools = new(){ "＋ تصريح جديد", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم التصريح",120), new("التاريخ",100), new("العميل",0,true), new("عدد الأصناف",110), new("الإجمالي (ج.م)",140), new("الحالة",150), new("الفاتورة",110) },
            Rows = new()
        },
        ["اعتماد تصاريح البيع المحلي"] = new ScreenDef {
            Name = "اعتماد تصاريح البيع المحلي",
            Tools = new(){ "✅ اعتماد المحدد", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم التصريح",120), new("التاريخ",100), new("العميل",0,true), new("عدد الأصناف",110), new("الإجمالي (ج.م)",140), new("الحالة",150), new("الفاتورة",110) },
            Rows = new()
        },
        ["إنشاء تصريح آجل"] = new ScreenDef {
            Name = "إنشاء تصريح بيع آجل",
            Tools = new(){ "＋ تصريح جديد", "📤 تقديم المحدد للاعتماد", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم التصريح",120), new("التاريخ",100), new("العميل",0,true), new("عدد الأصناف",110), new("الإجمالي (ج.م)",140), new("الحالة",150), new("الفاتورة",110) },
            Rows = new()
        },

        // ===== المبيعات النقدية =====
        ["تصاريح مبيعات نقدي"] = PermitDef("تصاريح مبيعات نقدي", "＋ تصريح نقدي جديد"),
        ["إنشاء تصريح نقدي"] = PermitDef("إنشاء تصريح بيع نقدي", "＋ تصريح نقدي جديد"),
        ["توجيه إذن الصرف للمخزن (نقدي)"] = PermitDef("توجيه إذن الصرف للمخزن (نقدي)", "📦 توجيه إذن صرف للمحدد"),
        ["إصدار إذن التسليم والفاتورة نقدي"] = PermitDef("إصدار إذن التسليم والفاتورة نقدي", "🧾 إصدار فاتورة نقدي للمحدد"),
        ["مراجعة وفوترة النقدي"] = PermitDef("مراجعة وفوترة النقدي", "⤓ تصدير Excel"),

        // ===== مبيعات التصدير (بالدولار) =====
        ["الوكلاء تصدير (العملاء)"] = new ScreenDef {
            Name = "وكلاء التصدير بالدول",
            Tools = new(){ "＋ إضافة وكيل", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",90), new("اسم الوكيل",0,true), new("الدولة",130), new("الهاتف",150), new("الرصيد ($)",130) },
            Rows = new()
        },
        ["دليل أصناف التصدير"] = new ScreenDef {
            Name = "دليل أصناف التصدير (بالدولار)",
            Tools = new(){ "＋ إضافة صنف", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",110), new("اسم الصنف",0,true), new("الوحدة",100), new("سعر $",120), new("يعادل (ج.م)",130) },
            Rows = new()
        },
        ["قائمة أسعار التصدير"] = new ScreenDef {
            Name = "قائمة أسعار التصدير (بالدولار)",
            Tools = new(){ "⤓ تصدير Excel", "🖨 طباعة" },
            Columns = new(){ new("الكود",110), new("اسم الصنف",0,true), new("الوحدة",100), new("سعر $",120), new("يعادل (ج.م)",130) },
            Rows = new()
        },
        ["سعر صرف العملة (الدولار)"] = new ScreenDef {
            Name = "سعر صرف العملات المعتمد",
            Tools = new(){ "✎ تعديل السعر", "⤓ تصدير Excel" },
            Columns = new(){ new("العملة",0,true), new("الرمز",100), new("شراء",120), new("بيع",120), new("التاريخ",110) },
            Rows = new()
        },
        ["تصاريح مبيعات التصدير"] = ExportPermitDef("تصاريح مبيعات التصدير", "＋ تصريح تصدير جديد"),
        ["إنشاء تصريح تصدير"] = ExportPermitDef("إنشاء تصريح تصدير", "＋ تصريح تصدير جديد"),
        ["إذون مخزن التصدير (CPS)"] = ExportPermitDef("إذون مخزن التصدير (CPS)", "📦 توجيه إذن صرف تصدير"),
        ["مراجعة وفوترة التصدير"] = ExportPermitDef("مراجعة وفوترة التصدير", "🧾 إصدار فاتورة تصدير للمحدد"),
        ["مراجعة التصدير (المالية)"] = ExportPermitDef("مراجعة التصدير (المالية)", "⤓ تصدير Excel"),

        ["توجيه إذن الصرف للمخزن"] = new ScreenDef {
            Name = "توجيه إذن الصرف للمخزن",
            Tools = new(){ "📦 توجيه إذن صرف للمحدد", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم التصريح",120), new("التاريخ",100), new("العميل",0,true), new("عدد الأصناف",110), new("الإجمالي (ج.م)",140), new("الحالة",150), new("الفاتورة",110) },
            Rows = new()
        },
        ["إذون تسليم مبيعات محلي"] = new ScreenDef {
            Name = "إذون تسليم مبيعات محلي",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("العميل",0,true), new("عدد الأصناف",110), new("الإجمالي (ج.م)",140), new("الحالة",150), new("الفاتورة",110) },
            Rows = new()
        },
        ["مراجعة إذون تسليم المبيعات آجل"] = new ScreenDef {
            Name = "مراجعة إذون تسليم المبيعات آجل (بعد خروج الأمن)",
            Tools = new(){ "✅ اعتماد المراجعة للمحدد", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("العميل",0,true), new("عدد الأصناف",110), new("الإجمالي (ج.م)",140), new("الحالة",150), new("الفاتورة",110) },
            Rows = new()
        },
        ["إصدار إذن التسليم والفاتورة"] = new ScreenDef {
            Name = "إصدار إذن التسليم والفاتورة",
            Tools = new(){ "🧾 إصدار فاتورة للمحدد", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("العميل",0,true), new("عدد الأصناف",110), new("الإجمالي (ج.م)",140), new("الحالة",150), new("الفاتورة",110) },
            Rows = new()
        },
        ["إذون تسليم محلي (الأرشيف)"] = new ScreenDef {
            Name = "إذون تسليم محلي (الأرشيف)",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("العميل",0,true), new("عدد الأصناف",110), new("الإجمالي (ج.م)",140), new("الحالة",150), new("الفاتورة",110) },
            Rows = new()
        },
        ["استعلام منصرف الأصناف بإذون"] = new ScreenDef {
            Name = "استعلام منصرف الأصناف بإذون",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("الصنف",0,true), new("إجمالي الكمية المنصرفة",200), new("عدد الأذون",150) },
            Rows = new()
        },
        ["تعديل أسعار الأصناف"] = new ScreenDef {
            Name = "تعديل أسعار الأصناف",
            Tools = new(){ "✏ تعديل سعر المحدد", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",110), new("اسم الصنف",0,true), new("الوحدة",110), new("سعر البيع (ج.م)",150) },
            Rows = new()
        },
        ["دليل أصناف المبيعات (GS1)"] = new ScreenDef {
            Name = "دليل أصناف المبيعات (GS1)",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("كود الصنف",120), new("اسم الصنف",0,true), new("باركود GS1 (EAN-13)",200), new("الوحدة",110) },
            Rows = new()
        },

        // ===== المبيعات المحلية =====
        ["فواتير المبيعات المحلية"] = new ScreenDef {
            Name = "فواتير المبيعات المحلية",
            Tools = new(){ "＋ فاتورة جديدة", "⤓ تصدير Excel", "🖨 طباعة", "🧾 إرسال ETA" },
            Columns = new(){ new("رقم الفاتورة",120), new("التاريخ",110), new("العميل",0,true), new("عدد الأصناف",120), new("الإجمالي (ج.م)",140), new("الحالة",120) },
            Rows = new(){
                new[]{"10482","٢٨/١٢","مؤسسة النور للتوريدات","٦","٣٨٬٢٠٠","مرسلة ETA"},
                new[]{"10481","٢٨/١٢","معرض الحرمين للسيراميك","١٢","٧٤٬٥٠٠","مرسلة ETA"},
                new[]{"10480","٢٧/١٢","شركة البناء الحديث","٣","١٩٬٨٠٠","مسودة"},
                new[]{"10479","٢٧/١٢","مقاولات الدلتا","٢٠","١١٢٬٣٠٠","مرسلة ETA"},
            }
        },
        ["الوكلاء محلي (العملاء)"] = new ScreenDef {
            Name = "الوكلاء محلي (العملاء)",
            Tools = new(){ "＋ إضافة عميل", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",90), new("اسم العميل",0,true), new("الهاتف",130), new("المحافظة",130), new("المستحق (ج.م)",150) },
            Rows = new()
        },
        ["دليل أصناف المبيعات"] = new ScreenDef {
            Name = "دليل أصناف المبيعات",
            Tools = new(){ "＋ إضافة صنف", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",110), new("اسم الصنف",0,true), new("الوحدة",110), new("سعر البيع (ج.م)",150) },
            Rows = new()
        },
        ["المرتجعات"] = new ScreenDef {
            Name = "مرتجعات المبيعات",
            Tools = new(){ "＋ مرتجع", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم المرتجع",120), new("التاريخ",110), new("العميل",0,true), new("الفاتورة الأصلية",140), new("القيمة (ج.م)",130), new("السبب",150) },
            Rows = new()
        },
        ["بيان المبيعات"] = new ScreenDef {
            Name = "بيان المبيعات (حسب العميل)",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("العميل",0,true), new("عدد الفواتير",130), new("إجمالي المبيعات (ج.م)",190), new("المرتجعات (ج.م)",160), new("الصافي (ج.م)",170) },
            Rows = new()
        },

        // ===== المالية =====
        ["وارد الصندوق"] = new ScreenDef {
            Name = "وارد الصندوق (سندات القبض)",
            Tools = new(){ "＋ سند قبض", "⤓ تصدير Excel" },
            Columns = new(){ new("التاريخ",110), new("الجهة",0,true), new("البيان",260), new("المبلغ (ج.م)",140), new("المستخدم",120) },
            Rows = new()
        },
        ["صادر الصندوق"] = new ScreenDef {
            Name = "صادر الصندوق (سندات الصرف)",
            Tools = new(){ "＋ سند صرف", "⤓ تصدير Excel" },
            Columns = new(){ new("التاريخ",110), new("الجهة",0,true), new("البيان",260), new("المبلغ (ج.م)",140), new("المستخدم",120) },
            Rows = new()
        },
        ["يومية حركة الخزينة"] = new ScreenDef {
            Name = "يومية حركة الخزينة",
            Tools = new(){ "＋ حركة خزينة", "⤓ تصدير Excel" },
            Columns = new(){ new("التاريخ",110), new("البيان",0,true), new("وارد (ج.م)",120), new("منصرف (ج.م)",120), new("الرصيد (ج.م)",130), new("المستخدم",120) },
            Rows = new()
        },
        ["دليل وحسابات الموردين"] = new ScreenDef {
            Name = "دليل وحسابات الموردين",
            Tools = new(){ "＋ إضافة مورد", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",90), new("اسم المورد",0,true), new("الهاتف",130), new("التخصص",150), new("المستحق علينا (ج.م)",160), new("آخر تعامل",120) },
            Rows = new()
        },
        ["سجل الموردين الموحّد"] = new ScreenDef {
            Name = "سجل الموردين الموحّد",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",90), new("اسم المورد",0,true), new("الهاتف",130), new("التخصص",150), new("المستحق علينا (ج.م)",160), new("آخر تعامل",120) },
            Rows = new()
        },

        // ===== المالية — السلسلة المحاسبية (قيد مزدوج) =====
        ["شجرة التوجيه الحسابي"] = new ScreenDef {
            Name = "شجرة التوجيه الحسابي (دليل الحسابات)",
            Tools = new(){ "＋ إضافة حساب", "⤓ تصدير Excel" },
            Columns = new(){ new("كود الحساب",120), new("اسم الحساب",0,true), new("النوع",180) },
            Rows = new()
        },
        ["قيود اليومية"] = new ScreenDef {
            Name = "قيود اليومية",
            Tools = new(){ "＋ قيد جديد", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم القيد",110), new("التاريخ",100), new("البيان",0,true), new("مدين (من ح/)",180), new("دائن (إلى ح/)",180), new("المبلغ (ج.م)",140) },
            Rows = new()
        },
        ["الأستاذ العام"] = new ScreenDef {
            Name = "الأستاذ العام",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("الحساب",0,true), new("مدين (ج.م)",150), new("دائن (ج.م)",150), new("الرصيد (ج.م)",150) },
            Rows = new()
        },
        ["ميزان المراجعة"] = new ScreenDef {
            Name = "ميزان المراجعة",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("الحساب",0,true), new("مدين (ج.م)",170), new("دائن (ج.م)",170) },
            Rows = new()
        },
        ["قائمة الدخل"] = new ScreenDef {
            Name = "قائمة الدخل",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("البند",0,true), new("النوع",150), new("المبلغ (ج.م)",170) },
            Rows = new()
        },
        ["المركز المالي"] = new ScreenDef {
            Name = "المركز المالي (الميزانية)",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("البند",0,true), new("النوع",180), new("المبلغ (ج.م)",170) },
            Rows = new()
        },

        // ===== التكاليف =====
        ["حاسبة تكلفة المتر المربع"] = new ScreenDef {
            Name = "حاسبة تكلفة المتر المربع (أحبار + تعبئة)",
            Tools = new(){ "＋ تسعير صنف", "⤓ تصدير Excel" },
            // مطابق costing.product_meter_cost: تكلفة المتر = أحبار + تعبئة (RTL: الكود يمين)
            Columns = new(){ new("كود التصميم",120), new("اسم التصميم",0,true), new("المقاس",110), new("أحبار /م² (ج.م)",130), new("تعبئة /م² (ج.م)",130), new("إجمالي تكلفة المتر (ج.م)",160) },
            Rows = new()
        },
        ["لوحة حصر الإنتاج التام"] = new ScreenDef {
            Name = "لوحة حصر الإنتاج التام",
            Tools = new(){ "＋ تسجيل إنتاج", "⬆ استيراد شيت الإنتاج", "⤓ تصدير Excel" },
            Columns = new(){ new("الصنف",0,true), new("إنتاج تام (م²)",150), new("درجة أولى %",130), new("هالك %",120), new("صافي المتاح",140) },
            Rows = new(){
                new[]{"٢٨/١٢","خط ١","بورسلين ٦٠×٦٠ أبيض","٣٬٢٠٠","٢٬٩٨٠","٦٪"},
                new[]{"٢٨/١٢","خط ٢","سيراميك ٤٠×٤٠ بيج","٤٬١٠٠","٣٬٨٥٠","٥٪"},
            }
        },

        // ===== الضرائب =====
        ["حسابات الضرائب"] = new ScreenDef {
            Name = "حسابات الضرائب (ملخص ض.ق.م)",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("البند",0,true), new("القيمة (ج.م)",200), new("ملاحظة",220) },
            Rows = new()
        },
        ["الفواتير الإلكترونية"] = new ScreenDef {
            Name = "الفواتير الإلكترونية (ETA)",
            Tools = new(){ "🧾 إرسال مستند", "🔄 مزامنة", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الفاتورة",120), new("التاريخ",100), new("العميل",0,true), new("القيمة (ج.م)",130), new("ض.ق.م ١٤٪ (ج.م)",140), new("الإجمالي شامل الضريبة",170), new("حالة ETA",130) },
            Rows = new()
        },

        // ===== المالية — كشوف الحسابات =====
        ["كشف حساب العملاء"] = new ScreenDef {
            Name = "كشف حساب العملاء",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("العميل",0,true), new("مدين (فواتير شاملة الضريبة)",220), new("دائن (تحصيل)",170), new("الرصيد المستحق (ج.م)",180) },
            Rows = new()
        },
        ["حسابات العملاء وكشف الحركات"] = new ScreenDef {
            Name = "حسابات العملاء وكشف الحركات",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("العميل",0,true), new("مدين (فواتير شاملة الضريبة)",220), new("دائن (تحصيل)",170), new("الرصيد المستحق (ج.م)",180) },
            Rows = new()
        },
        ["حساب المبيعات"] = new ScreenDef {
            Name = "حساب المبيعات",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الفاتورة",120), new("التاريخ",100), new("العميل",0,true), new("صافي المبيعات (ج.م)",160), new("ض.ق.م ١٤٪",140), new("الإجمالي",150), new("الحالة",120) },
            Rows = new()
        },
        ["كشف حساب الموردين"] = new ScreenDef {
            Name = "كشف حساب الموردين",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("المورد",0,true), new("مشتريات (دائن علينا)",190), new("مسدّد (مدين)",160), new("الرصيد المستحق (ج.م)",180) },
            Rows = new()
        },

        // ===== المالية — المشتريات =====
        ["مشتريات المواد الخام"] = PurchaseDef("مشتريات المواد الخام"),
        ["مشتريات قطع الغيار"] = PurchaseDef("مشتريات قطع الغيار"),
        ["مشتريات الزيوت والمحروقات"] = PurchaseDef("مشتريات الزيوت والمحروقات"),
        ["مشتريات التعبئة والتغليف"] = PurchaseDef("مشتريات التعبئة والتغليف"),
        ["مشتريات الصيانة والإصلاح"] = PurchaseDef("مشتريات الصيانة والإصلاح"),
        ["مشتريات الكتابة والطباعة"] = PurchaseDef("مشتريات الكتابة والطباعة"),
        ["اليومية الشهرية للمشتريات"] = new ScreenDef {
            Name = "اليومية الشهرية للمشتريات",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("فئة المشتريات",0,true), new("عدد الأوامر",150), new("الإجمالي (ج.م)",180) },
            Rows = new()
        },

        // ===== المخازن =====
        ["المخازن (كل المخازن)"] = new ScreenDef {
            Name = "المخازن (أرصدة الإنتاج التام)",
            Tools = new(){ "＋ حركة مخزون", "⤓ تصدير Excel" },
            Columns = new(){ new("الصنف",0,true), new("المخزن",140), new("رصيد المخزن",130), new("منصرف مبيعات",130), new("المتاح",120), new("الوحدة",90) },
            Rows = new()
        },
        ["صرف وتسليم المبيعات"] = new ScreenDef {
            Name = "صرف وتسليم المبيعات (المنصرف بأذون)",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("الصنف",0,true), new("إجمالي الكمية المنصرفة",200), new("عدد الأذون",150) },
            Rows = new()
        },

        // ===== مكتب الأمن =====
        ["بيان دخول الموظفين (حضور)"] = new ScreenDef {
            Name = "بيان دخول الموظفين (حضور)",
            Tools = new(){ "⤓ تصدير Excel", "🔄 تحديث" },
            Columns = new(){ new("الكود",90), new("الاسم",0,true), new("النوع",120), new("الوقت",120), new("البوابة",130), new("الحالة",120) },
            Rows = new(){
                new[]{"1002","أحمد علي حسن","دخول","١٥:٢٠","بوابة ١","مسجّل"},
                new[]{"1005","مصطفى كمال رزق","دخول","٢٣:٠٥","بوابة ٢","مسجّل"},
            }
        },

        // ===== الإدارة =====
        ["المستخدمين والصلاحيات"] = new ScreenDef {
            Name = "المستخدمين والصلاحيات",
            Tools = new(){ "＋ إضافة مستخدم", "🔑 الصلاحيات" },
            Columns = new(){ new("اسم المستخدم",150), new("الاسم",0,true), new("الدور",150), new("القسم",150), new("آخر دخول",130), new("الحالة",110) },
            Rows = new(){
                new[]{"admin","محمد حازم نوّار","مدير النظام","الإدارة","٢٨/١٢ ٠٧:٢٠","نشط"},
                new[]{"mona","منى سعيد","محاسب","الإدارة المالية","٢٨/١٢ ٠٨:٠٥","نشط"},
                new[]{"gate1","أمن البوابة ١","أمن بوابة","مكتب الأمن","٢٨/١٢ ٠٦:٠٠","نشط"},
            }
        },

        // ===== شاشات مُولّدة (عروض ببيانات نموذجية — جاهزة للربط بالحسابات) =====
        ["توجيهات صادر الصندوق"] = new ScreenDef {
            Name = "توجيهات صادر الصندوق (المدفوعات الفعلية)",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("التاريخ",100), new("الجهة",0,true), new("البيان",240), new("القيمة (ج.م)",140), new("المستخدم",120) },
            Rows = new()
        },
        ["الموافقة على تصاريح الصرف"] = new ScreenDef {
            Name = "الموافقة على تصاريح الصرف",
            Tools = new(){ "✅ اعتماد المحدد", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الطلب",120), new("التاريخ",100), new("الجهة",0,true), new("البيان",220), new("القيمة (ج.م)",130), new("الحالة",120) },
            Rows = new(){
                new[]{"RQ-88","٢٨/١٢","إدارة المصنع","صرف نقدية صيانة","١٢,٠٠٠","بانتظار الاعتماد"},
                new[]{"RQ-87","٢٧/١٢","المخازن","صرف خامات للإنتاج","٣٤,٠٠٠","معتمد"}
            }
        },
        ["الرقابة والتدقيق"] = new ScreenDef {
            Name = "الرقابة والتدقيق (مسار تدقيق القيود)",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("رقم القيد",110), new("التاريخ",100), new("البيان",0,true), new("مدين (ح/)",180), new("دائن (ح/)",180), new("القيمة (ج.م)",130) },
            Rows = new()
        },
        ["الأصول الثابتة والإهلاك"] = new ScreenDef {
            Name = "الأصول الثابتة والإهلاك",
            Tools = new(){ "＋ أصل", "🧮 تشغيل الإهلاك", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",100), new("الأصل",0,true), new("تاريخ الشراء",120), new("التكلفة",130), new("الإهلاك المجمع",140), new("القيمة الدفترية",140) },
            Rows = new(){
                new[]{"FA-01","خط إنتاج بورسلين","٢٠٢١","٤,٥٠٠,٠٠٠","١,٣٥٠,٠٠٠","٣,١٥٠,٠٠٠"},
                new[]{"FA-02","فرن نفقي","٢٠٢٠","٢,٨٠٠,٠٠٠","١,١٢٠,٠٠٠","١,٦٨٠,٠٠٠"},
                new[]{"FA-03","أوناش شوكية (٣)","٢٠٢٢","٩٠٠,٠٠٠","١٨٠,٠٠٠","٧٢٠,٠٠٠"}
            }
        },
        ["وارد الشيكات (أوراق القبض)"] = new ScreenDef {
            Name = "وارد الشيكات (أوراق القبض)",
            Tools = new(){ "＋ قيد بنكي", "⤓ تصدير Excel" },
            Columns = new(){ new("التاريخ",100), new("البيان",0,true), new("البنك",150), new("رقم المرجع",130), new("المبلغ (ج.م)",140), new("الحالة",120) },
            Rows = new(){
                new[]{"٢٨/١٢","إيداع تحصيل عملاء","مصر - فرع المنطقة الصناعية","DEP-1182","٨٦,٤٠٠","تم"},
                new[]{"٢٧/١٢","شيك مورد فلسبار","الأهلي","CHQ-5540","٣٨,٤٠٠","تحت التحصيل"},
                new[]{"٢٦/١٢","تحويل وارد","QNB","TRF-9087","١١٠,٦٠٠","تم"}
            }
        },
        ["المقبوضات البنكية"] = new ScreenDef {
            Name = "المقبوضات البنكية",
            Tools = new(){ "＋ قيد بنكي", "⤓ تصدير Excel" },
            Columns = new(){ new("التاريخ",100), new("البيان",0,true), new("البنك",150), new("رقم المرجع",130), new("المبلغ (ج.م)",140), new("الحالة",120) },
            Rows = new(){
                new[]{"٢٨/١٢","إيداع تحصيل عملاء","مصر - فرع المنطقة الصناعية","DEP-1182","٨٦,٤٠٠","تم"},
                new[]{"٢٧/١٢","شيك مورد فلسبار","الأهلي","CHQ-5540","٣٨,٤٠٠","تحت التحصيل"},
                new[]{"٢٦/١٢","تحويل وارد","QNB","TRF-9087","١١٠,٦٠٠","تم"}
            }
        },
        ["الإيداعات البنكية (خزنة ← بنك)"] = new ScreenDef {
            Name = "الإيداعات البنكية (خزنة ← بنك)",
            Tools = new(){ "＋ قيد بنكي", "⤓ تصدير Excel" },
            Columns = new(){ new("التاريخ",100), new("البيان",0,true), new("البنك",150), new("رقم المرجع",130), new("المبلغ (ج.م)",140), new("الحالة",120) },
            Rows = new(){
                new[]{"٢٨/١٢","إيداع تحصيل عملاء","مصر - فرع المنطقة الصناعية","DEP-1182","٨٦,٤٠٠","تم"},
                new[]{"٢٧/١٢","شيك مورد فلسبار","الأهلي","CHQ-5540","٣٨,٤٠٠","تحت التحصيل"},
                new[]{"٢٦/١٢","تحويل وارد","QNB","TRF-9087","١١٠,٦٠٠","تم"}
            }
        },
        ["حساب مسحوبات العملاء"] = new ScreenDef {
            Name = "حساب مسحوبات العملاء (المستحق)",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("العميل",0,true), new("مدين (فواتير شاملة الضريبة)",220), new("دائن (تحصيل)",170), new("الرصيد المستحق (ج.م)",180) },
            Rows = new()
        },
        ["وارد الصندوق - عملاء آجل"] = new ScreenDef {
            Name = "وارد الصندوق - تحصيل العملاء",
            Tools = new(){ "＋ سند قبض", "⤓ تصدير Excel" },
            Columns = new(){ new("التاريخ",100), new("العميل",0,true), new("البيان",220), new("المبلغ (ج.م)",140), new("المستخدم",120) },
            Rows = new()
        },
        ["إقرار الخصم (نموذج 41)"] = new ScreenDef {
            Name = "إقرار الخصم (نموذج 41)",
            Tools = new(){ "📄 إقرار نموذج 41", "⤓ تصدير Excel" },
            Columns = new(){ new("المورد/العميل",0,true), new("نوع التعامل",170), new("النسبة %",110), new("الأساس (ج.م)",140), new("المخصوم (ج.م)",140) },
            Rows = new(){
                new[]{"مؤسسة النور للتوريدات","توريدات","١%","٨٦,٤٠٠","٨٦٤"},
                new[]{"مقاولات الدلتا","مقاولات","٣%","١١٠,٦٠٠","٣,٣١٨"},
                new[]{"شركة البناء الحديث","خدمات","٥%","١٩,٨٠٠","٩٩٠"}
            }
        },
        ["الأرصدة والتكاليف الافتتاحية"] = new ScreenDef {
            Name = "الأرصدة والتكاليف الافتتاحية",
            Tools = new(){ "💾 ترحيل الأرصدة", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",100), new("الصنف/الحساب",0,true), new("الرصيد الافتتاحي",150), new("القيمة (ج.م)",140), new("التاريخ",110) },
            Rows = new(){
                new[]{"RM-01","طفلة حمراء","٤٠٠ طن","٣٤٠,٠٠٠","٠١/٠١"},
                new[]{"CR-01","كرتون ٦٠×٦٠","١٢,٠٠٠","٢٢٢,٠٠٠","٠١/٠١"}
            }
        },
        ["تسعير أذونات الإضافة (قطع غيار)"] = new ScreenDef {
            Name = "تسعير أذونات الإضافة (قطع غيار)",
            Tools = new(){ "🧮 تسعير الإذن", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("الصنف",0,true), new("المورد/الجهة",200), new("الكمية",110), new("الحالة",140) },
            Rows = new(){
                new[]{"AD-204","٢٨/١٢","طفلة حمراء","٤٠ طن","٨٥٠","34,000"},
                new[]{"AD-203","٢٧/١٢","فلسبار صودي","١٢ طن","٣,٢٠٠","38,400"},
                new[]{"AD-202","٢٦/١٢","كاولينا","٢٥ طن","١,٤٥٠","36,250"}
            }
        },
        ["كارتة الصنف المالية (قطع غيار)"] = new ScreenDef {
            Name = "كارتة الصنف المالية (قطع غيار)",
            Tools = new(){ "⤓ تصدير Excel", "🖨 طباعة الكارتة" },
            Columns = new(){ new("التاريخ",100), new("الحركة",110), new("رقم الإذن",110), new("المورد/الجهة",190), new("الكمية",100), new("سعر الوحدة",120), new("القيمة",120), new("الرصيد التراكمي",130), new("المتوسط المرجح",130) },
            Rows = new(){
                new[]{"٢٨/١٢","رصيد افتتاحي","—","—","١٢٠","٨٥٠"},
                new[]{"٢٧/١٢","إذن إضافة AD-203","٤٠","—","١٦٠","٨٦٢"},
                new[]{"٢٦/١٢","إذن صرف للإنتاج","—","٣٠","١٣٠","٨٦٢"}
            }
        },
        ["بيان تكلفة منصرف قطع الغيار"] = new ScreenDef {
            Name = "بيان تكلفة منصرف قطع الغيار",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("النوع",120), new("الصنف",0,true), new("الكمية",120), new("القيمة (ج.م)",130) },
            Rows = new(){
                new[]{"AD-204","٢٨/١٢","إضافة","طفلة حمراء","٤٠ طن","٣٤,٠٠٠"},
                new[]{"SR-311","٢٧/١٢","صرف","فلسبار صودي","١٢ طن","٣٨,٤٠٠"}
            }
        },
        ["دليل وتسعير الخامات"] = new ScreenDef {
            Name = "دليل وتسعير الخامات",
            Tools = new(){ "＋ إضافة صنف", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",100), new("الصنف",0,true), new("الوحدة",90), new("الرصيد",110), new("سعر التقييم (ج.م)",150) },
            Rows = new(){
                new[]{"RM-01","طفلة حمراء","طن","٤٠٠","٨٥٠"},
                new[]{"RM-02","فلسبار صودي","طن","٨٥","٣,٢٠٠"},
                new[]{"RM-03","كاولينا","طن","٢١٠","١,٤٥٠"},
                new[]{"RM-04","رمل سيليكا","طن","٦٢٠","٤٢٠"}
            }
        },
        ["تسعير أذونات الخامات"] = new ScreenDef {
            Name = "تسعير أذونات الخامات",
            Tools = new(){ "🧮 تسعير الإذن", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("الصنف",0,true), new("المورد/الجهة",200), new("الكمية",110), new("الحالة",140) },
            Rows = new(){
                new[]{"AD-204","٢٨/١٢","طفلة حمراء","٤٠ طن","٨٥٠","34,000"},
                new[]{"AD-203","٢٧/١٢","فلسبار صودي","١٢ طن","٣,٢٠٠","38,400"},
                new[]{"AD-202","٢٦/١٢","كاولينا","٢٥ طن","١,٤٥٠","36,250"}
            }
        },
        ["كارتة صنف الخامات"] = new ScreenDef {
            Name = "كارتة صنف الخامات",
            Tools = new(){ "⤓ تصدير Excel", "🖨 طباعة الكارتة" },
            Columns = new(){ new("التاريخ",100), new("الحركة",110), new("رقم الإذن",110), new("المورد/الجهة",190), new("الكمية",100), new("سعر الوحدة",120), new("القيمة",120), new("الرصيد التراكمي",130), new("المتوسط المرجح",130) },
            Rows = new(){
                new[]{"٢٨/١٢","رصيد افتتاحي","—","—","١٢٠","٨٥٠"},
                new[]{"٢٧/١٢","إذن إضافة AD-203","٤٠","—","١٦٠","٨٦٢"},
                new[]{"٢٦/١٢","إذن صرف للإنتاج","—","٣٠","١٣٠","٨٦٢"}
            }
        },
        ["بطاقات الخلطات والمعايير"] = new ScreenDef {
            Name = "بطاقات الخلطات والمعايير",
            Tools = new(){ "＋ بطاقة", "💾 حفظ", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",100), new("الخلطة/المعيار",0,true), new("المكوّن",170), new("النسبة %",120), new("التكلفة (ج.م)",130) },
            Rows = new(){
                new[]{"MX-01","خلطة بودرة بورسلين","طفلة + فلسبار + كاولينا","٥٠/٣٠/٢٠","٩٨٥"},
                new[]{"MX-02","معيار تزجيج","فريت + أكاسيد","٨٥/١٥","١,٢٤٠"}
            }
        },
        ["سجل بطاقات التكلفة المحفوظة"] = new ScreenDef {
            Name = "سجل بطاقات التكلفة المحفوظة",
            Tools = new(){ "⤓ تصدير Excel" },
            // نفس بنية product_meter_cost: أحبار + تعبئة (RTL: الكود يمين)
            Columns = new(){ new("كود التصميم",120), new("اسم التصميم",0,true), new("المقاس",110), new("أحبار /م²",120), new("تعبئة /م²",120), new("إجمالي تكلفة المتر",150) },
            Rows = new()
        },
        ["دليل وأرصدة أصناف الكرتون"] = new ScreenDef {
            Name = "دليل وأرصدة أصناف الكرتون",
            Tools = new(){ "＋ إضافة صنف", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",100), new("الصنف",0,true), new("الوحدة",90), new("الرصيد",110), new("سعر التقييم (ج.م)",150) },
            Rows = new(){
                new[]{"CR-01","كرتون ٦٠×٦٠","كرتونة","١٢,٠٠٠","١٨.٥"},
                new[]{"CR-02","كرتون ٤٠×٤٠","كرتونة","٩,٥٠٠","١٢.٠"},
                new[]{"CR-03","زوايا فوم","زاوية","٤٠,٠٠٠","٠.٧٥"}
            }
        },
        ["تسعير أذونات إضافة الكرتون"] = new ScreenDef {
            Name = "تسعير أذونات إضافة الكرتون",
            Tools = new(){ "🧮 تسعير الإذن", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("الصنف",0,true), new("المورد/الجهة",200), new("الكمية",110), new("الحالة",140) },
            Rows = new(){
                new[]{"AD-204","٢٨/١٢","طفلة حمراء","٤٠ طن","٨٥٠","34,000"},
                new[]{"AD-203","٢٧/١٢","فلسبار صودي","١٢ طن","٣,٢٠٠","38,400"},
                new[]{"AD-202","٢٦/١٢","كاولينا","٢٥ طن","١,٤٥٠","36,250"}
            }
        },
        ["تسعير إضافة الأدوات والمطبوعات"] = new ScreenDef {
            Name = "تسعير إضافة الأدوات والمطبوعات",
            Tools = new(){ "🧮 تسعير الإذن", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("الصنف",0,true), new("المورد/الجهة",200), new("الكمية",110), new("الحالة",140) },
            Rows = new(){
                new[]{"AD-204","٢٨/١٢","طفلة حمراء","٤٠ طن","٨٥٠","34,000"},
                new[]{"AD-203","٢٧/١٢","فلسبار صودي","١٢ طن","٣,٢٠٠","38,400"},
                new[]{"AD-202","٢٦/١٢","كاولينا","٢٥ طن","١,٤٥٠","36,250"}
            }
        },
        ["كارتة صنف المهمات والتعبئة"] = new ScreenDef {
            Name = "كارتة صنف المهمات والتعبئة",
            Tools = new(){ "⤓ تصدير Excel", "🖨 طباعة الكارتة" },
            Columns = new(){ new("التاريخ",100), new("الحركة",110), new("رقم الإذن",110), new("المورد/الجهة",190), new("الكمية",100), new("سعر الوحدة",120), new("القيمة",120), new("الرصيد التراكمي",130), new("المتوسط المرجح",130) },
            Rows = new(){
                new[]{"٢٨/١٢","رصيد افتتاحي","—","—","١٢٠","٨٥٠"},
                new[]{"٢٧/١٢","إذن إضافة AD-203","٤٠","—","١٦٠","٨٦٢"},
                new[]{"٢٦/١٢","إذن صرف للإنتاج","—","٣٠","١٣٠","٨٦٢"}
            }
        },
        ["تسعير منصرف الكرتون والمهمات"] = new ScreenDef {
            Name = "تسعير منصرف الكرتون والمهمات",
            Tools = new(){ "🧮 تسعير الإذن", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("الصنف",0,true), new("الكمية",110), new("سعر الوحدة",120), new("القيمة (ج.م)",130) },
            Rows = new(){
                new[]{"AD-204","٢٨/١٢","طفلة حمراء","٤٠ طن","٨٥٠","34,000"},
                new[]{"AD-203","٢٧/١٢","فلسبار صودي","١٢ طن","٣,٢٠٠","38,400"},
                new[]{"AD-202","٢٦/١٢","كاولينا","٢٥ طن","١,٤٥٠","36,250"}
            }
        },
        ["معايير تكلفة التعبئة للمتر"] = new ScreenDef {
            Name = "معايير تكلفة التعبئة للمتر",
            Tools = new(){ "＋ بطاقة", "💾 حفظ", "⤓ تصدير Excel" },
            Columns = new(){ new("المقاس",90), new("صنف الكرتون",160), new("سعر الكرتونة",120), new("أمتار الكرتونة",130), new("كراتين/بالتة",120), new("سعر البالتة",120), new("الهالك %",100), new("الكرتون/م",120), new("البالتة/م",120), new("الإجمالي/م (ج.م)",150) },
            Rows = new(){
                new[]{"MX-01","خلطة بودرة بورسلين","طفلة + فلسبار + كاولينا","٥٠/٣٠/٢٠","٩٨٥"},
                new[]{"MX-02","معيار تزجيج","فريت + أكاسيد","٨٥/١٥","١,٢٤٠"}
            }
        },
        ["سجل أذونات وتوريدات المخزن"] = new ScreenDef {
            Name = "سجل أذونات وتوريدات المخزن",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("النوع",120), new("الصنف",0,true), new("الكمية",120), new("القيمة (ج.م)",130) },
            Rows = new(){
                new[]{"٢٨/١٢ ٠٩:١٢","admin","إصدار فاتورة","المبيعات المحلية","10482"},
                new[]{"٢٨/١٢ ٠٨:٥٥","mona","قيد يومية","المالية","J-010"},
                new[]{"٢٨/١٢ ٠٨:٤٠","admin","توجيه إذن صرف","المخازن","T-304"}
            }
        },
        ["دليل وتقييم أصناف الزيوت"] = new ScreenDef {
            Name = "دليل وتقييم أصناف الزيوت",
            Tools = new(){ "＋ إضافة صنف", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",100), new("الصنف",0,true), new("الوحدة",90), new("الرصيد",110), new("سعر التقييم (ج.م)",150) },
            Rows = new(){
                new[]{"OL-01","زيت ديزل","لتر","١٨,٠٠٠","١٥.٢٥"},
                new[]{"OL-02","زيت هيدروليك","لتر","٢,٤٠٠","٦٨.٠"},
                new[]{"OL-03","شحم تزييت","كجم","٥٠٠","٩٥.٠"}
            }
        },
        ["تسعير أذونات الزيوت"] = new ScreenDef {
            Name = "تسعير أذونات الزيوت",
            Tools = new(){ "🧮 تسعير الإذن", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("الصنف",0,true), new("المورد/الجهة",200), new("الكمية",110), new("الحالة",140) },
            Rows = new(){
                new[]{"AD-204","٢٨/١٢","طفلة حمراء","٤٠ طن","٨٥٠","34,000"},
                new[]{"AD-203","٢٧/١٢","فلسبار صودي","١٢ طن","٣,٢٠٠","38,400"},
                new[]{"AD-202","٢٦/١٢","كاولينا","٢٥ طن","١,٤٥٠","36,250"}
            }
        },
        ["كارتة الصنف بالمتوسط"] = new ScreenDef {
            Name = "كارتة الصنف بالمتوسط",
            Tools = new(){ "⤓ تصدير Excel", "🖨 طباعة الكارتة" },
            Columns = new(){ new("التاريخ",100), new("الحركة",110), new("رقم الإذن",110), new("المورد/الجهة",190), new("الكمية",100), new("سعر الوحدة",120), new("القيمة",120), new("الرصيد التراكمي",130), new("المتوسط المرجح",130) },
            Rows = new(){
                new[]{"٢٨/١٢","رصيد افتتاحي","—","—","١٢٠","٨٥٠"},
                new[]{"٢٧/١٢","إذن إضافة AD-203","٤٠","—","١٦٠","٨٦٢"},
                new[]{"٢٦/١٢","إذن صرف للإنتاج","—","٣٠","١٣٠","٨٦٢"}
            }
        },
        ["سجل أذون الإضافة والصرف (زيوت)"] = new ScreenDef {
            Name = "سجل أذون الإضافة والصرف (زيوت)",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("النوع",120), new("الصنف",0,true), new("الكمية",120), new("القيمة (ج.م)",130) },
            Rows = new(){
                new[]{"٢٨/١٢ ٠٩:١٢","admin","إصدار فاتورة","المبيعات المحلية","10482"},
                new[]{"٢٨/١٢ ٠٨:٥٥","mona","قيد يومية","المالية","J-010"},
                new[]{"٢٨/١٢ ٠٨:٤٠","admin","توجيه إذن صرف","المخازن","T-304"}
            }
        },
        ["مجمع تكاليف الأقسام"] = new ScreenDef {
            Name = "مجمع تكاليف الأقسام (من صرف الخامات الفعلي)",
            Tools = new(){ "⤓ تصدير Excel", "🖨 طباعة" },
            Columns = new(){ new("القسم",0,true), new("قيمة الخامات المنصرفة (ج.م)",200), new("عدد الأذون",130) },
            Rows = new()
        },
        ["حصر الرقابة الفنية"] = new ScreenDef {
            Name = "حصر الرقابة الفنية",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("الصنف",0,true), new("إنتاج تام (م²)",150), new("درجة أولى %",130), new("هالك %",120), new("صافي المتاح",140) },
            Rows = new(){
                new[]{"٢٨/١٢ ٠٩:١٢","admin","إصدار فاتورة","المبيعات المحلية","10482"},
                new[]{"٢٨/١٢ ٠٨:٥٥","mona","قيد يومية","المالية","J-010"},
                new[]{"٢٨/١٢ ٠٨:٤٠","admin","توجيه إذن صرف","المخازن","T-304"}
            }
        },
        ["استيراد شيت إكسيل الإنتاج"] = new ScreenDef {
            Name = "استيراد شيت إكسيل الإنتاج",
            Tools = new(){ "📥 استيراد ملف Excel", "✅ ترحيل" },
            Columns = new(){ new("الصف",80), new("الصنف",0,true), new("الكمية",120), new("حالة الاستيراد",150) },
            Rows = new(){
                new[]{"1","بورسلين ٦٠×٦٠ أبيض","١٢٤٠٠","جاهز"},
                new[]{"2","سيراميك ٤٠×٤٠ بيج","٨٦٠٠","جاهز"}
            }
        },
        ["كارتة تكلفة المتر المربع"] = new ScreenDef {
            Name = "كارتة تكلفة المتر المربع (ربط الخامات بالإنتاج)",
            Tools = new(){ "⤓ تصدير Excel", "🖨 طباعة الكارتة" },
            Columns = new(){ new("الصنف",0,true), new("تكلفة الخامات/م² (ج.م)",190), new("سعر البيع (ج.م)",150) },
            Rows = new()
        },
        ["مطابقة إضافات المخزن (CPS)"] = new ScreenDef {
            Name = "مطابقة إضافات المخزن (CPS)",
            Tools = new(){ "🔍 مطابقة", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("الصنف",0,true), new("كمية الإضافة",140), new("رصيد المخزن",130), new("الحالة",120) },
            Rows = new(){
                new[]{"CPS-77","٢٨/١٢","بورسلين ٦٠×٦٠ أبيض","٨,٠٠٠","١٢,٤٠٠","مطابق"},
                new[]{"CPS-76","٢٧/١٢","سيراميك ٤٠×٤٠ بيج","٦,٠٠٠","٨,٦٠٠","مطابق"}
            }
        },
        ["تسجيل خلط المبخور"] = new ScreenDef {
            Name = "تسجيل خلط المبخور",
            Tools = new(){ "＋ بطاقة", "💾 حفظ", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",100), new("الخلطة/المعيار",0,true), new("المكوّن",170), new("النسبة %",120), new("التكلفة (ج.م)",130) },
            Rows = new(){
                new[]{"MX-01","خلطة بودرة بورسلين","طفلة + فلسبار + كاولينا","٥٠/٣٠/٢٠","٩٨٥"},
                new[]{"MX-02","معيار تزجيج","فريت + أكاسيد","٨٥/١٥","١,٢٤٠"}
            }
        },
        ["أذونات منصرف التكاليف"] = new ScreenDef {
            Name = "أذونات منصرف التكاليف",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("النوع",120), new("الصنف",0,true), new("الكمية",120), new("القيمة (ج.م)",130) },
            Rows = new(){
                new[]{"AD-204","٢٨/١٢","إضافة","طفلة حمراء","٤٠ طن","٣٤,٠٠٠"},
                new[]{"SR-311","٢٧/١٢","صرف","فلسبار صودي","١٢ طن","٣٨,٤٠٠"}
            }
        },
        ["سجل رقابة وتدقيق التكاليف"] = new ScreenDef {
            Name = "سجل رقابة وتدقيق التكاليف",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("النوع",120), new("الصنف",0,true), new("الكمية",120), new("القيمة (ج.م)",130) },
            Rows = new(){
                new[]{"٢٨/١٢ ٠٩:١٢","admin","إصدار فاتورة","المبيعات المحلية","10482"},
                new[]{"٢٨/١٢ ٠٨:٥٥","mona","قيد يومية","المالية","J-010"},
                new[]{"٢٨/١٢ ٠٨:٤٠","admin","توجيه إذن صرف","المخازن","T-304"}
            }
        },
        ["لوحة التنبيهات"] = new ScreenDef {
            Name = "لوحة التنبيهات",
            Tools = new(){ "⤓ تصدير Excel", "🔄 تحديث" },
            Columns = new(){ new("النوع",120), new("الموظف/الجهة",0,true), new("التنبيه",300), new("التاريخ",110) },
            Rows = new(){
                new[]{"بورسلين ٦٠×٦٠ أبيض","١٢,٤٠٠","٩٢٪","٥٪","١١,٤٠٨"},
                new[]{"سيراميك ٤٠×٤٠ بيج","٨,٦٠٠","٨٩٪","٧٪","٧,٦٥٤"},
                new[]{"حوائط ٣٠×٦٠ رمادي","٦,٢٠٠","٩٠٪","٦٪","٥,٥٨٠"}
            }
        },
        ["تحليل التسكين (داش بورد)"] = new ScreenDef {
            Name = "تحليل التسكين (داش بورد)",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("القسم",0,true), new("عدد الموظفين",150), new("حاضر",110), new("غياب",110), new("نسبة الإشغال",130) },
            Rows = new(){
                new[]{"الإنتاج","١٢٤","١١٨","٦","٩٥٪"},
                new[]{"التعبئة","٤٨","٤٥","٣","٩٤٪"},
                new[]{"الإدارة","٢٢","٢١","١","٩٥٪"}
            }
        },
        ["تسجيل كروت الموظفين"] = new ScreenDef {
            Name = "تسجيل كروت الموظفين",
            Tools = new(){ "＋ تسجيل", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",90), new("اسم الموظف",0,true), new("رقم الكارت",130), new("البصمة",120), new("الحالة",120) },
            Rows = new(){
                new[]{"1001","محمد عامر السيد","C-1001","مفعّلة","نشط"},
                new[]{"1002","أحمد علي حسن","C-1002","مفعّلة","نشط"}
            }
        },
        ["محطة الحضور (الكارت)"] = new ScreenDef {
            Name = "محطة الحضور (الكارت)",
            Tools = new(){ "＋ تسجيل", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",90), new("اسم الموظف",0,true), new("رقم الكارت",130), new("البصمة",120), new("الحالة",120) },
            Rows = new(){
                new[]{"1001","محمد عامر السيد","C-1001","مفعّلة","نشط"},
                new[]{"1002","أحمد علي حسن","C-1002","مفعّلة","نشط"}
            }
        },
        ["نسيان ضرب الكارت"] = new ScreenDef {
            Name = "نسيان ضرب الكارت",
            Tools = new(){ "＋ تسجيل", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",90), new("اسم الموظف",0,true), new("التاريخ",110), new("الوقت",110), new("الحالة",130) },
            Rows = new(){
                new[]{"1002","أحمد علي حسن","٢٨/١٢","١٥:٢٠","داخل الآن"},
                new[]{"1005","مصطفى كمال رزق","٢٨/١٢","٢٣:٠٥","داخل الآن"}
            }
        },
        ["من بالداخل الآن"] = new ScreenDef {
            Name = "من بالداخل الآن",
            Tools = new(){ "＋ تسجيل", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",90), new("اسم الموظف",0,true), new("التاريخ",110), new("الوقت",110), new("الحالة",130) },
            Rows = new(){
                new[]{"1002","أحمد علي حسن","٢٨/١٢","١٥:٢٠","داخل الآن"},
                new[]{"1005","مصطفى كمال رزق","٢٨/١٢","٢٣:٠٥","داخل الآن"}
            }
        },
        ["مراسلات الموظفين (QR)"] = new ScreenDef {
            Name = "مراسلات الموظفين (QR)",
            Tools = new(){ "＋ مراسلة جديدة", "🖨 طباعة QR", "⤓ تصدير Excel" },
            // مطابق hr.letters_list / PostalLetter: إلى, المحافظة, رقم المحافظة, العنوان, الهاتف
            Columns = new(){ new("إلى",0,true), new("المحافظة",140), new("رقم المحافظة",110), new("العنوان",0,true), new("الهاتف",150) },
            Rows = new()
        },
        ["التقرير الشامل"] = new ScreenDef {
            Name = "التقرير الشامل",
            Tools = new(){ "⤓ تصدير Excel", "🖨 طباعة" },
            // مطابق hr.comprehensive: تقرير حضور يومي حقيقي (RTL: الكود يمين)
            Columns = new(){ new("كود",90), new("اسم الموظف",0,true), new("القسم",130), new("المصنع",120), new("الوردية",110), new("الحالة",110), new("الحضور",90), new("الانصراف",90), new("التأخير",90) },
            Rows = new()
        },
        ["تسجيل المؤثرات والجزاءات"] = new ScreenDef {
            Name = "تسجيل المؤثرات والجزاءات",
            Tools = new(){ "＋ تسجيل مؤثر", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",90), new("اسم الموظف",0,true), new("التاريخ",110), new("الحركة",170), new("القيمة",120) },
            Rows = new(){
                new[]{"1004","خالد عبد الله فتحي","٢٨/١٢","جزاء تأخير","يوم"},
                new[]{"1003","سيد إبراهيم محمود","٢٧/١٢","إنذار","—"}
            }
        },
        ["إحصائيات المؤثرات"] = new ScreenDef {
            Name = "إحصائيات المؤثرات",
            Tools = new(){ "＋ تسجيل مؤثر", "⤓ تصدير Excel" },
            Columns = new(){ new("نوع الحركة",0,true), new("العدد",140) },
            Rows = new(){
                new[]{"1004","خالد عبد الله فتحي","٢٨/١٢","جزاء تأخير","يوم"},
                new[]{"1003","سيد إبراهيم محمود","٢٧/١٢","إنذار","—"}
            }
        },
        ["استعلام المؤثرات"] = new ScreenDef {
            Name = "استعلام المؤثرات",
            Tools = new(){ "＋ تسجيل مؤثر", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",90), new("اسم الموظف",0,true), new("التاريخ",110), new("الحركة",170), new("القيمة",120) },
            Rows = new(){
                new[]{"1004","خالد عبد الله فتحي","٢٨/١٢","جزاء تأخير","يوم"},
                new[]{"1003","سيد إبراهيم محمود","٢٧/١٢","إنذار","—"}
            }
        },
        ["تسجيل الانصراف والخروج"] = new ScreenDef {
            Name = "تسجيل الانصراف والخروج",
            Tools = new(){ "＋ تسجيل", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",90), new("اسم الموظف",0,true), new("التاريخ",110), new("الوقت",110), new("الحالة",130) },
            Rows = new(){
                new[]{"1002","أحمد علي حسن","٢٨/١٢","١٥:٢٠","داخل الآن"},
                new[]{"1005","مصطفى كمال رزق","٢٨/١٢","٢٣:٠٥","داخل الآن"}
            }
        },
        ["إذن خروج وعودة"] = new ScreenDef {
            Name = "إذن خروج وعودة",
            Tools = new(){ "＋ إذن خروج", "↩ تسجيل العودة", "⤓ تصدير Excel" },
            // مطابق hr.exits_list / EmployeeExit: كود, اسم, القسم, التاريخ, السبب, النوع, وقت الخروج, وقت العودة (RTL)
            Columns = new(){ new("كود",90), new("اسم الموظف",0,true), new("القسم",140), new("التاريخ",100), new("السبب",0,true), new("النوع",120), new("وقت الخروج",100), new("وقت العودة",100) },
            Rows = new()
        },
        ["أرصدة إجازات الموظفين"] = new ScreenDef {
            Name = "أرصدة إجازات الموظفين",
            Tools = new(){ "⤓ تصدير Excel" },
            // مطابق hr.year_balance_rows: فصل السنوية والعارضة (RTL: الكود يمين)
            Columns = new(){ new("كود",90), new("اسم الموظف",0,true), new("القسم",140), new("رصيد سنوي",100), new("مستخدم سنوي",100), new("باقي سنوي",100), new("رصيد عارضة",100), new("باقي عارضة",100) },
            Rows = new()
        },
        ["كشوف وبطاقات"] = new ScreenDef {
            Name = "كشوف وبطاقات",
            Tools = new(){ "⤓ تصدير Excel", "🖨 طباعة" },
            // بطاقات الموظفين الأساسية (RTL: الكود يمين)
            Columns = new(){ new("كود",90), new("اسم الموظف",0,true), new("القسم",150), new("المصنع",140), new("الوظيفة",160), new("الوردية",120) },
            Rows = new()
        },
        ["سجل التدقيق"] = new ScreenDef {
            Name = "سجل التدقيق",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("التاريخ/الوقت",150), new("المستخدم",130), new("الإجراء",0,true), new("الشاشة",170), new("المرجع",120) },
            Rows = new(){
                new[]{"٢٨/١٢ ٠٩:١٢","admin","إصدار فاتورة","المبيعات المحلية","10482"},
                new[]{"٢٨/١٢ ٠٨:٥٥","mona","قيد يومية","المالية","J-010"},
                new[]{"٢٨/١٢ ٠٨:٤٠","admin","توجيه إذن صرف","المخازن","T-304"}
            }
        },
        ["ضبط ماكينة الحضور والانصراف"] = new ScreenDef {
            Name = "ضبط ماكينة الحضور والانصراف",
            Tools = new(){ "＋ تسجيل", "⤓ تصدير Excel" },
            Columns = new(){ new("الكود",90), new("اسم الموظف",0,true), new("رقم الكارت",130), new("البصمة",120), new("الحالة",120) },
            Rows = new(){
                new[]{"1001","محمد عامر السيد","C-1001","مفعّلة","نشط"},
                new[]{"1002","أحمد علي حسن","C-1002","مفعّلة","نشط"}
            }
        },
        ["اعتماد خروج الشحنات"] = new ScreenDef {
            Name = "اعتماد خروج الشحنات (الفواتير الصادرة)",
            Tools = new(){ "✅ اعتماد خروج المحدد", "⤓ تصدير Excel" },
            Columns = new(){ new("رقم التصريح",120), new("التاريخ",100), new("العميل",0,true), new("عدد الأصناف",110), new("الإجمالي (ج.م)",140), new("القناة",100), new("الحالة",140) },
            Rows = new()
        },
        ["بيان منصرف مكتب أمن البوابة"] = new ScreenDef {
            Name = "بيان منصرف مكتب أمن البوابة",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("رقم الإذن",120), new("التاريخ",100), new("النوع",120), new("الصنف",0,true), new("الكمية",120), new("القيمة (ج.م)",130) },
            Rows = new(){
                new[]{"AD-204","٢٨/١٢","إضافة","طفلة حمراء","٤٠ طن","٣٤,٠٠٠"},
                new[]{"SR-311","٢٧/١٢","صرف","فلسبار صودي","١٢ طن","٣٨,٤٠٠"}
            }
        },
        ["سيارات التصدير بالدول (خروج)"] = new ScreenDef {
            Name = "سيارات التصدير بالدول (خروج) — ملخص بالدولة",
            Tools = new(){ "⤓ تصدير Excel", "🖨 طباعة" },
            // مطابق gate_office.export_cars_by_country: تجميع بالدولة (RTL)
            Columns = new(){ new("الدولة",0,true), new("عدد السيارات",140), new("خرجت",120), new("داخل المصنع",140) },
            Rows = new()
        },
        ["العيادة والخدمات الطبية"] = new ScreenDef {
            Name = "العيادة والخدمات الطبية",
            Tools = new(){ "＋ كشف جديد", "⤓ تصدير Excel" },
            // مطابق hr.clinic_list: كود, اسم, تاريخ, شكوى, تشخيص, علاج, أيام راحة (RTL: الكود يمين)
            Columns = new(){ new("كود",90), new("اسم الموظف",0,true), new("التاريخ",100), new("الشكوى",180), new("التشخيص",160), new("العلاج",180), new("أيام الراحة",100) },
            Rows = new()
        },
        ["عهد تكنولوجيا المعلومات"] = new ScreenDef {
            Name = "عهد تكنولوجيا المعلومات",
            Tools = new(){ "＋ تسليم عهدة", "↩ إرجاع العهدة المحددة", "⤓ تصدير Excel" },
            // مطابق hr.it_custody_list: كود, اسم, صنف, سيريال, كمية, تسليم, إرجاع, حالة, ملاحظة (RTL: الكود يمين)
            Columns = new(){ new("كود",90), new("اسم الموظف",0,true), new("الصنف",160), new("السيريال",130), new("الكمية",80), new("تاريخ التسليم",120), new("تاريخ الإرجاع",120), new("الحالة",100), new("ملاحظة",140) },
            Rows = new()
        },
        ["الرسائل والمحادثات"] = new ScreenDef {
            Name = "الرسائل والمحادثات",
            Tools = new(){ "＋ رسالة جديدة" },
            Columns = new(){ new("التاريخ/الوقت",150), new("من",140), new("إلى",140), new("الموضوع",0,true), new("الحالة",110) },
            Rows = new(){
                new[]{"٢٨/١٢ ٠٩:٠٠","admin","mona","مراجعة قيود الأمس","مقروءة"},
                new[]{"٢٨/١٢ ٠٨:٣٠","mona","admin","كشف تحصيل العملاء","جديدة"}
            }
        },
        ["الملف الشخصي"] = new ScreenDef {
            Name = "الملف الشخصي",
            Tools = new(){ "✎ تعديل", "🔒 تغيير كلمة المرور" },
            Columns = new(){ new("البند",0,true), new("القيمة",260) },
            Rows = new(){
                new[]{"الاسم","محمد حازم نوّار"},
                new[]{"المستخدم","admin"},
                new[]{"الدور","مدير النظام"},
                new[]{"آخر دخول","٢٨/١٢ ٠٧:٢٠"}
            }
        },
        ["الحقول الإضافية"] = new ScreenDef {
            Name = "الحقول الإضافية",
            Tools = new(){ "＋ حقل جديد" },
            Columns = new(){ new("الشاشة",160), new("اسم الحقل",0,true), new("النوع",130), new("إلزامي",110) },
            Rows = new(){
                new[]{"العملاء","الرقم الضريبي","نص","نعم"},
                new[]{"الأصناف","GS1 Barcode","نص","لا"}
            }
        },
        ["سجل الحركات"] = new ScreenDef {
            Name = "سجل الحركات",
            Tools = new(){ "⤓ تصدير Excel" },
            Columns = new(){ new("التاريخ/الوقت",150), new("المستخدم",130), new("الإجراء",0,true), new("الشاشة",170), new("المرجع",120) },
            Rows = new(){
                new[]{"٢٨/١٢ ٠٩:١٢","admin","إصدار فاتورة","المبيعات المحلية","10482"},
                new[]{"٢٨/١٢ ٠٨:٥٥","mona","قيد يومية","المالية","J-010"},
                new[]{"٢٨/١٢ ٠٨:٤٠","admin","توجيه إذن صرف","المخازن","T-304"}
            }
        },
        ["الإعدادات"] = new ScreenDef {
            Name = "الإعدادات",
            Tools = new(){ "💾 حفظ" },
            Columns = new(){ new("الإعداد",0,true), new("القيمة",260) },
            Rows = new(){
                new[]{"اسم المنشأة","سيراميكا فينيسيا"},
                new[]{"نسبة ض.ق.م","١٤٪"},
                new[]{"سعر صرف الدولار","٤٩.٥٠"},
                new[]{"قاعدة البيانات","SQLite محلي"}
            }
        },

    };
}
