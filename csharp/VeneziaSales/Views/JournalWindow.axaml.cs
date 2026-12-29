using Avalonia.Controls;
using Avalonia.Interactivity;
using VeneziaSales.ViewModels;

namespace VeneziaSales.Views;

public partial class JournalWindow : Window
{
    public JournalWindow()
    {
        InitializeComponent();
        DataContext = new JournalViewModel();
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is JournalViewModel vm && vm.TrySave())
            Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}
