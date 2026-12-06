using Avalonia.Controls;
using Avalonia.Input;
using MiniMartPOS.Presentation.ViewModels;

namespace MiniMartPOS.Desktop.Views;

public partial class OrdersView : UserControl
{
    private OrdersViewModel? _attachedVm;

    public OrdersView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_attachedVm is not null)
        {
            _attachedVm.ViewReceiptRequested -= OnViewReceiptRequested;
            _attachedVm = null;
        }

        if (DataContext is OrdersViewModel vm)
        {
            _attachedVm = vm;
            _attachedVm.ViewReceiptRequested += OnViewReceiptRequested;
        }
    }

    private async void OnViewReceiptRequested(MiniMartPOS.Core.DTOs.OrderDto order)
    {
        try
        {
            var owner = TopLevel.GetTopLevel(this) as Window;
            if (owner is null) return;
            await App.OpenReceiptDialogAsync(order, order.PointsEarned, owner, _attachedVm?.CurrentStoreInfo);
        }
        catch (Exception ex)
        {
            if (_attachedVm is not null)
            {
                _attachedVm.ErrorMessage = $"Không thể mở cửa sổ hóa đơn: {ex.Message}";
            }
        }
    }

    private void SearchBox_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is OrdersViewModel vm)
        {
            vm.SearchCommand.Execute(null);
        }
    }
}
