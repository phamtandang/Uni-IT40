using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Core.Services;

public interface IReportService
{
    Task<ReportSummaryDto> GetSummaryAsync(DateTime? fromDate = null, DateTime? toDate = null);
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

    public async Task<ReportSummaryDto> GetSummaryAsync(DateTime? fromDate = null, DateTime? toDate = null)
    {
        _session.RequireRead(AppFunction.REPORTS_ANALYTICS);
        if (fromDate.HasValue && toDate.HasValue && fromDate.Value.Date > toDate.Value.Date)
        {
            throw AppException.BadRequest("Ngày bắt đầu không được lớn hơn ngày kết thúc");
        }

        var todayStart = $"{VietnamClock.TodayDatePrefix} 00:00:00";
        var todayEnd = $"{VietnamClock.TodayDatePrefix} 23:59:59";
        var fromStr = fromDate.HasValue ? fromDate.Value.Date.ToString("yyyy-MM-dd 00:00:00") : null;
        var toStr = toDate.HasValue ? toDate.Value.Date.ToString("yyyy-MM-dd 23:59:59") : null;

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);

        // Today KPIs (always today in Vietnam time, independent of date range filter)
        var todayOrders = await db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.COMPLETED &&
                        string.Compare(o.CreatedAt, todayStart) >= 0 &&
                        string.Compare(o.CreatedAt, todayEnd) <= 0)
            .Select(o => o.TotalAmount)
            .ToListAsync()
            .ConfigureAwait(false);

        var todayCogsItems = await db.OrderItems.AsNoTracking()
            .Where(i => i.Order != null &&
                        i.Order.Status == OrderStatus.COMPLETED &&
                        string.Compare(i.Order.CreatedAt, todayStart) >= 0 &&
                        string.Compare(i.Order.CreatedAt, todayEnd) <= 0)
            .Select(i => new { i.Quantity, i.UnitCost })
            .ToListAsync()
            .ConfigureAwait(false);

        var todayRevenue = todayOrders.Sum();
        var todayCogs = todayCogsItems.Sum(i => i.Quantity * i.UnitCost);
        var todaySummary = new PeriodSummaryDto(
            OrdersCount: todayOrders.Count,
            Revenue: todayRevenue,
            Cogs: todayCogs,
            GrossProfit: todayRevenue - todayCogs);

        // Period-filtered completed orders
        var periodOrdersQuery = db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.COMPLETED);

        if (fromStr is not null)
        {
            periodOrdersQuery = periodOrdersQuery.Where(o => string.Compare(o.CreatedAt, fromStr) >= 0);
        }
        if (toStr is not null)
        {
            periodOrdersQuery = periodOrdersQuery.Where(o => string.Compare(o.CreatedAt, toStr) <= 0);
        }

        var periodOrders = await periodOrdersQuery
            .Select(o => new { o.TotalAmount, o.PaymentMethod })
            .ToListAsync()
            .ConfigureAwait(false);

        // Join OrderItems directly with Orders in EF Core LINQ (no Contains(...) SQLite parameter limits)
        var periodItemsQuery = db.OrderItems.AsNoTracking()
            .Include(i => i.Product)
            .Where(i => i.Order != null && i.Order.Status == OrderStatus.COMPLETED);

        if (fromStr is not null)
        {
            periodItemsQuery = periodItemsQuery.Where(i => string.Compare(i.Order!.CreatedAt, fromStr) >= 0);
        }
        if (toStr is not null)
        {
            periodItemsQuery = periodItemsQuery.Where(i => string.Compare(i.Order!.CreatedAt, toStr) <= 0);
        }

        var periodOrderItems = await periodItemsQuery
            .ToListAsync()
            .ConfigureAwait(false);

        var totalRevenue = periodOrders.Sum(o => o.TotalAmount);
        var totalCogs = periodOrderItems.Sum(i => i.Quantity * i.UnitCost);
        var grossProfit = totalRevenue - totalCogs;
        var grossMarginPercent = totalRevenue > 0
            ? Math.Round(grossProfit * 100m / totalRevenue, 2, MidpointRounding.AwayFromZero)
            : 0m;

        var overallSummary = new OverallSummaryDto(
            OrdersCount: periodOrders.Count,
            Revenue: totalRevenue,
            AvgOrderValue: periodOrders.Count > 0
                ? Math.Round(totalRevenue / periodOrders.Count, 0, MidpointRounding.AwayFromZero)
                : 0m,
            Cogs: totalCogs,
            GrossProfit: grossProfit,
            GrossMarginPercent: grossMarginPercent);

        var paymentBreakdown = periodOrders
            .GroupBy(o => o.PaymentMethod)
            .Select(g => new PaymentBreakdownDto(
                g.Key,
                g.Count(),
                g.Sum(x => x.TotalAmount)))
            .ToList();

        var topProducts = periodOrderItems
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

        return new ReportSummaryDto(
            Today: todaySummary,
            Overall: overallSummary,
            Inventory: inventoryCount,
            PaymentBreakdown: paymentBreakdown,
            TopProducts: topProducts,
            LowStockProducts: lowStockList,
            FromDate: fromDate?.Date,
            ToDate: toDate?.Date);
    }
}
