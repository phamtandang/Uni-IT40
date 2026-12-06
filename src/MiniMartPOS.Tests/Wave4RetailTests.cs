using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Export;
using MiniMartPOS.Core.Security;
using Xunit;

namespace MiniMartPOS.Tests;

public sealed class Wave4RetailTests
{
    [Fact]
    public async Task TC50_DecimalQuantities_WeightedFoodSaleReceiptCheckAndIssue()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var freshPork = await ctx.Products.CreateAsync(new CreateProductRequest(
            CategoryId: 3,
            Sku: "TP-KG01",
            Barcode: "2000001000011",
            Name: "Thịt heo sạch VietGAP",
            Unit: "kg",
            CostPrice: 120_000m,
            SalePrice: 160_000m,
            StockQty: 5.5m,
            MinStock: 1.5m));

        Assert.Equal(5.5m, freshPork.StockQty);

        // Sell 0.75 kg + 0.5 kg = 1.25 kg -> 200,000 VND, remaining 4.25 kg
        var sale = await ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
            null, 0m, PaymentMethod.CASH, 200_000m, "Cân lẻ 1.25 kg",
            [new(freshPork.Id, 0.75m), new(freshPork.Id, 0.5m)]));
        Assert.Equal(1.25m, Assert.Single(sale.Order.Items).Quantity);
        Assert.Equal(200_000m, sale.Order.TotalAmount);

        var afterSale = await ctx.Products.FindByBarcodeOrSkuAsync("TP-KG01");
        Assert.Equal(4.25m, afterSale.StockQty);

        // Receive 2.25 kg -> 6.5 kg
        await ctx.Inventory.CreateReceiptAsync(new CreateStockReceiptRequest(
            "Trại heo sạch Đà Nẵng", "Nhập sáng", [new(freshPork.Id, 2.25m, 120_000m)]));
        Assert.Equal(6.5m, (await ctx.Products.FindByBarcodeOrSkuAsync("TP-KG01")).StockQty);

        // Stock check 6.25 kg (diff -0.25 kg)
        var check = await ctx.Inventory.CreateStockCheckAsync(new CreateStockCheckRequest(
            "Kiểm hao hụt thịt tươi", [new(freshPork.Id, 6.25m, "Hao hụt nước")]));
        Assert.Equal(-0.25m, Assert.Single(check.Items).DiffQty);

        // Issue 0.25 kg -> 6.0 kg
        await ctx.Inventory.CreateStockIssueAsync(new CreateStockIssueRequest(
            StockIssueType.EXPIRED, "Hủy cuối ngày", [new(freshPork.Id, 0.25m, "Quá hạn trong ngày")]));
        Assert.Equal(6.0m, (await ctx.Products.FindByBarcodeOrSkuAsync("TP-KG01")).StockQty);
    }

    [Fact]
    public async Task TC51_MultiUnitConversion_AddUnitScanBarcodeAndDeductBaseUnits()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001"); // StockQty = 120 Chai
        var initialStock = lavie.StockQty;

        // Add "Lốc (6 chai)" with unique unit barcode
        var packUnit = await ctx.Products.AddUnitAsync(lavie.Id, new SaveProductUnitRequest(
            UnitName: "Lốc (6 chai)",
            ConversionFactor: 6m,
            UnitBarcode: "8935049500112-L06",
            UnitSalePrice: 28_000m));

        Assert.Equal(6m, packUnit.ConversionFactor);

        // Scan by UnitBarcode -> returns product + matched unit
        var scan = await ctx.Products.FindByBarcodeWithUnitAsync("8935049500112-L06");
        Assert.Equal(lavie.Id, scan.Product.Id);
        Assert.NotNull(scan.MatchedUnit);
        Assert.Equal(packUnit.Id, scan.MatchedUnit!.Id);

        // Sell 2 Lốc -> deducts 12 base Chai from StockQty, TotalAmount = 56,000 VND
        var order = await ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
            null, 0m, PaymentMethod.CASH, 60_000m, "Bán theo Lốc",
            [new CreateOrderItemInput(lavie.Id, 2m, packUnit.Id)]));

        var line = Assert.Single(order.Order.Items);
        Assert.Equal("Lốc (6 chai)", line.UnitName);
        Assert.Equal(6m, line.ConversionFactor);
        Assert.Equal(56_000m, order.Order.TotalAmount);
        Assert.Equal(initialStock - 12m, (await ctx.Products.FindByBarcodeOrSkuAsync("DU001")).StockQty);

        // Cancel order restores full 12 base Chai
        await ctx.Orders.CancelOrderAsync(order.Order.Id, "Đổi ý");
        Assert.Equal(initialStock, (await ctx.Products.FindByBarcodeOrSkuAsync("DU001")).StockQty);

        // Delete added unit cleanly
        await ctx.Products.DeleteUnitAsync(packUnit.Id);
        var remainingUnits = await ctx.Products.GetUnitsAsync(lavie.Id);
        Assert.DoesNotContain(remainingUnits, u => u.Id == packUnit.Id);
    }

    [Fact]
    public async Task TC52_FefoBatchTracking_DeductsEarliestExpiryFirstAndListsExpiring()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var yogurt = await ctx.Products.CreateAsync(new CreateProductRequest(
            2, "SU-FEFO", null, "Sữa chua uống Yakult", "Lốc", 20_000m, 26_000m, StockQty: 0m, MinStock: 5m));

        var today = VietnamClock.Now.Date;
        // Receive Batch B (later expiry +60d) first, then Batch A (earlier expiry +10d)
        await ctx.Inventory.CreateReceiptAsync(new CreateStockReceiptRequest(
            "NCC Sữa", "Nhập lô xa hạn",
            [new CreateStockReceiptItemInput(yogurt.Id, 10m, 20_000m, "LO-XA", today.AddDays(60))]));
        await ctx.Inventory.CreateReceiptAsync(new CreateStockReceiptRequest(
            "NCC Sữa", "Nhập lô cận hạn",
            [new CreateStockReceiptItemInput(yogurt.Id, 5m, 20_000m, "LO-CAN", today.AddDays(10))]));

        // Expiring within 30 days must include LO-CAN (and NOT LO-XA)
        var expiring = await ctx.Inventory.GetExpiringBatchesAsync(30);
        Assert.Contains(expiring, b => b.BatchCode == "LO-CAN" && b.RemainingQty == 5m);
        Assert.DoesNotContain(expiring, b => b.BatchCode == "LO-XA");

        // Sell 7 Lốc -> FEFO must drain LO-CAN (5 -> 0) first, then take 2 from LO-XA (10 -> 8)
        var order = await ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
            null, 0m, PaymentMethod.CASH, 200_000m, "FEFO sale", [new(yogurt.Id, 7m)]));

        await using (var db = ctx.CreateDbContext())
        {
            var loCan = await db.ProductBatches.FirstAsync(b => b.BatchCode == "LO-CAN");
            var loXa = await db.ProductBatches.FirstAsync(b => b.BatchCode == "LO-XA");
            Assert.Equal(0m, loCan.RemainingQty);
            Assert.Equal(8m, loXa.RemainingQty);
        }

        // Cancel order restores 7 into latest batch (LO-XA -> 15)
        await ctx.Orders.CancelOrderAsync(order.Order.Id, "Hoàn FEFO");
        await using (var db = ctx.CreateDbContext())
        {
            var loXa = await db.ProductBatches.FirstAsync(b => b.BatchCode == "LO-XA");
            Assert.Equal(15m, loXa.RemainingQty);
        }
    }

    [Fact]
    public async Task TC53_CashShift_OpenLinkPosCloseAndComputeVariance()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        Assert.Null(await ctx.Shifts.GetCurrentOpenShiftAsync());

        // Open shift with 1,000,000 VND
        var opened = await ctx.Shifts.OpenShiftAsync(new OpenShiftRequest(1_000_000m, "Mở ca sáng"));
        Assert.StartsWith("CA-", opened.ShiftCode);
        Assert.Equal(ShiftStatus.OPEN, opened.Status);

        // Opening a second concurrent shift must throw 409
        var dupEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Shifts.OpenShiftAsync(new OpenShiftRequest(500_000m)));
        Assert.Equal(409, dupEx.StatusCode);

        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001"); // 5,000 VND
        // 1 CASH order (50,000), 1 TRANSFER order (100,000)
        var cashOrder = await ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
            null, 0m, PaymentMethod.CASH, 50_000m, "", [new(lavie.Id, 10m)]));
        var transferOrder = await ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
            null, 0m, PaymentMethod.TRANSFER, null, "", [new(lavie.Id, 20m)]));

        Assert.Equal(opened.Id, cashOrder.Order.CashShiftId);
        Assert.Equal(opened.Id, transferOrder.Order.CashShiftId);

        // 1 CASH partial return of 2 Lavie (10,000 VND refund)
        await ctx.Orders.CreatePartialReturnAsync(new CreateOrderReturnRequest(
            cashOrder.Order.Id, PaymentMethod.CASH, "Hoàn 2 chai",
            [new(cashOrder.Order.Items[0].Id, 2m)]));

        // Live open shift summary: ExpectedCash = 1,000,000 + 50,000 - 10,000 = 1,040,000
        var live = await ctx.Shifts.GetCurrentOpenShiftAsync();
        Assert.NotNull(live);
        Assert.Equal(50_000m, live!.TotalCashSales);
        Assert.Equal(100_000m, live.TotalNonCashSales);
        Assert.Equal(10_000m, live.TotalCashRefunds);
        Assert.Equal(1_040_000m, live.ExpectedCash);
        Assert.Equal(2, live.OrderCount);

        // Close shift with actual cash 1,035,000 -> variance -5,000
        var closed = await ctx.Shifts.CloseShiftAsync(new CloseShiftRequest(1_035_000m, "Thiếu 5k tiền lẻ"));
        Assert.Equal(ShiftStatus.CLOSED, closed.Status);
        Assert.Equal(1_040_000m, closed.ExpectedCash);
        Assert.Equal(1_035_000m, closed.ActualCash);
        Assert.Equal(-5_000m, closed.VarianceCash);
        Assert.Null(await ctx.Shifts.GetCurrentOpenShiftAsync());

        var history = await ctx.Shifts.GetShiftHistoryAsync();
        Assert.Contains(history, s => s.Id == closed.Id);
    }

    [Fact]
    public async Task TC54_LoyaltyPointRedemption_LedgerAndFullCancelReversal()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001"); // 5,000 VND
        var cust = Assert.Single(await ctx.Customers.GetCustomersAsync("0912345678"));
        var initialPoints = cust.Points; // 35

        // Over-redeeming > customer.Points -> 400
        var overPtsEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
                cust.Id, 0m, PaymentMethod.CASH, 50_000m, "", [new(lavie.Id, 10m)], PointsToRedeem: initialPoints + 1)));
        Assert.Equal(400, overPtsEx.StatusCode);

        // Redeeming value > subtotal -> 400
        var overSubEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
                cust.Id, 0m, PaymentMethod.CASH, 50_000m, "", [new(lavie.Id, 2m)], PointsToRedeem: 20)));
        Assert.Equal(400, overSubEx.StatusCode);

        // Valid redeem: 10 pts (-10,000) on 50,000 subtotal -> 40,000 payable -> earns 4 pts -> net 35 - 10 + 4 = 29
        var res = await ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
            cust.Id, 0m, PaymentMethod.CASH, 50_000m, "Đổi điểm", [new(lavie.Id, 10m)], PointsToRedeem: 10));
        Assert.Equal(10, res.Order.PointsRedeemed);
        Assert.Equal(10_000m, res.Order.PointsDiscountAmount);
        Assert.Equal(40_000m, res.Order.TotalAmount);
        Assert.Equal(4, res.PointsEarned);

        var midCust = Assert.Single(await ctx.Customers.GetCustomersAsync("0912345678"));
        Assert.Equal(initialPoints - 10 + 4, midCust.Points);

        var ledger = await ctx.Customers.GetPointHistoryAsync(cust.Id);
        Assert.Contains(ledger, t => t.OrderId == res.Order.Id && t.Type == PointTransactionType.REDEEM && t.PointsDelta == -10);
        Assert.Contains(ledger, t => t.OrderId == res.Order.Id && t.Type == PointTransactionType.EARN && t.PointsDelta == 4);

        // Cancel order reverses BOTH earn (-4) and redeem (+10) -> restores exact initialPoints (35)
        await ctx.Orders.CancelOrderAsync(res.Order.Id, "Hoàn toàn bộ điểm");
        var afterCancelCust = Assert.Single(await ctx.Customers.GetCustomersAsync("0912345678"));
        Assert.Equal(initialPoints, afterCancelCust.Points);

        var ledgerAfter = await ctx.Customers.GetPointHistoryAsync(cust.Id);
        Assert.Contains(ledgerAfter, t => t.OrderId == res.Order.Id && t.Type == PointTransactionType.REFUND_EARN && t.PointsDelta == -4);
        Assert.Contains(ledgerAfter, t => t.OrderId == res.Order.Id && t.Type == PointTransactionType.REFUND_REDEEM && t.PointsDelta == 10);
    }

    [Fact]
    public async Task TC55_PartialOrderReturn_RestoresStockClawsBackPointsUpdatesReportAndBlocksOverReturn()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var initialReport = await ctx.Reports.GetSummaryAsync();
        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001"); // Cost 3,500 / Sale 5,000
        var cust = Assert.Single(await ctx.Customers.GetCustomersAsync("0987654321"));
        var initialPoints = cust.Points;

        // Buy 10 Lavie (50,000 VND, earns 5 points)
        var created = await ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
            cust.Id, 0m, PaymentMethod.CASH, 50_000m, "", [new(lavie.Id, 10m)]));
        Assert.Equal(5, created.PointsEarned);

        // Partial return of 4 Lavie (20,000 VND refund, 14,000 COGS restored, 2 points clawed back)
        var ret = await ctx.Orders.CreatePartialReturnAsync(new CreateOrderReturnRequest(
            created.Order.Id, PaymentMethod.CASH, "Khách trả lại 4 chai dư",
            [new(created.Order.Items[0].Id, 4m)]));

        Assert.StartsWith("TH", ret.ReturnCode);
        Assert.Equal(20_000m, ret.RefundAmount);
        Assert.Equal(lavie.StockQty - 6m, (await ctx.Products.FindByBarcodeOrSkuAsync("DU001")).StockQty);

        var afterCust = Assert.Single(await ctx.Customers.GetCustomersAsync("0987654321"));
        Assert.Equal(initialPoints + 5 - 2, afterCust.Points);

        // Net Report reflects +30,000 net revenue (+50k - 20k) and +21,000 net COGS (+35k - 14k)
        var reportAfter = await ctx.Reports.GetSummaryAsync();
        Assert.Equal(initialReport.TotalRevenue + 30_000m, reportAfter.TotalRevenue);
        Assert.Equal(initialReport.TotalCogs + 21_000m, reportAfter.TotalCogs);
        Assert.Equal(20_000m, reportAfter.TotalRefunds);

        // Over-return (7 > remaining 6) -> 400
        var overEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Orders.CreatePartialReturnAsync(new CreateOrderReturnRequest(
                created.Order.Id, PaymentMethod.CASH, "Trả quá SL",
                [new(created.Order.Items[0].Id, 7m)])));
        Assert.Equal(400, overEx.StatusCode);

        // Full cancel after partial return -> 409
        var cancelEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Orders.CancelOrderAsync(created.Order.Id, "Thử hủy toàn bộ"));
        Assert.Equal(409, cancelEx.StatusCode);
    }

    [Fact]
    public async Task TC56_SupplierMaster_CrudValidationToggleAndLinkToWarehouseDocuments()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thukho1", "123456");

        var initial = await ctx.Suppliers.GetAllAsync();
        Assert.True(initial.Count >= 3);

        // Invalid VN phone -> 400
        var badPhone = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Suppliers.CreateAsync(new SaveSupplierRequest("NCC99", "Test", "12345", "Đà Nẵng")));
        Assert.Equal(400, badPhone.StatusCode);

        // Create & reject duplicate code
        var created = await ctx.Suppliers.CreateAsync(new SaveSupplierRequest(
            "NCC099", "NPP Đồ uống Miền Trung", "0905888999", "100 Lê Duẩn, Đà Nẵng", "0401112223", "Giao sáng"));
        var dup = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Suppliers.CreateAsync(new SaveSupplierRequest("ncc099", "Trùng mã", "0905777888", "Đà Nẵng")));
        Assert.Equal(409, dup.StatusCode);

        // Update & ToggleActive
        var updated = await ctx.Suppliers.UpdateAsync(created.Id, new SaveSupplierRequest(
            "NCC099", "NPP Đồ uống Miền Trung (Updated)", "0905888999", "102 Lê Duẩn, Đà Nẵng"));
        Assert.Equal("NPP Đồ uống Miền Trung (Updated)", updated.Name);

        var inactive = await ctx.Suppliers.ToggleActiveAsync(created.Id);
        Assert.False(inactive.IsActive);
        var activeAgain = await ctx.Suppliers.ToggleActiveAsync(created.Id);
        Assert.True(activeAgain.IsActive);

        // Link SupplierId to BM02 without repeating SupplierName -> auto-resolved
        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001");
        var po = await ctx.Inventory.CreatePurchaseOrderAsync(new CreatePurchaseOrderRequest(
            "", "2026-12-20", "Đặt từ NCC mới", [new(lavie.Id, 10m, 3500m)], SupplierId: created.Id));
        Assert.Equal(created.Id, po.SupplierId);
        Assert.Equal("NPP Đồ uống Miền Trung (Updated)", po.SupplierName);
    }

    [Fact]
    public async Task TC57_AuditLog_RecordsSensitiveOperationsAndEnforcesAdminRead()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001");
        // Trigger PRICE_CHANGE
        await ctx.Products.UpdateAsync(lavie.Id, new UpdateProductRequest(SalePrice: 5500m));
        // Trigger SHIFT_OPEN & SHIFT_CLOSE
        await ctx.Shifts.OpenShiftAsync(new OpenShiftRequest(500_000m));
        await ctx.Shifts.CloseShiftAsync(new CloseShiftRequest(500_000m));
        // Trigger STOCK_ISSUE
        await ctx.Inventory.CreateStockIssueAsync(new CreateStockIssueRequest(
            StockIssueType.INTERNAL, "Dùng nội bộ", [new(lavie.Id, 1m, "Nội bộ")]));

        var allLogs = await ctx.AuditLogs.GetLogsAsync();
        Assert.Contains(allLogs, l => l.Action == "PRICE_CHANGE" && l.EntityId == "DU001");
        Assert.Contains(allLogs, l => l.Action == "SHIFT_OPEN");
        Assert.Contains(allLogs, l => l.Action == "SHIFT_CLOSE");
        Assert.Contains(allLogs, l => l.Action == "STOCK_ISSUE");

        var priceOnly = await ctx.AuditLogs.GetLogsAsync(action: "PRICE_CHANGE");
        Assert.All(priceOnly, l => Assert.Equal("PRICE_CHANGE", l.Action));

        // Cashier cannot view AuditLog -> 403
        await ctx.Auth.LoginAsync("thungan1", "123456");
        var forbid = await Assert.ThrowsAsync<AppException>(() => ctx.AuditLogs.GetLogsAsync());
        Assert.Equal(403, forbid.StatusCode);
    }

    [Fact]
    public async Task TC58_DocumentExportHelper_ExportsS1HkdRevenueBookPerTT88()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var store = (await ctx.StoreSettings.GetAsync()).ToStoreInfo();
        var orders = await ctx.Orders.GetOrdersAsync(OrderStatus.COMPLETED);
        var firstOrder = orders[0];
        var ret = await ctx.Orders.CreatePartialReturnAsync(new CreateOrderReturnRequest(
            firstOrder.Id, PaymentMethod.CASH, "Trả 1 món kiểm tra S1-HKD",
            [new(firstOrder.Items[0].Id, 1m)]));
        var returns = await ctx.Orders.GetOrderReturnsAsync();

        var html = DocumentExportHelper.ExportHkdRevenueBookHtml(orders, returns, null, null, store);
        var csv = DocumentExportHelper.ExportHkdRevenueBookCsv(orders, returns);

        Assert.Contains("S1-HKD", html);
        Assert.Contains("88/2021/TT-BTC", html);
        Assert.Contains("2K-MINISHOP AND FOOD", html);
        Assert.Contains(firstOrder.OrderCode, html);
        Assert.Contains(ret.ReturnCode, html);
        Assert.Contains(firstOrder.OrderCode, csv);
        Assert.Contains(ret.ReturnCode, csv);
    }

    [Fact]
    public void TC59_PasswordHasher_Default600kOwaspIterationsAndMalformedHashValidation()
    {
        Assert.Equal(600_000, PasswordHasher.DefaultIterations);

        var prev = PasswordHasher.Iterations;
        try
        {
            PasswordHasher.Iterations = PasswordHasher.DefaultIterations;
            var hash = PasswordHasher.HashPassword("OwaspStrong#2026");

            Assert.StartsWith("v2:600000:", hash);
            Assert.True(PasswordHasher.VerifyPassword("OwaspStrong#2026", hash));
            Assert.False(PasswordHasher.VerifyPassword("wrong", hash));
            Assert.False(PasswordHasher.VerifyPassword("OwaspStrong#2026", "v2:600000:abcd:ef01"));
            Assert.False(PasswordHasher.VerifyPassword("OwaspStrong#2026", "v2:999:00112233445566778899aabbccddeeff:00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff"));
        }
        finally
        {
            PasswordHasher.Iterations = prev;
        }
    }

    [Fact]
    public async Task TC70_SequentialPartialReturnsCumulativeClawback_AndSameSecondShiftHandoverNoDoubleCount()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001"); // 5,000 VND
        var cust = Assert.Single(await ctx.Customers.GetCustomersAsync("0987654321"));
        var startPoints = cust.Points;

        // Open Shift 1, buy 3 Lavie (15,000 VND -> earns 1 point)
        var shift1 = await ctx.Shifts.OpenShiftAsync(new OpenShiftRequest(1_000_000m, "Ca 1"));
        var order = await ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
            cust.Id, 0m, PaymentMethod.CASH, 20_000m, "Mua 3 chai", [new(lavie.Id, 3m)]));
        Assert.Equal(1, order.PointsEarned);

        var itemId = order.Order.Items[0].Id;
        // Return 1 chai (5k / 15k -> 0 pt), 1 chai (10k / 15k -> 0 pt), 1 chai (15k / 15k -> cumulative 1 pt clawed back)
        await ctx.Orders.CreatePartialReturnAsync(new CreateOrderReturnRequest(order.Order.Id, PaymentMethod.CASH, "Trả lần 1", [new(itemId, 1m)]));
        await ctx.Orders.CreatePartialReturnAsync(new CreateOrderReturnRequest(order.Order.Id, PaymentMethod.CASH, "Trả lần 2", [new(itemId, 1m)]));
        await ctx.Orders.CreatePartialReturnAsync(new CreateOrderReturnRequest(order.Order.Id, PaymentMethod.CASH, "Trả lần 3", [new(itemId, 1m)]));

        var afterCust = Assert.Single(await ctx.Customers.GetCustomersAsync("0987654321"));
        Assert.Equal(startPoints, afterCust.Points);

        // Close Shift 1 (ExpectedCash = 1,000,000 + 15,000 - 15,000 = 1,000,000)
        var closed1 = await ctx.Shifts.CloseShiftAsync(new CloseShiftRequest(1_000_000m, "Chốt ca 1", shift1.Id));
        Assert.Equal(15_000m, closed1.TotalCashRefunds);
        Assert.Equal(1_000_000m, closed1.ExpectedCash);

        // Immediately open Shift 2 (potentially same second): must NOT double-count Shift 1's cash refunds
        var shift2 = await ctx.Shifts.OpenShiftAsync(new OpenShiftRequest(500_000m, "Ca 2"));
        var live2 = await ctx.Shifts.GetCurrentOpenShiftAsync();
        Assert.NotNull(live2);
        Assert.Equal(0m, live2!.TotalCashRefunds);
        Assert.Equal(500_000m, live2.ExpectedCash);
        await ctx.Shifts.CloseShiftAsync(new CloseShiftRequest(500_000m, "Chốt ca 2", shift2.Id));
    }
}
