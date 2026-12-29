using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using VeneziaSales.Data;

namespace VeneziaSales.ViewModels;

/// <summary>خيار فاتورة أصلية في قائمة المرتجع.</summary>
public class InvoiceOpt
{
    public string No { get; set; } = "";
    public string Customer { get; set; } = "";
    public double Total { get; set; }
    public string Display => $"فاتورة {No} — {Customer} ({Total:N0} ج.م)";
}

public partial class ReturnViewModel : ViewModelBase
{
    public string No { get; }
    public string Date { get; } = "٢٨/١٢";

    public List<InvoiceOpt> Invoices { get; }

    [ObservableProperty] private InvoiceOpt? _selectedInvoice;
    [ObservableProperty] private double _value;
    [ObservableProperty] private string _reason = "";
    [ObservableProperty] private string? _error;

    public ReturnViewModel()
    {
        No = Db.NextReturnNo();
        Invoices = Db.InvoiceOptions()
            .Select(o => new InvoiceOpt { No = o.No, Customer = o.Customer, Total = o.Total })
            .ToList();
        SelectedInvoice = Invoices.FirstOrDefault();
    }

    public bool TrySave()
    {
        if (SelectedInvoice is null) { Error = "اختر الفاتورة الأصلية الأول."; return false; }
        if (Value <= 0) { Error = "اكتب قيمة المرتجع."; return false; }
        if (string.IsNullOrWhiteSpace(Reason)) { Error = "اكتب سبب المرتجع."; return false; }
        Db.AddReturn(No, Date, SelectedInvoice.Customer, SelectedInvoice.No, Value, Reason.Trim());
        return true;
    }
}
