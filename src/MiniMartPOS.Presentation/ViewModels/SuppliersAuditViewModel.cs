using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Presentation.ViewModels;

public sealed partial class SuppliersAuditViewModel : ObservableObject
{
    private readonly ISupplierService _supplierService;
    private readonly IAuditLogService _auditLogService;
    private readonly SessionContext _session;

    private const int AuditPageSize = 30;

    [ObservableProperty]
    private int _selectedTabIndex;

    // --- Tab 1: Suppliers ---
    [ObservableProperty]
    private string _supplierSearchText = string.Empty;

    [ObservableProperty]
    private SupplierDto? _selectedSupplier;

    [ObservableProperty]
    private int? _editingSupplierId;

    [ObservableProperty]
    private string _supCode = string.Empty;

    [ObservableProperty]
    private string _supName = string.Empty;

    [ObservableProperty]
    private string _supPhone = string.Empty;

    [ObservableProperty]
    private string _supAddress = string.Empty;

    [ObservableProperty]
    private string _supTaxCode = string.Empty;

    [ObservableProperty]
    private string _supNote = string.Empty;

    // --- Tab 2: Audit Log ---
    [ObservableProperty]
    private string _auditActionFilter = "ALL";

    [ObservableProperty]
    private string _auditFromDateText = string.Empty;

    [ObservableProperty]
    private string _auditToDateText = string.Empty;

    [ObservableProperty]
    private int _auditPage = 1;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _statusMessage;

    public ObservableCollection<SupplierDto> Suppliers { get; } = [];
    public ObservableCollection<AuditLogDto> AuditLogs { get; } = [];

    public IReadOnlyList<string> AuditActionOptions { get; } =
    [
        "ALL",
        "ORDER_CANCEL",
        "ORDER_RETURN",
        "PRICE_CHANGE",
        "RACI_UPDATE",
        "USER_STATUS_CHANGE",
        "STOCK_CHECK",
        "STOCK_ISSUE",
        "SHIFT_OPEN",
        "SHIFT_CLOSE",
        "STORE_SETTINGS_UPDATE",
        "DB_BACKUP"
    ];

    public bool CanReadSuppliers => _session.HasReadAccess(AppFunction.STOCK_RECEIPT);
    public bool CanEditSuppliers => _session.HasExecuteAccess(AppFunction.STOCK_RECEIPT);
    public bool CanReadAuditLogs => _session.HasReadAccess(AppFunction.USER_RACI_ADMIN);
    public bool IsEditingSupplier => EditingSupplierId.HasValue;
    public string SupplierFormHeading => IsEditingSupplier ? $"Chỉnh sửa Nhà cung cấp (#{EditingSupplierId})" : "Thêm Nhà cung cấp mới";
    public bool HasPrevAuditPage => AuditPage > 1;
    public bool HasNextAuditPage => AuditLogs.Count >= AuditPageSize;
    public string AuditPageInfo => $"Trang {AuditPage}";

    public SuppliersAuditViewModel(
        ISupplierService supplierService,
        IAuditLogService auditLogService,
        SessionContext session)
    {
        _supplierService = supplierService;
        _auditLogService = auditLogService;
        _session = session;
    }

    public async Task LoadAsync()
    {
        ErrorMessage = null;
        if (!CanReadSuppliers && CanReadAuditLogs)
        {
            SelectedTabIndex = 1;
        }
        if (CanReadSuppliers)
        {
            await LoadSuppliersAsync();
        }
        if (CanReadAuditLogs)
        {
            await LoadAuditLogsAsync();
        }
    }

    [RelayCommand]
    public async Task LoadSuppliersAsync()
    {
        ErrorMessage = null;
        try
        {
            var prevId = SelectedSupplier?.Id;
            var list = await _supplierService.GetAllAsync(SupplierSearchText, activeOnly: false);
            Suppliers.Clear();
            foreach (var s in list) Suppliers.Add(s);
            SelectedSupplier = Suppliers.FirstOrDefault(s => s.Id == prevId) ?? Suppliers.FirstOrDefault();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi tải danh sách Nhà cung cấp");
        }
    }

