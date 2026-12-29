using CommunityToolkit.Mvvm.ComponentModel;
using VeneziaSales.Data;

namespace VeneziaSales.ViewModels;

/// <summary>سند قبض/صرف للخزينة. ممكن يتفتح بنوع ثابت (وارد/صادر) أو باختيار.</summary>
public partial class CashViewModel : ObservableObject
{
    private readonly string _user;

    public bool KindLocked { get; }
    public string Date { get; } = "٢٨/١٢";

    [ObservableProperty] private bool _isIn = true;     // وارد = true، صادر = false
    [ObservableProperty] private string _party = "";
    [ObservableProperty] private string _note = "";
    [ObservableProperty] private double _amount;
    [ObservableProperty] private string? _error;

    public CashViewModel() : this(null, "admin") { }

    public CashViewModel(bool? presetIn, string user)
    {
        _user = user;
        if (presetIn.HasValue) { _isIn = presetIn.Value; KindLocked = true; }
    }

    partial void OnIsInChanged(bool value) => OnPropertyChanged(nameof(Title));
    public string Title => IsIn ? "سند قبض (وارد صندوق)" : "سند صرف (صادر صندوق)";

    public bool TrySave()
    {
        if (string.IsNullOrWhiteSpace(Party)) { Error = "اكتب الجهة (العميل/المورد/البيان)."; return false; }
        if (Amount <= 0) { Error = "اكتب المبلغ."; return false; }
        Db.AddCash(Date, IsIn ? Db.CashIn : Db.CashOut, Party.Trim(),
                   string.IsNullOrWhiteSpace(Note) ? (IsIn ? "تحصيل" : "صرف") : Note.Trim(),
                   Amount, _user);
        return true;
    }
}
