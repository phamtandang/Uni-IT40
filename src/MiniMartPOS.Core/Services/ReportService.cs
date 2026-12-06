using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Core.Services;

public interface IReportService
{
    Task<ReportSummaryDto> GetSummaryAsync();
}

public sealed class ReportService : IReportService
{
    private readonly IDbContextFactory<MiniMartDbContext> _dbFactory;
    private readonly SessionContext _session;

    public ReportService(IDbContextFactory<MiniMartDbContext> dbFactory, SessionContext session)
    {
        _dbFactory = dbFactory;
        _session = session;
    }

    public async Task<ReportSummaryDto> GetSummaryAsync()
    {
        _session.RequireRead(AppFunction.REPORTS_ANALYTICS);
        var todayPrefix = VietnamClock.TodayDatePrefix;

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);

        var completedOrders = await db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.COMPLETED)
            .Select(o => new { o.Id, o.TotalAmount, o.PaymentMethod, o.CreatedAt })
            .ToListAsync()
            .ConfigureAwait(false);

        var todayOrders = completedOrders.Where(o => o.CreatedAt.StartsWith(todayPrefix, StringComparison.Ordinal)).ToList();
        var todaySummary = new PeriodSummaryDto(
            OrdersCount: todayOrders.Count,
            Revenue: todayOrders.Sum(o => o.TotalAmount));

        var overallRevenue = completedOrders.Sum(o => o.TotalAmount);
        var overallSummary = new OverallSummaryDto(
            OrdersCount: completedOrders.Count,
            Revenue: overallRevenue,
            AvgOrderValue: completedOrders.Count > 0
                ? Math.Round(overallRevenue / completedOrders.Count, 0, MidpointRounding.AwayFromZero)
                : 0m);

        var activeProducts = await db.Products.AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.IsActive)
            .ToListAsync()
            .ConfigureAwait(false);

        var lowStockList = activeProducts
            .Where(p => p.StockQty <= p.MinStock)
            .OrderBy(p => p.StockQty - p.MinStock)
            .ThenBy(p => p.StockQty)
            .Select(p => new LowStockProductDto(
                p.Id,
                p.Sku,
                p.Name,
                p.Unit,
                p.StockQty,
                p.MinStock,
                p.Category?.Name ?? string.Empty))
            .ToList();

        var inventoryCount = new InventoryCountDto(
            TotalActiveProducts: activeProducts.Count,
            LowStockCount: lowStockList.Count);

        var paymentBreakdown = completedOrders
            .GroupBy(o => o.PaymentMethod)
            .Select(g => new PaymentBreakdownDto(
                g.Key,
                g.Count(),
                g.Sum(x => x.TotalAmount)))
            .ToList();

        var orderItems = await db.OrderItems.AsNoTracking()
            .Include(i => i.Product)
            .Where(i => i.Order != null && i.Order.Status == OrderStatus.COMPLETED)
            .ToListAsync()
            .ConfigureAwait(false);

        var topProducts = orderItems
            .GroupBy(i => i.ProductId)
            .Select(g =>
            {
                var first = g.First();
                return new TopProductDto(
                    ProductId: g.Key,
                    ProductName: first.ProductName,
                    Sku: first.Product?.Sku ?? string.Empty,
                    Unit: first.Product?.Unit ?? string.Empty,
                    TotalQty: g.Sum(x => x.Quantity),
                    TotalRevenue: g.Sum(x => x.LineTotal));
            })
            .OrderByDescending(x => x.TotalQty)
            .ThenByDescending(x => x.TotalRevenue)
            .Take(5)
            .ToList();

        return new ReportSummaryDto(
            Today: todaySummary,
            Overall: overallSummary,
            Inventory: inventoryCount,
            PaymentBreakdown: paymentBreakdown,
            TopProducts: topProducts,
            LowStockProducts: lowStockList);
    }
}
