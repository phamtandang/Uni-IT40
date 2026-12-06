using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;
using Xunit;

namespace MiniMartPOS.Tests;

public sealed class InventoryAndReportTests
{
    [Fact]
    public async Task TC15_TC16_CreateStockReceipt_IncreasesStockUpdatesWeightedAverageCostAndAppearsInHistory()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thukho1", "123456");

        var choco = await ctx.Products.FindByBarcodeOrSkuAsync("BK003"); // StockQty=3, CostPrice=44,000
        var receipt = await ctx.Inventory.CreateReceiptAsync(new CreateStockReceiptRequest(
            SupplierName: "Nhà phân phối Orion Đà Nẵng",
            Note: "Nhập bổ sung ChocoPie",
            Items: [new CreateStockReceiptItemInput(choco.Id, 20, 43000m)]));

        Assert.StartsWith("PN", receipt.ReceiptCode);
        Assert.Equal(860000m, receipt.TotalCost);

        var updated = await ctx.Products.FindByBarcodeOrSkuAsync("BK003");
        Assert.Equal(choco.StockQty + 20, updated.StockQty);
        // Moving weighted average: (3 * 44,000 + 20 * 43,000) / 23 = 992,000 / 23 = 43,130.43 -> 43,130
        Assert.Equal(43130m, updated.CostPrice);

