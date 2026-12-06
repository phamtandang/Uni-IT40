using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using MiniMartPOS.Wpf.ViewModels;

namespace MiniMartPOS.Wpf.Windows;

public partial class ReceiptWindow : Window
{
    private readonly ReceiptViewModel _vm;

    public ReceiptWindow(ReceiptViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
    }

    private void PrintButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new PrintDialog();
        if (dlg.ShowDialog() == true)
        {
            var doc = _vm.Document;
            doc.PageHeight = dlg.PrintableAreaHeight;
            doc.ColumnWidth = doc.PageWidth - doc.PagePadding.Left - doc.PagePadding.Right;
            IDocumentPaginatorSource idp = doc;
            dlg.PrintDocument(idp.DocumentPaginator, $"MiniMartPOS - {_vm.Order.OrderCode}");
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
