using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VeneziaSales.Data;

namespace VeneziaSales.ViewModels;

public partial class NewInvoiceViewModel : ViewModelBase
{
    public bool IsPermit { get; }
    public bool IsCash { get; }
    public bool IsExport { get; }
    public string No { get; }
    public string Date { get; } = "٢٨/١٢";

    public string Title => IsPermit ? (IsExport ? "تصريح بيع تصدير جديد ($)" : IsCash ? "تصريح بيع نقدي جديد" : "تصريح بيع آجل جديد") : "فاتورة مبيعات محلي جديدة";
    public string NoLabel => IsPermit ? "رقم التصريح" : "رقم الفاتورة";

    public List<Customer> Customers { get; }
    public List<Item> Items { get; }

    [ObservableProperty] private Customer? _selectedCustomer;
    [ObservableProperty] private Item? _selectedItem;
    [ObservableProperty] private double _qty = 1;

    public ObservableCollection<InvoiceLine> Lines { get; } = new();

    [ObservableProperty] private double _grandTotal;
    [ObservableProperty] private string? _error;

    public NewInvoiceViewModel() : this(false) { }

    public NewInvoiceViewModel(bool isPermit, bool isCash = false, bool isExport = false)
    {
        IsPermit = isPermit; IsCash = isCash; IsExport = isExport;
        Customers = isExport ? Db.ExportCustomers() : Db.Customers();
        Items = isExport ? Db.ExportItems() : Db.Items();
        No = isPermit ? (isExport ? Db.NextExportPermitNo() : isCash ? Db.NextCashPermitNo() : Db.NextPermitNo()) : Db.NextInvoiceNo();
        SelectedItem = Items.FirstOrDefault();
    }

    [RelayCommand]
    private void AddLine()
    {
        if (SelectedItem is null || Qty <= 0) return;
        Lines.Add(new InvoiceLine(SelectedItem.Id, SelectedItem.Name, Qty, SelectedItem.Price));
        Recalc();
        Qty = 1;
    }

    [RelayCommand]
    private void RemoveLine(InvoiceLine? line)
    {
        if (line is not null) { Lines.Remove(line); Recalc(); }
    }

    private void Recalc() => GrandTotal = Lines.Sum(l => l.Total);

    /// <summary>Returns true if saved.</summary>
    public bool TrySave()
    {
        if (SelectedCustomer is null) { Error = "اختر العميل الأول."; return false; }
        if (Lines.Count == 0) { Error = "أضف صنف واحد على الأقل."; return false; }
        if (IsPermit) Db.AddPermit(No, Date, SelectedCustomer, Lines, IsCash, IsExport);
        else Db.AddInvoice(No, Date, SelectedCustomer, Lines, "مسودة");
        return true;
    }
}
