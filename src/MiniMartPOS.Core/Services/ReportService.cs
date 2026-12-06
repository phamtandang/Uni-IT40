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

        // Today KPIs (net of today's partial returns)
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

        var todayReturns = await db.OrderReturns.AsNoTracking()
            .Where(r => string.Compare(r.CreatedAt, todayStart) >= 0 &&
                        string.Compare(r.CreatedAt, todayEnd) <= 0)
            .Select(r => r.RefundAmount)
            .ToListAsync()
            .ConfigureAwait(false);

        var todayReturnCogsItems = await db.OrderReturnItems.AsNoTracking()
            .Where(ri => ri.OrderReturn != null &&
                         ri.OrderItem != null &&
                         string.Compare(ri.OrderReturn.CreatedAt, todayStart) >= 0 &&
                         string.Compare(ri.OrderReturn.CreatedAt, todayEnd) <= 0)
            .Select(ri => new { ri.ReturnQty, ri.OrderItem!.UnitCost })
            .ToListAsync()
            .ConfigureAwait(false);

        var todayRefunds = todayReturns.Sum();
        var todayRevenue = Math.Max(0m, todayOrders.Sum() - todayRefunds);
        var todayCogs = Math.Max(0m,
            Math.Round(todayCogsItems.Sum(i => i.Quantity * i.UnitCost) -
                       todayReturnCogsItems.Sum(ri => ri.ReturnQty * ri.UnitCost), 0, MidpointRounding.AwayFromZero));

        var todaySummary = new PeriodSummaryDto(
            OrdersCount: todayOrders.Count,
            Revenue: todayRevenue,
            Cogs: todayCogs,
            GrossProfit: todayRevenue - todayCogs,
            Refunds: todayRefunds);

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

        var periodReturnsQuery = db.OrderReturns.AsNoTracking().AsQueryable();
        var periodReturnItemsQuery = db.OrderReturnItems.AsNoTracking()
            .Where(ri => ri.OrderReturn != null && ri.OrderItem != null);

        if (fromStr is not null)
        {
            periodReturnsQuery = periodReturnsQuery.Where(r => string.Compare(r.CreatedAt, fromStr) >= 0);
            periodReturnItemsQuery = periodReturnItemsQuery.Where(ri => string.Compare(ri.OrderReturn!.CreatedAt, fromStr) >= 0);
        }
        if (toStr is not null)
        {
            periodReturnsQuery = periodReturnsQuery.Where(r => string.Compare(r.CreatedAt, toStr) <= 0);
            periodReturnItemsQuery = periodReturnItemsQuery.Where(ri => string.Compare(ri.OrderReturn!.CreatedAt, toStr) <= 0);
        }

        var periodRefunds = (await periodReturnsQuery.Select(r => r.RefundAmount).ToListAsync().ConfigureAwait(false)).Sum();
        var periodReturnItems = await periodReturnItemsQuery
            .Select(ri => new { ri.ProductId, ri.ReturnQty, ri.LineRefund, ri.OrderItem!.UnitCost })
            .ToListAsync()
            .ConfigureAwait(false);

        var grossRevenue = periodOrders.Sum(o => o.TotalAmount);
        var netRevenue = Math.Max(0m, grossRevenue - periodRefunds);
        var grossCogs = Math.Round(periodOrderItems.Sum(i => i.Quantity * i.UnitCost), 0, MidpointRounding.AwayFromZero);
        var returnedCogs = Math.Round(periodReturnItems.Sum(ri => ri.ReturnQty * ri.UnitCost), 0, MidpointRounding.AwayFromZero);
        var netCogs = Math.Max(0m, grossCogs - returnedCogs);
        var grossProfit = netRevenue - netCogs;
        var grossMarginPercent = netRevenue > 0m
            ? Math.Round(grossProfit * 100m / netRevenue, 2, MidpointRounding.AwayFromZero)
            : 0m;

        var overallSummary = new OverallSummaryDto(
            OrdersCount: periodOrders.Count,
            Revenue: netRevenue,
            AvgOrderValue: periodOrders.Count > 0
                ? Math.Round(netRevenue / periodOrders.Count, 0, MidpointRounding.AwayFromZero)
                : 0m,
            Cogs: netCogs,
            GrossProfit: grossProfit,
            GrossMarginPercent: grossMarginPercent,
            Refunds: periodRefunds);

        var paymentBreakdown = periodOrders
            .GroupBy(o => o.PaymentMethod)
            .Select(g => new PaymentBreakdownDto(
                g.Key,
                g.Count(),
                g.Sum(x => x.TotalAmount)))
            .ToList();

        var returnedByProduct = periodReturnItems
            .GroupBy(ri => ri.ProductId)
            .ToDictionary(g => g.Key, g => (Qty: g.Sum(x => x.ReturnQty), Refund: g.Sum(x => x.LineRefund)));

        var topProducts = periodOrderItems
            .GroupBy(i => i.ProductId)
            .Select(g =>
            {
                var first = g.First();
                var ret = returnedByProduct.GetValueOrDefault(g.Key, (Qty: 0m, Refund: 0m));
                var netQty = Math.Max(0m, InventoryBatchHelper.RoundQty(g.Sum(x => x.Quantity) - ret.Qty));
                var netProdRev = Math.Max(0m, g.Sum(x => x.LineTotal) - ret.Refund);
                return new TopProductDto(
                    ProductId: g.Key,
                    ProductName: first.ProductName,
                    Sku: first.Product?.Sku ?? string.Empty,
                    Unit: first.Product?.Unit ?? string.Empty,
                    TotalQty: netQty,
                    TotalRevenue: netProdRev);
            })
            .Where(x => x.TotalQty > 0m)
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
