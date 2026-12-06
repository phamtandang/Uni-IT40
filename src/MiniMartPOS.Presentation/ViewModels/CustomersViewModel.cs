using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Presentation.ViewModels;

public sealed partial class CustomersViewModel : ObservableObject
{
    private readonly ICustomerService _customerService;
    private readonly SessionContext _session;

    private const int PageSize = 20;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private int _currentPage = 1;

    [ObservableProperty]
    private CustomerDto? _selectedCustomer;

    [ObservableProperty]
    private int? _editingCustomerId;

    [ObservableProperty]
    private string _formName = string.Empty;

    [ObservableProperty]
    private string _formPhone = string.Empty;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _statusMessage;

    public ObservableCollection<CustomerDto> Customers { get; } = [];
    public ObservableCollection<PointTransactionDto> PointHistory { get; } = [];

    public bool CanEditCustomers => _session.HasExecuteAccess(AppFunction.CUSTOMER_LOYALTY);
    public bool IsEditing => EditingCustomerId.HasValue;
    public bool HasSelectedCustomer => SelectedCustomer is not null;
    public bool HasPointHistory => PointHistory.Count > 0;
    public bool HasPrevPage => CurrentPage > 1;
    public bool HasNextPage => Customers.Count >= PageSize;
    public string FormHeading => IsEditing ? $"Chỉnh sửa khách hàng (#{EditingCustomerId})" : "Thêm khách hàng thành viên";
    public string PageInfo => $"Trang {CurrentPage}";

    public CustomersViewModel(ICustomerService customerService, SessionContext session)
    {
        _customerService = customerService;
        _session = session;
    }

    public async Task LoadAsync()
    {
        ErrorMessage = null;
        try
        {
            var prevId = SelectedCustomer?.Id;
            var list = await _customerService.GetCustomersAsync(SearchText, CurrentPage, PageSize);
            Customers.Clear();
            foreach (var c in list) Customers.Add(c);
            SelectedCustomer = Customers.FirstOrDefault(c => c.Id == prevId) ?? Customers.FirstOrDefault();
            OnPropertyChanged(nameof(HasPrevPage));
            OnPropertyChanged(nameof(HasNextPage));
            OnPropertyChanged(nameof(PageInfo));
            await LoadPointHistoryAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi tải danh sách khách hàng");
        }
    }

    partial void OnSelectedCustomerChanged(CustomerDto? value)
    {
        OnPropertyChanged(nameof(HasSelectedCustomer));
        if (value is null)
        {
            PointHistory.Clear();
            OnPropertyChanged(nameof(HasPointHistory));
            return;
        }
        EditingCustomerId = value.Id;
        FormName = value.Name;
        FormPhone = value.Phone;
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(FormHeading));
        _ = LoadPointHistoryAsync();
    }

    private async Task LoadPointHistoryAsync()
    {
        PointHistory.Clear();
        if (SelectedCustomer is null)
        {
            OnPropertyChanged(nameof(HasPointHistory));
            return;
        }
        try
        {
            var txs = await _customerService.GetPointHistoryAsync(SelectedCustomer.Id);
            foreach (var tx in txs) PointHistory.Add(tx);
        }
        catch (Exception)
        {
            // Non-blocking ledger fetch
        }
        OnPropertyChanged(nameof(HasPointHistory));
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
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
    private void ResetForm()
    {
        SelectedCustomer = null;
        EditingCustomerId = null;
        FormName = string.Empty;
        FormPhone = string.Empty;
        ErrorMessage = null;
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(FormHeading));
    }

    [RelayCommand]
    private async Task SaveCustomerAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            if (EditingCustomerId.HasValue)
            {
                var updated = await _customerService.UpdateAsync(
                    EditingCustomerId.Value,
                    new SaveCustomerRequest(FormName, FormPhone));
                StatusMessage = $"Đã cập nhật khách hàng \"{updated.Name}\" ({updated.Phone})";
            }
            else
            {
                var created = await _customerService.CreateAsync(FormName, FormPhone);
                StatusMessage = $"Đã thêm khách hàng thành viên \"{created.Name}\" ({created.Phone})";
                ResetForm();
            }

            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi lưu khách hàng");
        }
    }

    [RelayCommand]
    private async Task DeleteCustomerAsync(CustomerDto? customer)
    {
        var target = customer ?? SelectedCustomer;
        if (target is null) return;
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            await _customerService.DeleteAsync(target.Id);
            StatusMessage = $"Đã xóa khách hàng \"{target.Name}\"";
            ResetForm();
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi xóa khách hàng");
        }
    }
}
