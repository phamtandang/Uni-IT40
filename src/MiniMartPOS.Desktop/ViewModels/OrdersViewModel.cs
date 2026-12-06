using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Desktop.ViewModels;

public sealed partial class OrdersViewModel : ObservableObject
{
    private readonly IOrderService _orderService;
    private readonly IStoreSettingsService _storeSettingsService;
    private readonly SessionContext _session;

    private const int PageSize = 20;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _selectedStatusFilter = "ALL";

    [ObservableProperty]
    private string _fromDateText = string.Empty;

    [ObservableProperty]
    private string _toDateText = string.Empty;

    [ObservableProperty]
    private int _currentPage = 1;

    [ObservableProperty]
    private string _cancelReason = string.Empty;

    [ObservableProperty]
    private OrderDto? _selectedOrder;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isCancelConfirmVisible;

    public ObservableCollection<OrderDto> Orders { get; } = [];
    public StoreInfo CurrentStoreInfo { get; private set; } = StoreConfig.Default;

    public bool IsFilterAll => SelectedStatusFilter == "ALL";
    public bool IsFilterCompleted => SelectedStatusFilter == "COMPLETED";
    public bool IsFilterCancelled => SelectedStatusFilter == "CANCELLED";

    public bool CanCancelSelectedOrder =>
        _session.HasAccountableAccess(AppFunction.ORDER_CANCEL) &&
        SelectedOrder?.Status == OrderStatus.COMPLETED;

    public bool HasSelectedOrder => SelectedOrder is not null;
    public bool HasPrevPage => CurrentPage > 1;
    public bool HasNextPage => Orders.Count >= PageSize;
    public string PageInfo => $"Trang {CurrentPage}";

    public event Action<OrderDto>? ViewReceiptRequested;

    public OrdersViewModel(
        IOrderService orderService,
        IStoreSettingsService storeSettingsService,
        SessionContext session)
    {
        _orderService = orderService;
        _storeSettingsService = storeSettingsService;
        _session = session;
    }

    partial void OnSelectedStatusFilterChanged(string value)
    {
        OnPropertyChanged(nameof(IsFilterAll));
        OnPropertyChanged(nameof(IsFilterCompleted));
        OnPropertyChanged(nameof(IsFilterCancelled));
    }

    public async Task LoadAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            if (!TryParseOptionalDate(FromDateText, "Từ ngày", out var fromDate) ||
                !TryParseOptionalDate(ToDateText, "Đến ngày", out var toDate))
            {
                return;
            }

            try
            {
                CurrentStoreInfo = (await _storeSettingsService.GetAsync()).ToStoreInfo();
            }
            catch (AppException)
            {
                CurrentStoreInfo = StoreConfig.Default;
            }

            OrderStatus? st = SelectedStatusFilter switch
            {
                "COMPLETED" => OrderStatus.COMPLETED,
                "CANCELLED" => OrderStatus.CANCELLED,
                _ => null
            };
            var list = await _orderService.GetOrdersAsync(st, SearchText, fromDate, toDate, CurrentPage, PageSize);
            var prevId = SelectedOrder?.Id;
            Orders.Clear();
            foreach (var o in list) Orders.Add(o);
            SelectedOrder = Orders.FirstOrDefault(o => o.Id == prevId) ?? Orders.FirstOrDefault();
            OnPropertyChanged(nameof(HasPrevPage));
            OnPropertyChanged(nameof(HasNextPage));
            OnPropertyChanged(nameof(PageInfo));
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
        IsCancelConfirmVisible = false;
        CancelReason = string.Empty;
        OnPropertyChanged(nameof(CanCancelSelectedOrder));
        OnPropertyChanged(nameof(HasSelectedOrder));
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        CurrentPage = 1;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task ClearDateFilterAsync()
    {
        FromDateText = string.Empty;
        ToDateText = string.Empty;
        CurrentPage = 1;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task PrevPageAsync()
    {
        if (CurrentPage <= 1) return;
        CurrentPage--;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task NextPageAsync()
    {
        if (!HasNextPage) return;
        CurrentPage++;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task SetStatusFilterAsync(string filter)
    {
        SelectedStatusFilter = filter;
        CurrentPage = 1;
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
    private void RequestCancelOrder()
    {
        if (!CanCancelSelectedOrder) return;
        ErrorMessage = null;
        StatusMessage = null;
        IsCancelConfirmVisible = true;
    }

    [RelayCommand]
    private void DismissCancelConfirm()
    {
        IsCancelConfirmVisible = false;
    }

    [RelayCommand]
    private async Task CancelSelectedOrderAsync()
    {
        IsCancelConfirmVisible = false;
        if (SelectedOrder is null) return;
        ErrorMessage = null;
        StatusMessage = null;

        try
        {
            var reason = string.IsNullOrWhiteSpace(CancelReason) ? null : CancelReason.Trim();
            var updated = await _orderService.CancelOrderAsync(SelectedOrder.Id, reason);
            CancelReason = string.Empty;
            StatusMessage = $"Đã hủy hóa đơn {updated.OrderCode} và hoàn trả tồn kho / điểm tích lũy";
            await LoadAsync();
        }
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    private bool TryParseOptionalDate(string text, string label, out DateTime? parsed)
    {
        parsed = null;
        var clean = text?.Trim();
        if (string.IsNullOrEmpty(clean)) return true;

        if (DateTime.TryParseExact(clean, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            parsed = dt;
            return true;
        }

        ErrorMessage = $"{label} không đúng định dạng yyyy-MM-dd";
        return false;
    }
}
