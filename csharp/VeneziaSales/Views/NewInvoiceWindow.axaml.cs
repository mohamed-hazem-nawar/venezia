using Avalonia.Controls;
using Avalonia.Interactivity;
using VeneziaSales.ViewModels;

namespace VeneziaSales.Views;

public partial class NewInvoiceWindow : Window
{
    public NewInvoiceWindow() : this(false) { }

    public NewInvoiceWindow(bool isPermit, bool isCash = false, bool isExport = false)
    {
        InitializeComponent();
        DataContext = new NewInvoiceViewModel(isPermit, isCash, isExport);
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is NewInvoiceViewModel vm && vm.TrySave())
            Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}
