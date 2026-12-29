using Avalonia.Controls;
using Avalonia.Interactivity;
using VeneziaSales.ViewModels;

namespace VeneziaSales.Views;

public partial class ReturnWindow : Window
{
    public ReturnWindow()
    {
        InitializeComponent();
        DataContext = new ReturnViewModel();
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ReturnViewModel vm && vm.TrySave())
            Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}
