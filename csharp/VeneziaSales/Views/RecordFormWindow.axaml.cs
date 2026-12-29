using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Interactivity;
using VeneziaSales.ViewModels;

namespace VeneziaSales.Views;

public partial class RecordFormWindow : Window
{
    private readonly RecordFormViewModel _vm;

    public RecordFormWindow() : this("إضافة", new[] { "الاسم" }) { }

    public RecordFormWindow(string title, IEnumerable<string> labels)
    {
        InitializeComponent();
        _vm = new RecordFormViewModel(title, labels);
        DataContext = _vm;
        Title = title;
    }

    public string[] Values() => _vm.Values();

    private void Save_Click(object? sender, RoutedEventArgs e) => Close(true);
    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}
