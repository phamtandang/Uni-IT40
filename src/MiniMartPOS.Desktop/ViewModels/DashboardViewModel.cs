using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Desktop.ViewModels;

public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly IReportService _reportService;

    [ObservableProperty]
    private string _fromDateText = string.Empty;

    [ObservableProperty]
    private string _toDateText = string.Empty;

    [ObservableProperty]
    private string _dateRangeLabel = "Toàn thời gian";

    [ObservableProperty]
    private int _todayOrdersCount;

    [ObservableProperty]
    private decimal _todayRevenue;

    [ObservableProperty]
    private decimal _todayCogs;

    [ObservableProperty]
    private decimal _todayGrossProfit;

    [ObservableProperty]
    private int _overallOrdersCount;

    [ObservableProperty]
    private decimal _overallRevenue;

    [ObservableProperty]
    private decimal _totalCogs;

    [ObservableProperty]
    private decimal _grossProfit;

    [ObservableProperty]
    private decimal _grossMarginPercent;

    [ObservableProperty]
    private decimal _avgOrderValue;

    [ObservableProperty]
    private int _totalActiveProducts;

    [ObservableProperty]
    private int _lowStockCount;

    [ObservableProperty]
    private string? _errorMessage;

    public ObservableCollection<PaymentBreakdownDto> PaymentBreakdown { get; } = [];
    public ObservableCollection<TopProductDto> TopProducts { get; } = [];
    public ObservableCollection<LowStockProductDto> LowStockProducts { get; } = [];

    public DashboardViewModel(IReportService reportService)
    {
        _reportService = reportService;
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
            var summary = await _reportService.GetSummaryAsync(fromDate, toDate);
            TodayOrdersCount = summary.TodayOrders;
            TodayRevenue = summary.TodayRevenue;
            TodayCogs = summary.TodayCogs;
            TodayGrossProfit = summary.TodayGrossProfit;

            OverallOrdersCount = summary.TotalOrders;
            OverallRevenue = summary.TotalRevenue;
            TotalCogs = summary.TotalCogs;
            GrossProfit = summary.GrossProfit;
            GrossMarginPercent = summary.GrossMarginPercent;
            AvgOrderValue = summary.AverageOrderValue;

            TotalActiveProducts = summary.Inventory.TotalActiveProducts;
            LowStockCount = summary.Inventory.LowStockCount;

            DateRangeLabel = (fromDate, toDate) switch
            {
                (null, null) => "Toàn thời gian",
                (DateTime f, null) => $"Từ {f:yyyy-MM-dd}",
                (null, DateTime t) => $"Đến {t:yyyy-MM-dd}",
                (DateTime f, DateTime t) => $"{f:yyyy-MM-dd} → {t:yyyy-MM-dd}"
            };

            PaymentBreakdown.Clear();
            foreach (var p in summary.RevenueByPayment) PaymentBreakdown.Add(p);

            TopProducts.Clear();
            foreach (var t in summary.TopProducts) TopProducts.Add(t);

            LowStockProducts.Clear();
            foreach (var l in summary.LowStockProducts) LowStockProducts.Add(l);
        }
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    private async Task ClearDateFilterAsync()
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

        ErrorMessage = $"{label} không đúng định dạng yyyy-MM-dd (VD: 2026-12-06)";
        return false;
    }
}
