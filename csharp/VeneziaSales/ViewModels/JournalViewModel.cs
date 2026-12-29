using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using VeneziaSales.Data;

namespace VeneziaSales.ViewModels;

/// <summary>قيد يومية جديد (قيد مزدوج): البيان + حساب مدين + حساب دائن + المبلغ.</summary>
public partial class JournalViewModel : ObservableObject
{
    public string No { get; }
    public string Date { get; } = "٢٨/١٢";
    public List<string> Accounts { get; }

    [ObservableProperty] private string _description = "";
    [ObservableProperty] private string? _debitAcct;
    [ObservableProperty] private string? _creditAcct;
    [ObservableProperty] private double _amount;
    [ObservableProperty] private string? _error;

    public JournalViewModel()
    {
        No = Db.NextJournalNo();
        Accounts = Db.AccountNames();
    }

    public bool TrySave()
    {
        if (string.IsNullOrWhiteSpace(Description)) { Error = "اكتب بيان القيد."; return false; }
        if (string.IsNullOrWhiteSpace(DebitAcct)) { Error = "اختر الحساب المدين (من ح/)."; return false; }
        if (string.IsNullOrWhiteSpace(CreditAcct)) { Error = "اختر الحساب الدائن (إلى ح/)."; return false; }
        if (DebitAcct == CreditAcct) { Error = "الحساب المدين لازم يختلف عن الدائن."; return false; }
        if (Amount <= 0) { Error = "اكتب المبلغ."; return false; }
        Db.AddJournal(No, Date, Description.Trim(), DebitAcct!, CreditAcct!, Amount);
        return true;
    }
}
