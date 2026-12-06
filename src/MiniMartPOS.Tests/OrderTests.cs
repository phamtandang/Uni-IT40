using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;
using Xunit;

namespace MiniMartPOS.Tests;

public sealed class OrderTests
{
    [Fact]
    public async Task TC10_CreateCashOrder_DeductsStockCalculatesChangeAndAwardsPoints()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thungan1", "123456");

        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001");
        var initialStock = lavie.StockQty;
        var customers = await ctx.Customers.GetCustomersAsync("0912345678");
        var cust = Assert.Single(customers);
        var initialPoints = cust.Points;

        var result = await ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
            CustomerId: cust.Id,
            DiscountAmount: 2000m,
            PaymentMethod: PaymentMethod.CASH,
            AmountPaid: 50000m,
            Note: "Test POS Cash",
            Items: [new CreateOrderItemInput(lavie.Id, 4)]));

        Assert.Equal(20000m, result.Order.Subtotal);
        Assert.Equal(18000m, result.Order.TotalAmount);
        Assert.Equal(0m, result.Order.TaxAmount);
        Assert.Equal(32000m, result.Order.ChangeAmount);
        Assert.Equal(1, result.PointsEarned);

        var afterProd = await ctx.Products.FindByBarcodeOrSkuAsync("DU001");
        Assert.Equal(initialStock - 4, afterProd.StockQty);

        var afterCust = Assert.Single(await ctx.Customers.GetCustomersAsync("0912345678"));
        Assert.Equal(initialPoints + 1, afterCust.Points);
    }

    [Fact]
    public async Task TC11_CreateOrder_InsufficientStock_RollsBackEntireTransaction()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thungan1", "123456");

        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001");
        var choco = await ctx.Products.FindByBarcodeOrSkuAsync("BK003"); // StockQty = 3

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
                CustomerId: null,
                DiscountAmount: 0m,
                PaymentMethod: PaymentMethod.CASH,
                AmountPaid: 1000000m,
                Note: "",
                Items:
                [
                    new CreateOrderItemInput(lavie.Id, 2),
                    new CreateOrderItemInput(choco.Id, 99)
                ])));

        Assert.Equal(409, ex.StatusCode);

        // Verify lavie was NOT deducted because transaction rolled back
        var lavieAfter = await ctx.Products.FindByBarcodeOrSkuAsync("DU001");
        Assert.Equal(lavie.StockQty, lavieAfter.StockQty);
    }

    [Fact]
    public async Task TC12_TC13_TC14_CancelOrder_RbacAndRestoreStockAndBlockDoubleCancel()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thungan1", "123456");

        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001");
        var created = await ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
            null, 0, PaymentMethod.CASH, 20000m, "", [new(lavie.Id, 3)]));

        var forbiddenEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Orders.CancelOrderAsync(created.Order.Id));
        Assert.Equal(403, forbiddenEx.StatusCode);

        await ctx.Auth.LoginAsync("admin", "admin123");
        var cancelled = await ctx.Orders.CancelOrderAsync(created.Order.Id);
        Assert.Equal(OrderStatus.CANCELLED, cancelled.Status);

        var restored = await ctx.Products.FindByBarcodeOrSkuAsync("DU001");
        Assert.Equal(lavie.StockQty, restored.StockQty);

        var doubleCancel = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Orders.CancelOrderAsync(created.Order.Id));
        Assert.Equal(409, doubleCancel.StatusCode);
    }

    [Fact]
    public async Task TC17_TC21_CreateCustomerAndMomoOrderWithQrPayload()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thungan1", "123456");

        var cust = await ctx.Customers.CreateAsync("Trần Bảo Ngọc", "0919888777");
        Assert.Equal("0919888777", cust.Phone);

        var dupPhone = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Customers.CreateAsync("Khác", "0919888777"));
        Assert.Equal(409, dupPhone.StatusCode);

        var prod = await ctx.Products.FindByBarcodeOrSkuAsync("DU002");
        var res = await ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
            cust.Id, 0m, PaymentMethod.MOMO, null, "QR MoMo", [new(prod.Id, 2)]));

        Assert.Equal(PaymentMethod.MOMO, res.Order.PaymentMethod);
        Assert.Equal(0m, res.Order.TaxAmount);
        Assert.Equal(0m, res.Order.ChangeAmount);

        var qrPayload = QrPayloadBuilder.BuildPayload(QrPaymentMode.Momo, res.Order.OrderCode, res.Order.TotalAmount);
        Assert.Contains("0903456789", qrPayload);
        Assert.Contains($"TT {res.Order.OrderCode}", qrPayload);
    }

    [Fact]
    public async Task TC31_QrPayloadBuilder_GeneratesValidEmvCoNapas247VietQrWithCrc16()
    {
        // Standard CRC-16/CCITT-FALSE verification vector ("123456789" -> 0x29B1)
        Assert.Equal("29B1", QrPayloadBuilder.ComputeCrc16CcittFalse("123456789"));

        // Verify updated HKD store configuration
        Assert.Equal("Hộ Kinh Doanh (HKD)", StoreConfig.Default.BusinessType);
        Assert.Equal("970422", StoreConfig.Default.BankBin);
        Assert.Equal("0903456789", StoreConfig.Default.Hotline);
        Assert.Equal("0903456789", StoreConfig.Default.PaymentAccounts.BankAccount);

        // Build VietQR EMVCo TLV payload
        var payload = QrPayloadBuilder.BuildPayload(QrPaymentMode.Bank, "HD20261206-0001", 150_000m);

        Assert.StartsWith("000201010212", payload);
        Assert.Contains("38540010A00000072701240006970422011009034567890208QRIBFTTA", payload);
        Assert.Contains("5303704", payload);
        Assert.Contains("5406150000", payload);
        Assert.Contains("5802VN", payload);
        Assert.Contains("62220818TT HD20261206-0001", payload);

        // Verify trailing 6304 + 4-hex CRC-16/CCITT-FALSE
        var bodyWithoutCrc = payload[..^4];
        var embeddedCrc = payload[^4..];
        Assert.EndsWith("6304", bodyWithoutCrc);
        Assert.Equal(QrPayloadBuilder.ComputeCrc16CcittFalse(bodyWithoutCrc), embeddedCrc);

        Assert.Equal(string.Empty, QrPayloadBuilder.BuildPayload(QrPaymentMode.None, "HD20261206-0001", 150_000m));
    }

    [Fact]
    public async Task TC32_CancelOrder_WithCustomer_DeductsAwardedPointsAndRejectsFractionalDiscount()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thungan1", "123456");

        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001"); // 5,000 VND
        var cust = Assert.Single(await ctx.Customers.GetCustomersAsync("0912345678"));
        var initialPoints = cust.Points;

        // Fractional discount must be rejected (400)
        var fracEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
                cust.Id, 100.5m, PaymentMethod.CASH, 50000m, "", [new(lavie.Id, 5)])));
        Assert.Equal(400, fracEx.StatusCode);

        // Create order worth 25,000 VND -> awards 2 points
        var created = await ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
            cust.Id, 0m, PaymentMethod.CASH, 30000m, "Test deduct points", [new(lavie.Id, 5)]));
        Assert.Equal(2, created.PointsEarned);

        var afterOrder = Assert.Single(await ctx.Customers.GetCustomersAsync("0912345678"));
        Assert.Equal(initialPoints + 2, afterOrder.Points);

        // Admin cancels -> restores stock AND deducts the 2 awarded points
        await ctx.Auth.LoginAsync("admin", "admin123");
        var cancelled = await ctx.Orders.CancelOrderAsync(created.Order.Id);
        Assert.Equal(OrderStatus.CANCELLED, cancelled.Status);

        var afterCancelCust = Assert.Single(await ctx.Customers.GetCustomersAsync("0912345678"));
        Assert.Equal(initialPoints, afterCancelCust.Points);

        var afterCancelProd = await ctx.Products.FindByBarcodeOrSkuAsync("DU001");
        Assert.Equal(lavie.StockQty, afterCancelProd.StockQty);
    }
}
