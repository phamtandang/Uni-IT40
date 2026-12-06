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
            // Build a separate FlowDocument for printing so preview PageHeight is never mutated
            var printDoc = Printing.ReceiptDocumentBuilder.Build(
                _vm.Order,
                _vm.Store,
                _vm.PaperSize,
                _vm.QrMode,
                _vm.PointsEarned);
            printDoc.PageHeight = dlg.PrintableAreaHeight;
            printDoc.ColumnWidth = printDoc.PageWidth - printDoc.PagePadding.Left - printDoc.PagePadding.Right;
            IDocumentPaginatorSource idp = printDoc;
            dlg.PrintDocument(idp.DocumentPaginator, $"MiniMartPOS - {_vm.Order.OrderCode}");
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
