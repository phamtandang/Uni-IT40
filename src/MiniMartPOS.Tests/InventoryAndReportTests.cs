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
}
