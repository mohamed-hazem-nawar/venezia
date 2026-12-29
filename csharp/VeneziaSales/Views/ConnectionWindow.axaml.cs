using Avalonia.Controls;
using Avalonia.Interactivity;
using VeneziaSales.ViewModels;

namespace VeneziaSales.Views;

public partial class ConnectionWindow : Window
{
    private readonly ConnectionViewModel _vm = new();

    public ConnectionWindow()
    {
        InitializeComponent();
        DataContext = _vm;
    }

    private void Test_Click(object? sender, RoutedEventArgs e) => _vm.TryTest();

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        if (_vm.TrySave())
            Close(true);
    }
}