    partial void OnSelectedSupplierChanged(SupplierDto? value)
    {
        if (value is null) return;
        EditingSupplierId = value.Id;
        SupCode = value.Code;
        SupName = value.Name;
        SupPhone = value.Phone;
        SupAddress = value.Address;
        SupTaxCode = value.TaxCode ?? string.Empty;
        SupNote = value.Note;
        OnPropertyChanged(nameof(IsEditingSupplier));
        OnPropertyChanged(nameof(SupplierFormHeading));
    }

    [RelayCommand]
    private void ResetSupplierForm()
    {
        SelectedSupplier = null;
        EditingSupplierId = null;
        SupCode = string.Empty;
        SupName = string.Empty;
        SupPhone = string.Empty;
        SupAddress = string.Empty;
        SupTaxCode = string.Empty;
        SupNote = string.Empty;
        ErrorMessage = null;
        OnPropertyChanged(nameof(IsEditingSupplier));
        OnPropertyChanged(nameof(SupplierFormHeading));
    }

    [RelayCommand]
    public async Task SaveSupplierAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var req = new SaveSupplierRequest(SupCode, SupName, SupPhone, SupAddress, SupTaxCode, SupNote);
            if (EditingSupplierId.HasValue)
            {
                var updated = await _supplierService.UpdateAsync(EditingSupplierId.Value, req);
                StatusMessage = $"Đã cập nhật Nhà cung cấp {updated.Code} — {updated.Name}";
            }
            else
            {
                var created = await _supplierService.CreateAsync(req);
                StatusMessage = $"Đã thêm Nhà cung cấp {created.Code} — {created.Name}";
                ResetSupplierForm();
            }
            await LoadSuppliersAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi lưu Nhà cung cấp");
        }
    }

    [RelayCommand]
    public async Task ToggleSupplierActiveAsync(SupplierDto? supplier)
    {
        var target = supplier ?? SelectedSupplier;
        if (target is null) return;
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var updated = await _supplierService.ToggleActiveAsync(target.Id);
            StatusMessage = updated.IsActive
                ? $"Đã kích hoạt lại NCC \"{updated.Name}\""
                : $"Đã ngừng hợp tác NCC \"{updated.Name}\"";
            await LoadSuppliersAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi đổi trạng thái NCC");
        }
    }

    [RelayCommand]
    public async Task LoadAuditLogsAsync()
    {
        ErrorMessage = null;
        if (!TryParseOptionalDate(AuditFromDateText, "Từ ngày", out var fromDate) ||
            !TryParseOptionalDate(AuditToDateText, "Đến ngày", out var toDate))
        {
            return;
        }

        try
        {
            var list = await _auditLogService.GetLogsAsync(AuditActionFilter, fromDate, toDate, AuditPage, AuditPageSize);
            AuditLogs.Clear();
            foreach (var a in list) AuditLogs.Add(a);
            OnPropertyChanged(nameof(HasPrevAuditPage));
            OnPropertyChanged(nameof(HasNextAuditPage));
            OnPropertyChanged(nameof(AuditPageInfo));
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi tải Nhật ký kiểm toán");
        }
    }

    [RelayCommand]
    private async Task FilterAuditLogsAsync()
    {
        AuditPage = 1;
        await LoadAuditLogsAsync();
    }

    [RelayCommand]
    private async Task PrevAuditPageAsync()
    {
        if (AuditPage <= 1) return;
        AuditPage--;
        await LoadAuditLogsAsync();
    }

    [RelayCommand]
    private async Task NextAuditPageAsync()
    {
        if (!HasNextAuditPage) return;
        AuditPage++;
        await LoadAuditLogsAsync();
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
