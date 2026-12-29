using System.ComponentModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Platform.Storage;
using VeneziaSales.ViewModels;

namespace VeneziaSales.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;
        _vm.PropertyChanged += OnVmChanged;
        _vm.ToolInvoked += OnTool;

        var grid = this.FindControl<DataGrid>("ScreenGrid");
        if (grid is not null) grid.DoubleTapped += OnRowDoubleTapped;

        // اختصار F2 = ينقل المؤشر لخانة البحث (أصلي بالسي شارب)
        KeyDown += OnKeyDown;
    }

    private void OnKeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        // F2 = يفتح قائمة التصفية بمربعات الاختيار (زي AutoFilter)
        if (e.Key == Avalonia.Input.Key.F2 && _vm.ScreenDef is not null)
        {
            _vm.OpenFilterCommand.Execute(null);
            e.Handled = true;
        }
    }

    // Enter داخل بحث القائمة = يطبّق التصفية
    private void FilterSearch_KeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (e.Key == Avalonia.Input.Key.Enter)
        {
            _vm.ApplyChecklistFilterCommand.Execute(null);
            e.Handled = true;
        }
    }

    private async void Db_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var dlg = new ConnectionWindow();
        if (await dlg.ShowDialog<bool>(this))
        {
            _vm.RefreshDbStatus(ready: true);
            if (_vm.LoggedIn) _vm.ReloadScreen();
        }
    }

    /// <summary>رسالة بسيطة متوافقة مع هوية البرنامج (RTL).</summary>
    private async System.Threading.Tasks.Task Msg(string text)
    {
        var ok = new Button
        {
            Content = "تمام",
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
        };
        ok.Classes.Add("primary");

        var panel = new StackPanel { Margin = new Avalonia.Thickness(24), Spacing = 18 };
        panel.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 14,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Foreground = (Avalonia.Media.IBrush?)Avalonia.Application.Current?.FindResource("Ink"),
        });
        panel.Children.Add(ok);

        var win = new Window
        {
            Title = "سيراميكا فينيسيا",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            FlowDirection = Avalonia.Media.FlowDirection.RightToLeft,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (Avalonia.Media.IBrush?)Avalonia.Application.Current?.FindResource("Bg"),
            FontFamily = (Avalonia.Media.FontFamily?)Avalonia.Application.Current?.FindResource("FontBody"),
            Content = panel,
        };
        ok.Click += (_, _) => win.Close();
        await win.ShowDialog(this);
    }

    private async void OnRowDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (sender is DataGrid g && g.SelectedItem is ViewModels.RowVM row && row.Cells.Length > 0)
        {
            if (_vm.CurrentScreen == "فواتير المبيعات المحلية")
                await new InvoiceDetailWindow(row.Cells[0]).ShowDialog(this);
        }
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ScreenDef))
            BuildColumns(_vm.ScreenDef);
    }

    // خريطة شاشات أدلة المواد → فئتها
    private static string? MaterialCategoryOf(string? screen) => screen switch
    {
        "دليل وتسعير الخامات" => VeneziaSales.Data.Db.MatRaw,
        "دليل وأرصدة أصناف الكرتون" => VeneziaSales.Data.Db.MatCarton,
        "دليل وتقييم أصناف الزيوت" => VeneziaSales.Data.Db.MatOil,
        _ => null
    };
    // خريطة شاشات تسعير الأذونات → فئتها
    private static string? PricingCategoryOf(string? screen) => screen switch
    {
        "تسعير أذونات الخامات" => VeneziaSales.Data.Db.MatRaw,
        "تسعير أذونات إضافة الكرتون" => VeneziaSales.Data.Db.MatCarton,
        "تسعير أذونات الزيوت" => VeneziaSales.Data.Db.MatOil,
        "تسعير أذونات الإضافة (قطع غيار)" => VeneziaSales.Data.Db.MatSpare,
        "تسعير إضافة الأدوات والمطبوعات" => VeneziaSales.Data.Db.MatTools,
        _ => null
    };

    private async void OnTool(string label)
    {
        var screen = _vm.CurrentScreen;

        // تصدير Excel — يعمل على أي شاشة فيها جدول (نخصّصه بكلمة Excel عشان ما يتعارضش مع أزرار «تصدير» دورة التصدير)
        if (label.Contains("Excel"))
        {
            await ExportExcel();
            return;
        }

        // فاتورة مبيعات جديدة
        if (screen == "فواتير المبيعات المحلية" && label.Contains("فاتورة"))
        {
            var dlg = new NewInvoiceWindow();
            if (await dlg.ShowDialog<bool>(this)) _vm.ReloadScreen();
        }
        // مرتجع مبيعات جديد
        else if (screen == "المرتجعات" && label.Contains("مرتجع"))
        {
            var dlg = new ReturnWindow();
            if (await dlg.ShowDialog<bool>(this)) _vm.ReloadScreen();
        }
        // تصريح نقدي جديد
        else if ((screen == "تصاريح مبيعات نقدي" || screen == "إنشاء تصريح نقدي") && label.Contains("تصريح"))
        {
            var dlg = new NewInvoiceWindow(isPermit: true, isCash: true);
            if (await dlg.ShowDialog<bool>(this)) _vm.ReloadScreen();
        }
        // توجيه نقدي (من جديد مباشرة → تحت التسليم)
        else if (screen == "توجيه إذن الصرف للمخزن (نقدي)" && label.Contains("توجيه"))
        {
            var nos = _vm.SelectedRowKeys();
            if (nos.Count == 0) { await Msg("اختار تصريح نقدي واحد على الأقل بعلامة ☑."); return; }
            int n = VeneziaSales.Data.Db.RouteCashPermits(nos);
            _vm.ReloadScreen();
            await Msg(n > 0 ? $"تم توجيه {n} إذن صرف نقدي للمخزن 📦" : "المحدد لازم يكون «جديد».");
        }
        // إصدار فاتورة نقدي (مع تحصيل خزينة فوري)
        else if (screen == "إصدار إذن التسليم والفاتورة نقدي" && label.Contains("إصدار"))
        {
            var nos = _vm.SelectedRowKeys();
            if (nos.Count == 0) { await Msg("اختار إذن نقدي واحد على الأقل بعلامة ☑."); return; }
            var done = new System.Collections.Generic.List<string>();
            foreach (var no in nos)
            {
                var inv = VeneziaSales.Data.Db.IssueInvoiceFromPermit(no, "٢٨/١٢");
                if (inv != null) done.Add($"{no} ← فاتورة {inv}");
            }
            _vm.ReloadScreen();
            await Msg(done.Count > 0
                ? "تم إصدار الفواتير النقدية (مع تحصيل الخزينة):\n" + string.Join("\n", done)
                : "لازم الإذن يكون «تحت التسليم» الأول.");
        }
        // ===== التصدير =====
        // تصريح تصدير جديد (وكيل خارجي + أصناف بالدولار)
        else if ((screen == "تصاريح مبيعات التصدير" || screen == "إنشاء تصريح تصدير") && label.Contains("تصريح"))
        {
            var dlg = new NewInvoiceWindow(isPermit: true, isExport: true);
            if (await dlg.ShowDialog<bool>(this)) _vm.ReloadScreen();
        }
        // توجيه إذن صرف تصدير للمخزن (CPS): جديد → تحت التسليم
        else if (screen == "إذون مخزن التصدير (CPS)" && label.Contains("توجيه"))
        {
            var nos = _vm.SelectedRowKeys();
            if (nos.Count == 0) { await Msg("اختار تصريح تصدير واحد على الأقل بعلامة ☑."); return; }
            int n = VeneziaSales.Data.Db.RouteExportPermits(nos);
            _vm.ReloadScreen();
            await Msg(n > 0 ? $"تم توجيه {n} إذن صرف تصدير للمخزن 📦 (CPS)." : "المحدد لازم يكون «جديد».");
        }
        // إصدار فاتورة تصدير (تتحرر بالجنيه بسعر الصرف المعتمد)
        else if (screen == "مراجعة وفوترة التصدير" && label.Contains("إصدار"))
        {
            var nos = _vm.SelectedRowKeys();
            if (nos.Count == 0) { await Msg("اختار إذن تصدير واحد على الأقل بعلامة ☑."); return; }
            var done = new System.Collections.Generic.List<string>();
            foreach (var no in nos)
            {
                var inv = VeneziaSales.Data.Db.IssueInvoiceFromPermit(no, "٢٨/١٢");
                if (inv != null) done.Add($"{no} ← فاتورة {inv}");
            }
            _vm.ReloadScreen();
            await Msg(done.Count > 0
                ? $"تم إصدار فواتير التصدير (محوّلة للجنيه بسعر {VeneziaSales.Data.Db.UsdRate:N2}):\n" + string.Join("\n", done)
                : "لازم الإذن يكون «تحت التسليم» الأول.");
        }
        // إضافة وكيل تصدير
        else if (screen == "الوكلاء تصدير (العملاء)" && label.Contains("وكيل"))
        {
            var w = new RecordFormWindow("إضافة وكيل تصدير", new[] { "كود الوكيل", "اسم الوكيل", "الدولة", "الهاتف" });
            if (await w.ShowDialog<bool>(this))
            {
                var v = w.Values();
                VeneziaSales.Data.Db.AddExportAgent(v[0], v[1], v[2], v[3]);
                _vm.ReloadScreen();
            }
        }
        // ===== التكاليف: مخازن المواد =====
        // إضافة صنف مادة لفئة
        else if (MaterialCategoryOf(screen) is string addCat && label.Contains("إضافة صنف"))
        {
            var w = new RecordFormWindow($"إضافة صنف ({addCat})", new[] { "كود الصنف", "اسم الصنف", "الوحدة", "الرصيد الافتتاحي", "سعر التقييم (ج.م)" });
            if (await w.ShowDialog<bool>(this))
            {
                var v = w.Values();
                double.TryParse(v[3], out var bal); double.TryParse(v[4], out var avg);
                VeneziaSales.Data.Db.AddMaterial(v[0], v[1], addCat, string.IsNullOrWhiteSpace(v[2]) ? "وحدة" : v[2], bal, avg);
                _vm.ReloadScreen();
            }
        }
        // تسعير إذن إضافة (يسجّل حركة إضافة ويحدّث المتوسط المرجّح)
        // جسر التسعير: اختار إذن وارد غير مسعّر (علّم عليه) واكتب سعر الوحدة → المتوسط المرجح يتحدّث (زي البايثون price_receipt)
        else if (PricingCategoryOf(screen) is not null && label.Contains("تسعير"))
        {
            var nos = _vm.SelectedRowKeys();
            if (nos.Count == 0) { await Msg("علّم على إذن وارد غير مسعّر من القائمة الأول ☑."); return; }
            var w = new RecordFormWindow($"تسعير الإذن {nos[0]}", new[] { "سعر الوحدة (ج.م)" });
            if (await w.ShowDialog<bool>(this))
            {
                double.TryParse(w.Values()[0], out var up);
                if (up > 0)
                {
                    try
                    {
                        int n = VeneziaSales.Data.Db.PriceReceipt(nos[0], up);
                        _vm.ReloadScreen();
                        await Msg(n > 0 ? $"تم تسعير الإذن {nos[0]} بـ{up:N2} ج.م — المتوسط المرجح اتحدّث تلقائيًا ✅" : "الإذن ده متسعّر بالفعل.");
                    }
                    catch (System.Exception ex) { await Msg(ex.Message); }
                }
            }
        }
        // تشغيل الإهلاك السنوي (قسط ثابت) + ترحيل قيد مجمع
        else if (screen == "الأصول الثابتة والإهلاك" && label.Contains("الإهلاك"))
        {
            double exp = VeneziaSales.Data.Db.RunDepreciation("٢٨/١٢");
            _vm.ReloadScreen();
            await Msg(exp > 0
                ? $"تم تشغيل إهلاك السنة: إجمالي مصروف الإهلاك {exp:N0} ج.م\nوترحيل قيد: من ح/ مصروف الإهلاك إلى ح/ مجمع إهلاك الأصول."
                : "كل الأصول مهلكة بالكامل — لا يوجد إهلاك إضافي.");
        }
        // إضافة أصل ثابت
        else if (screen == "الأصول الثابتة والإهلاك" && label.Contains("أصل"))
        {
            var w = new RecordFormWindow("إضافة أصل ثابت", new[] { "الكود", "اسم الأصل", "تاريخ الشراء", "التكلفة (ج.م)", "العمر الإنتاجي (سنة)" });
            if (await w.ShowDialog<bool>(this))
            {
                var v = w.Values();
                double.TryParse(v[3], out var cost); int.TryParse(v[4], out var life);
                if (cost > 0 && life > 0)
                {
                    VeneziaSales.Data.Db.AddFixedAsset(v[0], v[1], v[2], cost, life);
                    _vm.ReloadScreen();
                }
            }
        }
        // كشف عيادة جديد (مطابق hr.save_clinic: شكوى، تشخيص، علاج، أيام راحة)
        else if (screen == "العيادة والخدمات الطبية" && label.Contains("كشف"))
        {
            var w = new RecordFormWindow("كشف عيادة جديد", new[] { "كود الموظف", "اسم الموظف", "الشكوى", "التشخيص", "العلاج", "أيام الراحة" });
            if (await w.ShowDialog<bool>(this))
            {
                var v = w.Values();
                int rest = int.TryParse(v[5], out var rd) ? rd : 0;
                VeneziaSales.Data.Db.AddClinicVisit(v[0], v[1], "٢٨/١٢", v[2], v[3], v[4], rest);
                _vm.ReloadScreen();
            }
        }
        // تسليم عهدة IT (مطابق hr.save_custody: صنف، سيريال، كمية، ملاحظة)
        else if (screen == "عهد تكنولوجيا المعلومات" && label.Contains("تسليم"))
        {
            var w = new RecordFormWindow("تسليم عهدة IT", new[] { "كود الموظف", "اسم الموظف", "الصنف", "السيريال", "الكمية", "ملاحظة" });
            if (await w.ShowDialog<bool>(this))
            {
                var v = w.Values();
                int qty = int.TryParse(v[4], out var q) ? q : 1;
                VeneziaSales.Data.Db.AddItCustody(v[0], v[1], v[2], v[3], qty, "٢٠٢٦", v[5]);
                _vm.ReloadScreen();
            }
        }
        // إذن خروج وعودة جديد (مطابق EmployeeExit: سبب، نوع، وقت خروج)
        else if (screen == "إذن خروج وعودة" && label.Contains("خروج"))
        {
            var w = new RecordFormWindow("إذن خروج وعودة", new[] { "كود الموظف", "اسم الموظف", "القسم", "السبب", "النوع (مهمة عمل/إذن شخصي/مرضي)", "وقت الخروج" });
            if (await w.ShowDialog<bool>(this))
            {
                var v = w.Values();
                VeneziaSales.Data.Db.AddEmployeeExit(v[0], v[1], v[2], "٢٨/١٢", v[3], v[4], v[5]);
                _vm.ReloadScreen();
            }
        }
        // تسجيل العودة (مطابق hr.mark_return)
        else if (screen == "إذن خروج وعودة" && label.Contains("العودة"))
        {
            var codes = _vm.SelectedRowKeys();
            if (codes.Count == 0) { await Msg("علّم على الإذن اللي رجع صاحبه ☑."); return; }
            int n = VeneziaSales.Data.Db.MarkReturn(codes, "١٤:٣٠");
            _vm.ReloadScreen();
            await Msg(n > 0 ? $"تم تسجيل عودة {n} موظف ↩." : "المحدد سُجّلت عودته بالفعل.");
        }
        // مراسلة بريدية جديدة (مطابق PostalLetter: إلى، محافظة، رقم محافظة، عنوان، هاتف)
        else if (screen == "مراسلات الموظفين (QR)" && label.Contains("مراسلة"))
        {
            var w = new RecordFormWindow("مراسلة بريدية جديدة", new[] { "إلى (الاسم)", "المحافظة", "رقم المحافظة", "العنوان", "الهاتف" });
            if (await w.ShowDialog<bool>(this))
            {
                var v = w.Values();
                VeneziaSales.Data.Db.AddPostalLetter(v[0], v[1], v[2], v[3], v[4]);
                _vm.ReloadScreen();
            }
        }
        // إصدار إنذار/جزاء (مطابق hr.warnings_list: نوع، سبب، جزاء مخزّنين فعلاً — بدون تخمين)
        else if (screen == "سجل الإنذارات والجزاءات" && label.Contains("إنذار"))
        {
            var w = new RecordFormWindow("إصدار إنذار / جزاء", new[] { "كود الموظف", "اسم الموظف", "النوع (إنذار أول/ثانٍ/جزاء)", "السبب", "الجزاء" });
            if (await w.ShowDialog<bool>(this))
            {
                var v = w.Values();
                VeneziaSales.Data.Db.AddHrAction(v[0], v[1], "٢٨/١٢", string.IsNullOrWhiteSpace(v[2]) ? "إنذار أول" : v[2], v[3], v[4], "admin");
                _vm.ReloadScreen();
            }
        }
        // إرجاع عهدة IT (مطابق hr.return_custody)
        else if (screen == "عهد تكنولوجيا المعلومات" && label.Contains("إرجاع"))
        {
            var codes = _vm.SelectedRowKeys();
            if (codes.Count == 0) { await Msg("علّم على العهدة المراد إرجاعها ☑."); return; }
            int n = VeneziaSales.Data.Db.ReturnCustody(codes, "٢٨/١٢");
            _vm.ReloadScreen();
            await Msg(n > 0 ? $"تم إرجاع {n} عهدة ↩ — الحالة «مرتجعة»." : "العهدة المحددة مرتجعة بالفعل.");
        }
        // تصريح بيع آجل جديد
        else if ((screen == "تصاريح مبيعات آجل" || screen == "إنشاء تصريح آجل") && label.Contains("تصريح"))
        {
            var dlg = new NewInvoiceWindow(isPermit: true);
            if (await dlg.ShowDialog<bool>(this)) _vm.ReloadScreen();
        }
        // تقديم التصاريح للاعتماد (مسودة → بانتظار الاعتماد)
        else if (screen == "إنشاء تصريح آجل" && label.Contains("تقديم"))
        {
            var nos = _vm.SelectedRowKeys();
            if (nos.Count == 0) { await Msg("علّم على تصريح مسودة واحد على الأقل ☑."); return; }
            int n = VeneziaSales.Data.Db.SubmitPermits(nos);
            _vm.ReloadScreen();
            await Msg(n > 0 ? $"تم تقديم {n} تصريح للاعتماد 📤 — بقوا «بانتظار الاعتماد»." : "المحدد لازم يكون «مسودة».");
        }
        // اعتماد التصاريح المحددة
        else if (screen == "اعتماد تصاريح البيع المحلي" && label.Contains("اعتماد"))
        {
            var nos = _vm.SelectedRowKeys();
            if (nos.Count == 0) { await Msg("اختار تصريح واحد على الأقل بعلامة ☑ الأول."); return; }
            // فحص حد الائتمان (زي البايثون over_credit) — نحذّر قبل الاعتماد
            var over = VeneziaSales.Data.Db.OverCredit(nos);
            if (over.Count > 0)
            {
                string det = string.Join("\n", over.Select(o => $"• {o.no} — {o.customer}: الحد {o.limit:N0} والرصيد هيبقى {o.after:N0}"));
                await Msg($"⚠️ التصاريح دي بتعدّي حد ائتمان العميل ومش هتتعتمد (محتاجة صلاحية خاصة):\n{det}\n\nباقي التصاريح هتتعتمد عادي.");
            }
            int n = VeneziaSales.Data.Db.ApprovePermits(nos);
            _vm.ReloadScreen();
            if (n > 0) await Msg($"تم اعتماد {n} تصريح ✅");
            else if (over.Count == 0) await Msg("التصاريح المحددة مش في حالة «بانتظار الاعتماد».");
        }
        // توجيه إذن الصرف للمخزن (معتمد → تحت التسليم)
        else if (screen == "توجيه إذن الصرف للمخزن" && label.Contains("توجيه"))
        {
            var nos = _vm.SelectedRowKeys();
            if (nos.Count == 0) { await Msg("اختار تصريح معتمد واحد على الأقل بعلامة ☑ الأول."); return; }
            int n = VeneziaSales.Data.Db.RoutePermits(nos);
            _vm.ReloadScreen();
            await Msg(n > 0 ? $"تم توجيه {n} إذن صرف للمخزن 📦 — بقوا تحت التسليم." : "المحدد لازم يكون «معتمد» عشان يتوجّه للمخزن.");
        }
        // تعديل سعر صنف
        else if (screen == "تعديل أسعار الأصناف" && label.Contains("تعديل"))
        {
            var nos = _vm.SelectedRowKeys();
            if (nos.Count != 1) { await Msg("اختار صنف واحد بس بعلامة ☑ لتعديل سعره."); return; }
            var w = new RecordFormWindow($"تعديل سعر الصنف {nos[0]}", new[] { "سعر البيع الجديد (ج.م)" });
            if (await w.ShowDialog<bool>(this))
            {
                double.TryParse(w.Values()[0], out var price);
                if (price > 0) { VeneziaSales.Data.Db.UpdateItemPrice(nos[0], price); _vm.ReloadScreen(); }
            }
        }
        // إصدار فاتورة من أذون التسليم (تحت التسليم)
        else if (screen == "إصدار إذن التسليم والفاتورة" && label.Contains("إصدار"))
        {
            var nos = _vm.SelectedRowKeys();
            if (nos.Count == 0) { await Msg("اختار إذن تسليم واحد على الأقل بعلامة ☑ الأول."); return; }
            var done = new System.Collections.Generic.List<string>();
            foreach (var no in nos)
            {
                var inv = VeneziaSales.Data.Db.IssueInvoiceFromPermit(no, "٢٨/١٢");
                if (inv != null) done.Add($"{no} ← فاتورة {inv}");
            }
            _vm.ReloadScreen();
            await Msg(done.Count > 0
                ? "تم إصدار الفواتير:\n" + string.Join("\n", done)
                : "لازم الإذن يكون «معتمد للفوترة» (عدّى المراجعة) الأول عشان تطلع منه فاتورة.");
        }
        // اعتماد خروج الأمن (تحت التسليم → خرجت) — كل القنوات
        else if (screen == "اعتماد خروج الشحنات" && label.Contains("خروج"))
        {
            var nos = _vm.SelectedRowKeys();
            if (nos.Count == 0) { await Msg("علّم على إذن تسليم واحد على الأقل ☑."); return; }
            int n = VeneziaSales.Data.Db.GatePermits(nos);
            _vm.ReloadScreen();
            await Msg(n > 0 ? $"تم اعتماد خروج {n} شحنة من البوابة 🚚 — بقوا «خرجت»." : "المحدد لازم يكون «تحت التسليم».");
        }
        // مراجعة المالية (خرجت → معتمد للفوترة)
        else if (screen == "مراجعة إذون تسليم المبيعات آجل" && (label.Contains("مراجعة") || label.Contains("اعتماد")))
        {
            var nos = _vm.SelectedRowKeys();
            if (nos.Count == 0) { await Msg("علّم على إذن خرج من الأمن ☑."); return; }
            int n = VeneziaSales.Data.Db.ReviewPermits(nos);
            _vm.ReloadScreen();
            await Msg(n > 0 ? $"تم اعتماد مراجعة {n} إذن ✅ — بقوا «معتمد للفوترة» وجاهزين للفاتورة." : "المحدد لازم يكون «خرجت» (عدّى الأمن).");
        }
        // إضافة عميل
        else if (screen == "الوكلاء محلي (العملاء)" && label.Contains("عميل"))
        {
            var w = new RecordFormWindow("إضافة عميل جديد", new[] { "كود العميل", "اسم العميل", "الهاتف", "المحافظة" });
            if (await w.ShowDialog<bool>(this))
            {
                var v = w.Values();
                VeneziaSales.Data.Db.AddCustomer(v[0], v[1], v[2], v[3]);
                _vm.ReloadScreen();
            }
        }
        // وارد الصندوق — سند قبض
        else if (screen == "وارد الصندوق" && (label.Contains("قبض") || label.Contains("وارد")))
        {
            var dlg = new CashWindow(presetIn: true, _vm.CurrentUser);
            if (await dlg.ShowDialog<bool>(this)) _vm.ReloadScreen();
        }
        // صادر الصندوق — سند صرف
        else if (screen == "صادر الصندوق" && (label.Contains("صرف") || label.Contains("صادر")))
        {
            var dlg = new CashWindow(presetIn: false, _vm.CurrentUser);
            if (await dlg.ShowDialog<bool>(this)) _vm.ReloadScreen();
        }
        // يومية الخزينة — حركة جديدة (باختيار وارد/صادر)
        else if (screen == "يومية حركة الخزينة" && label.Contains("حركة"))
        {
            var dlg = new CashWindow(presetIn: null, _vm.CurrentUser);
            if (await dlg.ShowDialog<bool>(this)) _vm.ReloadScreen();
        }
        // إضافة موظف
        else if (screen == "دليل شؤون الموظفين" && label.Contains("موظف"))
        {
            var w = new RecordFormWindow("إضافة موظف جديد",
                new[] { "الكود", "اسم الموظف", "القسم", "المصنع", "الوظيفة", "الوردية" });
            if (await w.ShowDialog<bool>(this))
            {
                var v = w.Values();
                VeneziaSales.Data.Db.AddEmployee(v[0], v[1], v[2], v[3], v[4], v[5]);
                _vm.ReloadScreen();
            }
        }
        // تسعير صنف (حاسبة تكلفة المتر)
        else if (screen == "حاسبة تكلفة المتر المربع" && label.Contains("تسعير"))
        {
            var w = new RecordFormWindow("بطاقة تكلفة متر جديدة (أحبار + تعبئة BOM)",
                new[] { "كود التصميم", "اسم التصميم", "المقاس (زي ٦٠×٦٠)", "تكلفة الأحبار /م²" });
            if (await w.ShowDialog<bool>(this))
            {
                var v = w.Values();
                double.TryParse(v[3], out var ink);
                VeneziaSales.Data.Db.AddCost(v[0], v[1], v[2], ink);
                _vm.ReloadScreen();
            }
        }
        // أمر شراء جديد (أي شاشة مشتريات)
        else if (screen != null && screen.StartsWith("مشتريات") && label.Contains("شراء"))
        {
            var cat = screen switch
            {
                "مشتريات المواد الخام" => VeneziaSales.Data.Db.PurRaw,
                "مشتريات قطع الغيار" => VeneziaSales.Data.Db.PurSpare,
                "مشتريات الزيوت والمحروقات" => VeneziaSales.Data.Db.PurOil,
                "مشتريات التعبئة والتغليف" => VeneziaSales.Data.Db.PurPack,
                "مشتريات الصيانة والإصلاح" => VeneziaSales.Data.Db.PurMaint,
                "مشتريات الكتابة والطباعة" => VeneziaSales.Data.Db.PurStat,
                _ => VeneziaSales.Data.Db.PurRaw
            };
            var w = new RecordFormWindow($"أمر شراء — {cat}", new[] { "المورد", "البيان", "المبلغ (ج.م)" });
            if (await w.ShowDialog<bool>(this))
            {
                var v = w.Values();
                double.TryParse(v[2], out var amt);
                VeneziaSales.Data.Db.AddPurchase(VeneziaSales.Data.Db.NextPurchaseNo(), "٢٨/١٢", v[0], cat, v[1], amt);
                _vm.ReloadScreen();
            }
        }
        // حركة مخزون (إضافة/صرف)
        else if (screen == "المخازن (كل المخازن)" && label.Contains("حركة"))
        {
            var w = new RecordFormWindow("حركة مخزون",
                new[] { "الصنف", "النوع (إضافة/صرف)", "الكمية" });
            if (await w.ShowDialog<bool>(this))
            {
                var v = w.Values();
                double.TryParse(v[2], out var qty);
                if (qty > 0 && !string.IsNullOrWhiteSpace(v[0]))
                {
                    bool isOut = v[1].Contains("صرف");
                    VeneziaSales.Data.Db.AdjustStock(v[0].Trim(), isOut ? -qty : qty);
                    _vm.ReloadScreen();
                }
            }
        }
        // قيد يومية جديد
        else if (screen == "قيود اليومية" && label.Contains("قيد"))
        {
            var dlg = new JournalWindow();
            if (await dlg.ShowDialog<bool>(this)) _vm.ReloadScreen();
        }
        // إضافة حساب (شجرة التوجيه الحسابي)
        else if (screen == "شجرة التوجيه الحسابي" && label.Contains("حساب"))
        {
            var w = new RecordFormWindow("إضافة حساب جديد",
                new[] { "كود الحساب", "اسم الحساب", "النوع (أصول/خصوم/حقوق ملكية/إيرادات/مصروفات)" });
            if (await w.ShowDialog<bool>(this))
            {
                var v = w.Values();
                VeneziaSales.Data.Db.AddAccount(v[0], v[1], string.IsNullOrWhiteSpace(v[2]) ? "أصول" : v[2].Trim());
                _vm.ReloadScreen();
            }
        }
        // إضافة مورد
        else if (screen == "دليل وحسابات الموردين" && label.Contains("مورد"))
        {
            var w = new RecordFormWindow("إضافة مورد جديد", new[] { "كود المورد", "اسم المورد", "الهاتف", "التخصص" });
            if (await w.ShowDialog<bool>(this))
            {
                var v = w.Values();
                VeneziaSales.Data.Db.AddSupplier(v[0], v[1], v[2], v[3]);
                _vm.ReloadScreen();
            }
        }
        // إضافة صنف
        else if (screen == "دليل أصناف المبيعات" && label.Contains("صنف"))
        {
            var w = new RecordFormWindow("إضافة صنف جديد", new[] { "كود الصنف", "اسم الصنف", "الوحدة", "سعر البيع" });
            if (await w.ShowDialog<bool>(this))
            {
                var v = w.Values();
                double.TryParse(v[3], out var price);
                VeneziaSales.Data.Db.AddItem(v[0], v[1], v[2], price);
                _vm.ReloadScreen();
            }
        }
    }

    private async System.Threading.Tasks.Task ExportExcel()
    {
        var def = _vm.ScreenDef;
        if (def is null) return;

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "تصدير Excel",
            SuggestedFileName = $"{def.Name}.xlsx",
            DefaultExtension = "xlsx",
            FileTypeChoices = new[] { new FilePickerFileType("Excel") { Patterns = new[] { "*.xlsx" } } }
        });
        if (file is null) return;

        var rows = _vm.FilteredRows.Select(r => r.Cells);
        VeneziaSales.Services.Excel.Export(file.Path.LocalPath, def.Name, def.Columns, rows);
    }

    private void BuildColumns(ScreenDef? def)
    {
        var grid = this.FindControl<DataGrid>("ScreenGrid");
        if (grid is null) return;

        grid.Columns.Clear();
        if (def is null) return;

        // checkbox selection column
        grid.Columns.Add(new DataGridCheckBoxColumn
        {
            Header = "",
            Binding = new Binding("IsSelected"),
            Width = new DataGridLength(42),
        });

        for (int i = 0; i < def.Columns.Count; i++)
        {
            var c = def.Columns[i];
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = c.Header,
                Binding = new Binding($"Cells[{i}]"),
                IsReadOnly = true,
                Width = c.Star
                    ? new DataGridLength(1, DataGridLengthUnitType.Star)
                    : new DataGridLength(c.Width),
            });
        }
    }
}
