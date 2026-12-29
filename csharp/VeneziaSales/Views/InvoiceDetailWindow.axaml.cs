using Avalonia.Controls;
using Avalonia.Interactivity;
using VeneziaSales.Data;

namespace VeneziaSales.Views;

public partial class InvoiceDetailWindow : Window
{
    public InvoiceDetailWindow() : this("10480") { }

    public InvoiceDetailWindow(string invoiceNo)
    {
        InitializeComponent();
        var (customer, date, total, lines) = Db.InvoiceDetail(invoiceNo);
        this.FindControl<TextBlock>("HdrNo")!.Text = $"فاتورة مبيعات رقم {invoiceNo}";
        this.FindControl<TextBlock>("HdrCust")!.Text = customer;
        this.FindControl<TextBlock>("HdrDate")!.Text = date;
        this.FindControl<TextBlock>("HdrTotal")!.Text = $"{total} ج.م";
        this.FindControl<DataGrid>("LinesGrid")!.ItemsSource = lines;
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
