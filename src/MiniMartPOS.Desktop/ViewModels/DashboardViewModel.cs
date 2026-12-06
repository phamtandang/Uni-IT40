using System.Collections.ObjectModel;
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
    private int _todayOrdersCount;

    [ObservableProperty]
    private decimal _todayRevenue;

    [ObservableProperty]
    private int _overallOrdersCount;

    [ObservableProperty]
    private decimal _overallRevenue;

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
        try
        {
            var summary = await _reportService.GetSummaryAsync();
            TodayOrdersCount = summary.Today.OrdersCount;
            TodayRevenue = summary.Today.Revenue;
            OverallOrdersCount = summary.Overall.OrdersCount;
            OverallRevenue = summary.Overall.Revenue;
            AvgOrderValue = summary.Overall.AvgOrderValue;
            TotalActiveProducts = summary.Inventory.TotalActiveProducts;
            LowStockCount = summary.Inventory.LowStockCount;

            PaymentBreakdown.Clear();
            foreach (var p in summary.PaymentBreakdown) PaymentBreakdown.Add(p);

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
}
