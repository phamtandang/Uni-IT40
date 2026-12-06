using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Export;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Presentation.ViewModels;

public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly IReportService _reportService;
    private readonly IInventoryService _inventoryService;
    private readonly IOrderService _orderService;
    private readonly IStoreSettingsService _storeSettingsService;
    private readonly SessionContext _session;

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
    private decimal _totalRefunds;

    [ObservableProperty]
    private decimal _avgOrderValue;

    [ObservableProperty]
    private int _totalActiveProducts;

    [ObservableProperty]
    private int _lowStockCount;

    [ObservableProperty]
    private int _expiringBatchCount;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _statusMessage;

    public ObservableCollection<PaymentBreakdownDto> PaymentBreakdown { get; } = [];
    public ObservableCollection<TopProductDto> TopProducts { get; } = [];
    public ObservableCollection<LowStockProductDto> LowStockProducts { get; } = [];
    public ObservableCollection<ProductBatchDto> ExpiringBatches { get; } = [];

    public bool HasExpiringBatches => ExpiringBatches.Count > 0;

    public DashboardViewModel(
        IReportService reportService,
        IInventoryService inventoryService,
        IOrderService orderService,
        IStoreSettingsService storeSettingsService,
        SessionContext session)
    {
        _reportService = reportService;
        _inventoryService = inventoryService;
        _orderService = orderService;
        _storeSettingsService = storeSettingsService;
        _session = session;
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
            TotalRefunds = summary.TotalRefunds;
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

            try
            {
                var expiring = await _inventoryService.GetExpiringBatchesAsync(30);
                ExpiringBatches.Clear();
                foreach (var b in expiring) ExpiringBatches.Add(b);
                ExpiringBatchCount = ExpiringBatches.Count;
                OnPropertyChanged(nameof(HasExpiringBatches));
            }
            catch (AppException)
            {
                ExpiringBatches.Clear();
                ExpiringBatchCount = 0;
                OnPropertyChanged(nameof(HasExpiringBatches));
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi tải báo cáo tổng quan");
        }
    }

    [RelayCommand]
    public async Task ExportS1HkdAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;

        if (!TryParseOptionalDate(FromDateText, "Từ ngày", out var fromDate) ||
            !TryParseOptionalDate(ToDateText, "Đến ngày", out var toDate))
        {
            return;
        }

        if (!_session.HasReadAccess(AppFunction.ORDER_HISTORY))
        {
            ErrorMessage = "Tài khoản cần quyền xem Lịch sử hóa đơn (ORDER_HISTORY) để xuất sổ S1-HKD";
            return;
        }

        try
        {
            StoreInfo storeInfo;
            try
            {
                storeInfo = (await _storeSettingsService.GetAsync()).ToStoreInfo();
            }
            catch (AppException)
            {
                storeInfo = StoreConfig.Default;
            }

            var orders = new List<OrderDto>();
            for (var page = 1; ; page++)
            {
                var batch = await _orderService.GetOrdersAsync(OrderStatus.COMPLETED, null, fromDate, toDate, page: page, pageSize: 200);
                orders.AddRange(batch);
                if (batch.Count < 200) break;
            }

            var returns = new List<OrderReturnDto>();
            for (var page = 1; ; page++)
            {
                var batch = await _orderService.GetOrderReturnsAsync(null, fromDate, toDate, page: page, pageSize: 200);
                returns.AddRange(batch);
                if (batch.Count < 200) break;
            }

            var html = DocumentExportHelper.ExportHkdRevenueBookHtml(orders, returns, fromDate, toDate, storeInfo);
            var csv = DocumentExportHelper.ExportHkdRevenueBookCsv(orders, returns);

            var dir = Path.Combine(AppContext.BaseDirectory, "exports");
            Directory.CreateDirectory(dir);
            var stamp = VietnamClock.Now.ToString("yyyyMMdd_HHmmss");
            var htmlPath = Path.Combine(dir, $"S1-HKD_{stamp}.html");
            var csvPath = Path.Combine(dir, $"S1-HKD_{stamp}.csv");

            File.WriteAllText(htmlPath, html, Encoding.UTF8);
            File.WriteAllText(csvPath, csv, Encoding.UTF8);

            StatusMessage = $"Đã xuất Sổ doanh thu S1-HKD (TT 88/2021/TT-BTC): {htmlPath}";
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi xuất Sổ S1-HKD");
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
