using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Wpf.ViewModels;

public sealed partial class OrdersViewModel : ObservableObject
{
    private readonly IOrderService _orderService;
    private readonly SessionContext _session;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _selectedStatusFilter = "ALL";

    [ObservableProperty]
    private OrderDto? _selectedOrder;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private bool _isBusy;

    public ObservableCollection<OrderDto> Orders { get; } = [];

    public bool CanCancelSelectedOrder =>
        _session.HasAccountableAccess(AppFunction.ORDER_CANCEL) &&
        SelectedOrder?.Status == OrderStatus.COMPLETED;

    public event Action<OrderDto>? ViewReceiptRequested;

    public OrdersViewModel(IOrderService orderService, SessionContext session)
    {
        _orderService = orderService;
        _session = session;
    }

    public async Task LoadAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            OrderStatus? st = SelectedStatusFilter switch
            {
                "COMPLETED" => OrderStatus.COMPLETED,
                "CANCELLED" => OrderStatus.CANCELLED,
                _ => null
            };
            var list = await _orderService.GetOrdersAsync(st, SearchText);
            var prevId = SelectedOrder?.Id;
            Orders.Clear();
            foreach (var o in list) Orders.Add(o);
            SelectedOrder = Orders.FirstOrDefault(o => o.Id == prevId) ?? Orders.FirstOrDefault();
        }
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnSelectedOrderChanged(OrderDto? value)
    {
        OnPropertyChanged(nameof(CanCancelSelectedOrder));
    }

    [RelayCommand]
    private async Task SearchAsync() => await LoadAsync();

    [RelayCommand]
    private async Task SetStatusFilterAsync(string filter)
    {
        SelectedStatusFilter = filter;
        await LoadAsync();
    }

    [RelayCommand]
    private void OpenReceipt()
    {
        if (SelectedOrder is not null)
        {
            ViewReceiptRequested?.Invoke(SelectedOrder);
        }
    }

    [RelayCommand]
    private async Task CancelSelectedOrderAsync()
    {
        if (SelectedOrder is null) return;
        ErrorMessage = null;
        StatusMessage = null;

        try
        {
            var updated = await _orderService.CancelOrderAsync(SelectedOrder.Id);
            StatusMessage = $"Đã hủy hóa đơn {updated.OrderCode} và hoàn trả tồn kho";
            await LoadAsync();
        }
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
    }
}
