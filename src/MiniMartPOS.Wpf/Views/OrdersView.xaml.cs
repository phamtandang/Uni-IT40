using System.Windows;
using System.Windows.Controls;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Presentation.ViewModels;

namespace MiniMartPOS.Wpf.Views;

public partial class OrdersView : UserControl
{
    public OrdersView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is OrdersViewModel oldVm)
        {
            oldVm.ViewReceiptRequested -= HandleViewReceipt;
        }
        if (e.NewValue is OrdersViewModel newVm)
        {
            newVm.ViewReceiptRequested += HandleViewReceipt;
        }
    }

    private void HandleViewReceipt(OrderDto order)
    {
        var store = (DataContext as OrdersViewModel)?.CurrentStoreInfo;
        App.OpenReceiptDialog(order, order.PointsEarned, Window.GetWindow(this), store);
    }

    private void CancelOrderButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not OrdersViewModel vm || vm.SelectedOrder is null) return;
        var confirm = MessageBox.Show(
            $"Xác nhận hủy hóa đơn {vm.SelectedOrder.OrderCode} và hoàn trả toàn bộ tồn kho?",
            "Xác nhận hủy hóa đơn",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm == MessageBoxResult.Yes)
        {
            vm.CancelSelectedOrderCommand.Execute(null);
        }
    }
}
