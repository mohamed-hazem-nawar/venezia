using Avalonia.Controls;
using Avalonia.Interactivity;
using VeneziaSales.ViewModels;

namespace VeneziaSales.Views;

public partial class CashWindow : Window
{
    public CashWindow() : this(null, "admin") { }

    public CashWindow(bool? presetIn, string user)
    {
        InitializeComponent();
        DataContext = new CashViewModel(presetIn, user);
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CashViewModel vm && vm.TrySave())
            Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}
