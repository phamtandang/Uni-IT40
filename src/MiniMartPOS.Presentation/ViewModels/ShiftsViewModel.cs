using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Presentation.ViewModels;

public sealed partial class ShiftsViewModel : ObservableObject
{
    private readonly ICashShiftService _shiftService;
    private readonly SessionContext _session;

    [ObservableProperty]
    private CashShiftDto? _currentOpenShift;

    [ObservableProperty]
    private decimal _openingCash = 1_000_000m;

    [ObservableProperty]
    private string _openNote = string.Empty;

    [ObservableProperty]
    private decimal _actualCash;

    [ObservableProperty]
    private string _closeNote = string.Empty;

    [ObservableProperty]
    private string _fromDateText = string.Empty;

    [ObservableProperty]
    private string _toDateText = string.Empty;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _statusMessage;

    public ObservableCollection<CashShiftDto> ShiftHistory { get; } = [];

    public bool HasOpenShift => CurrentOpenShift is not null;
    public bool NoOpenShift => CurrentOpenShift is null;
    public bool CanOperateShift => _session.HasExecuteAccess(AppFunction.POS_SALES);
    public decimal PreviewVariance => CurrentOpenShift is null ? 0m : ActualCash - CurrentOpenShift.ExpectedCash;

    public ShiftsViewModel(ICashShiftService shiftService, SessionContext session)
    {
        _shiftService = shiftService;
        _session = session;
    }

    partial void OnCurrentOpenShiftChanged(CashShiftDto? value)
    {
        OnPropertyChanged(nameof(HasOpenShift));
        OnPropertyChanged(nameof(NoOpenShift));
        if (value is not null)
        {
            ActualCash = value.ExpectedCash;
        }
        OnPropertyChanged(nameof(PreviewVariance));
    }

    partial void OnActualCashChanged(decimal value)
    {
        OnPropertyChanged(nameof(PreviewVariance));
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        ErrorMessage = null;
        if (!TryParseOptionalDate(FromDateText, "Từ ngày", out var fromDate) ||
            !TryParseOptionalDate(ToDateText, "Đến ngày", out var toDate))
        {
            return;
        }

        try
        {
            CurrentOpenShift = await _shiftService.GetCurrentOpenShiftAsync();
            var list = await _shiftService.GetShiftHistoryAsync(fromDate, toDate, page: 1, pageSize: 50);
            ShiftHistory.Clear();
            foreach (var s in list) ShiftHistory.Add(s);
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi tải dữ liệu ca làm việc");
        }
    }

    [RelayCommand]
    public async Task OpenShiftAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var opened = await _shiftService.OpenShiftAsync(new OpenShiftRequest(OpeningCash, OpenNote));
            OpenNote = string.Empty;
            StatusMessage = $"Đã mở ca {opened.ShiftCode} · Tiền mặt đầu ca: {opened.OpeningCash:N0} đ";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi mở ca làm việc");
        }
    }

    [RelayCommand]
    public async Task CloseShiftAsync()
    {
        if (CurrentOpenShift is null) return;
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var closed = await _shiftService.CloseShiftAsync(
                new CloseShiftRequest(ActualCash, CloseNote, CurrentOpenShift.Id));
            CloseNote = string.Empty;
            StatusMessage = $"Đã chốt ca {closed.ShiftCode} · Kỳ vọng: {closed.ExpectedCash:N0} đ · Thực kiểm: {closed.ActualCash:N0} đ · Chênh lệch: {closed.VarianceCash:+#,##0;-#,##0;0} đ";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi chốt ca làm việc");
        }
    }

    [RelayCommand]
    private async Task ClearFilterAsync()
    {
        FromDateText = string.Empty;
        ToDateText = string.Empty;
        await LoadAsync();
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