        var history = await ctx.Inventory.GetReceiptsAsync();
        Assert.Contains(history, r => r.Id == receipt.Id);
    }

    [Fact]
    public async Task TC22_CreateStockCheck_RequiresAccountableApprovalAndComputesDiffAndBalancesStock()
    {
        await using var ctx = new TestContext();

        // Warehouse staff (RACI = R) cannot finalize balance directly -> 403
        await ctx.Auth.LoginAsync("thukho1", "123456");
        var tra = await ctx.Products.FindByBarcodeOrSkuAsync("DU002");
        var forbidEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Inventory.CreateStockCheckAsync(new CreateStockCheckRequest(
                Note: "Thủ kho tự cân bằng",
                Items: [new CreateStockCheckItemInput(tra.Id, 63, "Hao hụt kiểm kê")])));
        Assert.Equal(403, forbidEx.StatusCode);

        // Manager / Admin (RACI = A) approves & balances stock check -> succeeds
        await ctx.Auth.LoginAsync("admin", "admin123");
        var check = await ctx.Inventory.CreateStockCheckAsync(new CreateStockCheckRequest(
            Note: "Kiểm kê cuối ngày",
            Items: [new CreateStockCheckItemInput(tra.Id, 63, "Hao hụt kiểm kê")]));

        var item = Assert.Single(check.Items);
        Assert.Equal(tra.StockQty, item.SystemQty);
        Assert.Equal(63, item.ActualQty);
        Assert.Equal(63 - tra.StockQty, item.DiffQty);

        var after = await ctx.Products.FindByBarcodeOrSkuAsync("DU002");
        Assert.Equal(63, after.StockQty);
    }

    [Fact]
    public async Task TC23_CreateStockIssue_DeductsValidAndRejectsOverStock()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thukho1", "123456");

        var suaChua = await ctx.Products.FindByBarcodeOrSkuAsync("SU003"); // StockQty = 4
        var issue = await ctx.Inventory.CreateStockIssueAsync(new CreateStockIssueRequest(
            IssueType: StockIssueType.EXPIRED,
            Note: "Hủy cận date",
            Items: [new CreateStockIssueItemInput(suaChua.Id, 1)]));

        Assert.StartsWith("PX", issue.IssueCode);
        var after = await ctx.Products.FindByBarcodeOrSkuAsync("SU003");
        Assert.Equal(suaChua.StockQty - 1, after.StockQty);

        var overEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Inventory.CreateStockIssueAsync(new CreateStockIssueRequest(
                StockIssueType.DAMAGED, "Xuất vượt tồn", [new(suaChua.Id, 999)])));
        Assert.Equal(409, overEx.StatusCode);
    }

    [Fact]
    public async Task TC18_GetSummary_ReturnsAccurateRevenueTopProductsAndLowStock()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var summary = await ctx.Reports.GetSummaryAsync();

        Assert.Equal(3, summary.Today.OrdersCount);
        Assert.True(summary.Today.Revenue > 0);
        Assert.Equal(3, summary.Overall.OrdersCount);
        Assert.Equal(19, summary.Inventory.TotalActiveProducts);
        Assert.True(summary.Inventory.LowStockCount >= 4);
        Assert.NotEmpty(summary.PaymentBreakdown);
        Assert.NotEmpty(summary.TopProducts);
        Assert.NotEmpty(summary.LowStockProducts);
    }

    [Fact]
    public async Task TC33_CreateStockReceipt_MergesDuplicateItemsComputesWeightedAvgAndRejectsInactiveProduct()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thukho1", "123456");

        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001"); // StockQty=120, CostPrice=3,500
        var receipt = await ctx.Inventory.CreateReceiptAsync(new CreateStockReceiptRequest(
            SupplierName: "Công ty Phân phối FMCG Đà Nẵng",
            Note: "Nhập 2 lô khác giá cùng SKU",
            Items:
            [
                new CreateStockReceiptItemInput(lavie.Id, 40, 4000m),
                new CreateStockReceiptItemInput(lavie.Id, 40, 5000m)
            ]));

        // Merged into 1 line: Qty = 80, LineTotal = 360,000, WeightedUnitCost = 4,500
        var line = Assert.Single(receipt.Items);
        Assert.Equal(80, line.Quantity);
        Assert.Equal(4500m, line.UnitCost);
        Assert.Equal(360000m, line.LineTotal);

        // New moving weighted average: (120 * 3,500 + 360,000) / 200 = 780,000 / 200 = 3,900
        var afterLavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001");
        Assert.Equal(200, afterLavie.StockQty);
        Assert.Equal(3900m, afterLavie.CostPrice);

        // Receiving into a soft-deleted (inactive) product must fail with 400
        var inactive = await ctx.Products.FindByBarcodeOrSkuAsync("GD002");
        await ctx.Products.SoftDeleteAsync(inactive.Id);

        var inactiveEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Inventory.CreateReceiptAsync(new CreateStockReceiptRequest(
                SupplierName: "NCC Test",
                Note: "Nhập hàng ngừng bán",
                Items: [new CreateStockReceiptItemInput(inactive.Id, 5, 18000m)])));
        Assert.Equal(400, inactiveEx.StatusCode);
    }

    [Fact]
    public async Task TC34_CreateStockCheck_RejectsDuplicateProductLines()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001");
        var dupEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Inventory.CreateStockCheckAsync(new CreateStockCheckRequest(
                Note: "Kiểm kê trùng sản phẩm",
                Items:
                [
                    new CreateStockCheckItemInput(lavie.Id, 118, "Kệ 1"),
                    new CreateStockCheckItemInput(lavie.Id, 115, "Kệ 2")
                ])));
        Assert.Equal(400, dupEx.StatusCode);
    }

    [Fact]
    public async Task TC41_PurchaseOrder_Bm02_Lifecycle_AndAutoReceivedOnBm03()
    {
        await using var ctx = new TestContext();

        // Warehouse creates BM02 Purchase Order (DRAFT)
        await ctx.Auth.LoginAsync("thukho1", "123456");
        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001");
        var po = await ctx.Inventory.CreatePurchaseOrderAsync(new CreatePurchaseOrderRequest(
            SupplierName: "NCC Lavie Miền Trung",
            ExpectedDeliveryDate: "2026-12-10",
            Note: "Bổ sung nước khoáng cuối tuần",
            Items: [new CreatePurchaseOrderItemInput(lavie.Id, 24, 3400m)]));

        Assert.StartsWith("DN", po.OrderCode);
        Assert.Equal(PurchaseOrderStatus.DRAFT, po.Status);
        Assert.Equal(24 * 3400m, po.TotalEstimatedAmount);

        // Warehouse (R) cannot approve PO (requires A) -> 403
        var forbidApprove = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Inventory.UpdatePurchaseOrderStatusAsync(po.Id, PurchaseOrderStatus.APPROVED));
        Assert.Equal(403, forbidApprove.StatusCode);

        // Admin (A) approves PO -> APPROVED
        await ctx.Auth.LoginAsync("admin", "admin123");
        var approved = await ctx.Inventory.UpdatePurchaseOrderStatusAsync(po.Id, PurchaseOrderStatus.APPROVED);
        Assert.Equal(PurchaseOrderStatus.APPROVED, approved.Status);

        // Warehouse creates BM03 Receipt referencing PO -> auto-updates PO status to RECEIVED
        await ctx.Auth.LoginAsync("thukho1", "123456");
        var receipt = await ctx.Inventory.CreateReceiptAsync(new CreateStockReceiptRequest(
            SupplierName: "NCC Lavie Miền Trung",
            Note: "Nhập theo đơn BM02",
            Items: [new CreateStockReceiptItemInput(lavie.Id, 24, 3400m)],
            PurchaseOrderId: po.Id));

        Assert.Equal(po.Id, receipt.PurchaseOrderId);
        Assert.Equal(po.OrderCode, receipt.PurchaseOrderCode);

        var poList = await ctx.Inventory.GetPurchaseOrdersAsync();
        var reloadedPo = poList.First(x => x.Id == po.Id);
        Assert.Equal(PurchaseOrderStatus.RECEIVED, reloadedPo.Status);

        // Re-receiving the same RECEIVED PO -> 409 Conflict
        var dupReceive = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Inventory.CreateReceiptAsync(new CreateStockReceiptRequest(
                "NCC Lavie Miền Trung", "Nhập trùng", [new(lavie.Id, 1, 3400m)], PurchaseOrderId: po.Id)));
        Assert.Equal(409, dupReceive.StatusCode);

        // Cancelled PO cannot be received -> 409 Conflict
        var po2 = await ctx.Inventory.CreatePurchaseOrderAsync(new CreatePurchaseOrderRequest(
            "NCC Hủy", null, "Đơn hủy", [new(lavie.Id, 5, 3500m)]));
        await ctx.Auth.LoginAsync("admin", "admin123");
        var cancelled = await ctx.Inventory.UpdatePurchaseOrderStatusAsync(po2.Id, PurchaseOrderStatus.CANCELLED);
        Assert.Equal(PurchaseOrderStatus.CANCELLED, cancelled.Status);

        var cancelledReceive = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Inventory.CreateReceiptAsync(new CreateStockReceiptRequest(
                "NCC Hủy", "Nhập đơn đã hủy", [new(lavie.Id, 5, 3500m)], PurchaseOrderId: po2.Id)));
        Assert.Equal(409, cancelledReceive.StatusCode);
    }

    [Fact]
    public async Task TC42_StockIssue_Bm05_SupplierAndPerLineReason_AndMultiLineRollback()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thukho1", "123456");

        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001");
        var choco = await ctx.Products.FindByBarcodeOrSkuAsync("BK003"); // StockQty = 3

        // RETURN_SUPPLIER with SupplierName and per-line Reason
        var issue = await ctx.Inventory.CreateStockIssueAsync(new CreateStockIssueRequest(
            IssueType: StockIssueType.RETURN_SUPPLIER,
            Note: "Trả hàng lỗi bao bì",
            Items: [new CreateStockIssueItemInput(lavie.Id, 2, "Rách tem nhãn")],
            SupplierName: "Công ty Phân phối FMCG Đà Nẵng"));

        Assert.Equal("Công ty Phân phối FMCG Đà Nẵng", issue.SupplierName);
        var line = Assert.Single(issue.Items);
        Assert.Equal("Rách tem nhãn", line.Reason);

        var stockBeforeRollbackTest = (await ctx.Products.FindByBarcodeOrSkuAsync("DU001")).StockQty;

        // Multi-line issue where line 2 exceeds stock -> 409 and line 1 is rolled back
        var overEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Inventory.CreateStockIssueAsync(new CreateStockIssueRequest(
                IssueType: StockIssueType.DAMAGED,
                Note: "Test rollback nhiều dòng",
                Items:
                [
                    new CreateStockIssueItemInput(lavie.Id, 5, "Vỡ chai"),
                    new CreateStockIssueItemInput(choco.Id, 99, "Vượt tồn kho")
                ])));
        Assert.Equal(409, overEx.StatusCode);

        var stockAfterRollback = (await ctx.Products.FindByBarcodeOrSkuAsync("DU001")).StockQty;
        Assert.Equal(stockBeforeRollbackTest, stockAfterRollback);
    }

    [Fact]
    public async Task TC43_ReportService_DateRangeFilter_CogsGrossProfit_AndExcludesCancelledOrders()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var initial = await ctx.Reports.GetSummaryAsync();
        Assert.True(initial.TotalRevenue > 0);
        Assert.True(initial.TotalCogs > 0);
        Assert.Equal(initial.TotalRevenue - initial.TotalCogs, initial.GrossProfit);
        Assert.True(initial.GrossMarginPercent > 0 && initial.GrossMarginPercent < 100);
        Assert.Equal(initial.TodayRevenue - initial.TodayCogs, initial.TodayGrossProfit);

        // Create and then cancel an order -> revenue, COGS & TopProducts must return to initial values
        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001"); // Cost 3,500 / Sale 5,000
        var tempOrder = await ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
            null, 0m, PaymentMethod.CASH, 50000m, "Sẽ hủy", [new(lavie.Id, 10)]));
        var midSummary = await ctx.Reports.GetSummaryAsync();
        Assert.Equal(initial.TotalRevenue + 50000m, midSummary.TotalRevenue);
        Assert.Equal(initial.TotalCogs + 35000m, midSummary.TotalCogs);
        Assert.Equal(initial.GrossProfit + 15000m, midSummary.GrossProfit);

        await ctx.Orders.CancelOrderAsync(tempOrder.Order.Id, "Hủy kiểm tra báo cáo");
        var afterCancel = await ctx.Reports.GetSummaryAsync();
        Assert.Equal(initial.TotalRevenue, afterCancel.TotalRevenue);
        Assert.Equal(initial.TotalCogs, afterCancel.TotalCogs);
        Assert.Equal(initial.TotalOrders, afterCancel.TotalOrders);

        // Future date-range filter returns 0 period orders while Today KPIs stay intact
        var futureStart = DateTime.UtcNow.AddDays(30);
        var futureSummary = await ctx.Reports.GetSummaryAsync(futureStart, futureStart.AddDays(1));
        Assert.Equal(0, futureSummary.TotalOrders);
        Assert.Equal(0m, futureSummary.TotalRevenue);
        Assert.Equal(0m, futureSummary.TotalCogs);
        Assert.Equal(initial.TodayOrders, futureSummary.TodayOrders);
        Assert.Equal(futureStart.Date, futureSummary.FromDate);

        // Invalid range fromDate > toDate -> 400
        var badRangeEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Reports.GetSummaryAsync(new DateTime(2026, 12, 10), new DateTime(2026, 12, 1)));
        Assert.Equal(400, badRangeEx.StatusCode);
    }

    [Fact]
    public async Task TC44_OrdersAndInventory_DateRangeAndPagination_FiltersCorrectly()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var ordersPage1 = await ctx.Orders.GetOrdersAsync(page: 1, pageSize: 2);
        var ordersPage2 = await ctx.Orders.GetOrdersAsync(page: 2, pageSize: 2);
        Assert.Equal(2, ordersPage1.Count);
        Assert.Single(ordersPage2);

        var futureDate = DateTime.UtcNow.AddDays(30);
        Assert.Empty(await ctx.Orders.GetOrdersAsync(fromDate: futureDate));
        Assert.Empty(await ctx.Inventory.GetPurchaseOrdersAsync(fromDate: futureDate));
        Assert.Empty(await ctx.Inventory.GetReceiptsAsync(fromDate: futureDate));
        Assert.Empty(await ctx.Inventory.GetStockChecksAsync(fromDate: futureDate));
        Assert.Empty(await ctx.Inventory.GetStockIssuesAsync(fromDate: futureDate));

        var badRange = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Inventory.GetReceiptsAsync(new DateTime(2026, 12, 20), new DateTime(2026, 12, 1)));
        Assert.Equal(400, badRange.StatusCode);
    }
}
