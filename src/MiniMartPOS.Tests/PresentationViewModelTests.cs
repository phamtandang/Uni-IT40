using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Presentation.ViewModels;
using Xunit;

namespace MiniMartPOS.Tests;

public sealed class PresentationViewModelTests
{
    [Fact]
    public async Task TC60_LoginViewModel_FillDemoLoginSuccessAndInvalidError()
    {
        await using var ctx = new TestContext();
        var vm = new LoginViewModel(ctx.Auth);
        UserDto? loggedIn = null;
        vm.LoginSucceeded += u => loggedIn = u;

        vm.FillDemoCommand.Execute("ADMIN");
        Assert.Equal("admin", vm.Username);
        Assert.Equal("admin123", vm.Password);

        await vm.LoginAsync();
        Assert.NotNull(loggedIn);
        Assert.Null(vm.ErrorMessage);

        vm.Password = "wrongpass";
        await vm.LoginAsync();
        Assert.False(string.IsNullOrWhiteSpace(vm.ErrorMessage));
    }

    [Fact]
    public async Task TC61_PosViewModel_MultiUnitScanDecimalQtyRedeemPointsAndCheckout()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thungan1", "123456");

        var vm = new PosViewModel(ctx.Products, ctx.Categories, ctx.Customers, ctx.Orders, ctx.StoreSettings, ctx.Session);
        await vm.LoadAsync();

        // Scan seeded Thùng 24 chai barcode
        vm.SearchText = "8935049500112-TH24";
        await vm.ScanBarcodeOrSearchAsync();

        var cartLine = Assert.Single(vm.CartItems);
        Assert.Equal("Thùng (24 chai)", cartLine.UnitName);
        Assert.Equal(24m, cartLine.ConversionFactor);
        Assert.Equal(112_000m, vm.Subtotal);

        // Select customer and redeem 12 points (-12,000 VND) -> Total 100,000 VND
        vm.SelectedCustomer = vm.Customers.First(c => c.Phone == "0912345678");
        vm.PointsToRedeem = 12;
        Assert.Equal(12_000m, vm.PointsDiscountAmount);
        Assert.Equal(100_000m, vm.TotalAmount);

        vm.AmountPaid = 100_000m;
        CreateOrderResult? created = null;
        vm.OrderCreated += r => created = r;

        await vm.CheckoutAsync();
        Assert.Null(vm.ErrorMessage);
        Assert.NotNull(created);
        Assert.Equal(100_000m, created!.Order.TotalAmount);
        Assert.Empty(vm.CartItems);
    }

    [Fact]
    public async Task TC62_UsersViewModel_ResetPasswordBlocksEmptyAndShortInputs()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var vm = new UsersViewModel(ctx.Auth, ctx.StoreSettings, ctx.Backup, ctx.Session);
        await vm.LoadAsync();
        vm.SelectedUser = vm.Users.First(u => u.Username == "thungan1");

        vm.ResetPasswordText = "   ";
        await vm.ResetPasswordAsync();
        Assert.False(string.IsNullOrWhiteSpace(vm.ErrorMessage));
        Assert.Null(vm.StatusMessage);

        vm.ResetPasswordText = "123";
        await vm.ResetPasswordAsync();
        Assert.False(string.IsNullOrWhiteSpace(vm.ErrorMessage));

        vm.ResetPasswordText = "newpass123";
        await vm.ResetPasswordAsync();
        Assert.Null(vm.ErrorMessage);
        Assert.False(string.IsNullOrWhiteSpace(vm.StatusMessage));
    }

    [Fact]
    public async Task TC63_InventoryViewModel_PartialRaciGuardLoadsCleanlyWithoutCrashing()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");
        var users = await ctx.Auth.GetUsersAsync();
        var cashier = users.First(u => u.Username == "thungan1");

        // Grant cashier ONLY STOCK_CHECK = R (and keep STOCK_RECEIPT / STOCK_ISSUE = NONE)
        await ctx.Auth.UpdateUserRaciAsync(cashier.Id, [new UpdateRaciItem(AppFunction.STOCK_CHECK, RaciLevel.R)]);

        await ctx.Auth.LoginAsync("thungan1", "123456");
        var vm = new InventoryViewModel(ctx.Inventory, ctx.Products, ctx.Suppliers, ctx.StoreSettings, ctx.Session);
        await vm.LoadAsync();

        Assert.Null(vm.ErrorMessage);
        Assert.False(vm.CanReadReceipts);
        Assert.True(vm.CanReadChecks);
        Assert.False(vm.CanCreateChecks); // Requires Accountable (A)
        Assert.NotEmpty(vm.StockChecks);
    }

    [Fact]
    public async Task TC64_ShiftsViewModel_OpenAndCloseShiftWorkflow()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thungan1", "123456");

        var vm = new ShiftsViewModel(ctx.Shifts, ctx.Session);
        await vm.LoadAsync();
        Assert.True(vm.NoOpenShift);

        vm.OpeningCash = 800_000m;
        vm.OpenNote = "Ca chiều";
        await vm.OpenShiftAsync();
        Assert.Null(vm.ErrorMessage);
        Assert.True(vm.HasOpenShift);
        Assert.Equal(800_000m, vm.CurrentOpenShift!.OpeningCash);

        vm.ActualCash = 810_000m;
        Assert.Equal(10_000m, vm.PreviewVariance);
        await vm.CloseShiftAsync();
        Assert.Null(vm.ErrorMessage);
        Assert.True(vm.NoOpenShift);
        Assert.True(vm.ShiftHistory.Count >= 2);
    }

    [Fact]
    public async Task TC65_DashboardViewModel_LoadsExpiringFefoBatchesAndExportsS1Hkd()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var vm = new DashboardViewModel(ctx.Reports, ctx.Inventory, ctx.Orders, ctx.StoreSettings, ctx.Session);
        await vm.LoadAsync();

        Assert.Null(vm.ErrorMessage);
        Assert.True(vm.HasExpiringBatches);
        Assert.True(vm.ExpiringBatchCount >= 2);
        Assert.True(vm.GrossProfit > 0m);

        await vm.ExportS1HkdAsync();
        Assert.Null(vm.ErrorMessage);
        Assert.Contains("S1-HKD", vm.StatusMessage);
    }

    [Fact]
    public async Task TC66_OrdersViewModel_CreatesPartialReturnAndPopulatesReturnHistory()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var vm = new OrdersViewModel(ctx.Orders, ctx.StoreSettings, ctx.Session);
        await vm.LoadAsync();
        Assert.NotNull(vm.SelectedOrder);
        Assert.True(vm.CanReturnSelectedOrder);

        vm.SelectedReturnOrderItem = vm.SelectedOrder!.Items[0];
        vm.ReturnQty = 1m;
        vm.ReturnReason = "Khách trả 1 món";
        await vm.CreatePartialReturnAsync();

        Assert.Null(vm.ErrorMessage);
        Assert.Contains("TH", vm.StatusMessage);
        Assert.True(vm.HasOrderReturns);
    }

    [Fact]
    public async Task TC67_ProductsViewModel_AddsAndDeletesProductUnit()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thukho1", "123456");

        var vm = new ProductsViewModel(ctx.Products, ctx.Categories, ctx.Session);
        await vm.LoadAsync();
        vm.SelectedProduct = vm.Products.First(p => p.Sku == "DU003");

        vm.NewUnitName = "Lốc 6 lon";
        vm.NewUnitFactor = 6m;
        vm.NewUnitBarcode = "8934588012119-L06";
        vm.NewUnitSalePrice = 62_000m;
        await vm.AddProductUnitAsync();

        Assert.Null(vm.ErrorMessage);
        var added = Assert.Single(vm.SelectedProductUnits, u => u.UnitName == "Lốc 6 lon");

        await vm.DeleteProductUnitAsync(added);
        Assert.Null(vm.ErrorMessage);
        Assert.DoesNotContain(vm.SelectedProductUnits, u => u.Id == added.Id);
    }

    [Fact]
    public async Task TC68_CustomersAndSuppliersAuditViewModels_LoadPointLedgerSuppliersAndAuditLogs()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var custVm = new CustomersViewModel(ctx.Customers, ctx.Session);
        await custVm.LoadAsync();
        Assert.NotEmpty(custVm.Customers);
        custVm.SelectedCustomer = custVm.Customers.First(c => c.Phone == "0912345678");
        await custVm.LoadAsync();
        Assert.True(custVm.HasPointHistory);

        var supVm = new SuppliersAuditViewModel(ctx.Suppliers, ctx.AuditLogs, ctx.Session);
        await supVm.LoadAsync();
        Assert.True(supVm.Suppliers.Count >= 3);
        Assert.NotEmpty(supVm.AuditLogs);
    }

    [Fact]
    public async Task TC69_ChangePasswordViewModel_ValidatesMismatchAndSubmitsCleanly()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thungan1", "123456");

        var vm = new ChangePasswordViewModel(ctx.Auth) { IsForced = true };
        vm.CurrentPassword = "123456";
        vm.NewPassword = "newpass88";
        vm.ConfirmPassword = "different";
        await vm.SubmitAsync();
        Assert.False(vm.PasswordChanged);
        Assert.False(string.IsNullOrWhiteSpace(vm.ErrorMessage));

        vm.ConfirmPassword = "newpass88";
        await vm.SubmitAsync();
        Assert.True(vm.PasswordChanged);
        Assert.Null(vm.ErrorMessage);
    }

    [Fact]
    public async Task TC71_PosViewModelClampsPointsOnSubtotalShrink_AndOrdersViewModelAvoidsDuplicateReturns()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        // 1. PosViewModel clamps PointsToRedeem when discount rises / subtotal shrinks
        var posVm = new PosViewModel(ctx.Products, ctx.Categories, ctx.Customers, ctx.Orders, ctx.StoreSettings, ctx.Session);
        await posVm.LoadAsync();
        var prod = posVm.FilteredProducts.First(p => p.Sku == "DU001"); // 5,000 VND
        posVm.SelectedCustomer = posVm.Customers.First(c => c.Phone == "0987654321"); // 120 pts
        posVm.AddToCart(prod);
        posVm.AddToCart(prod); // Subtotal = 10,000 -> MaxRedeemablePoints = 10
        posVm.PointsToRedeem = 10;
        Assert.Equal(10, posVm.PointsToRedeem);

        posVm.DiscountAmount = 6_000m; // Remaining payable = 4,000 -> MaxRedeemablePoints = 4
        Assert.Equal(4, posVm.PointsToRedeem);
        Assert.Equal(0m, posVm.TotalAmount);

        // 2. OrdersViewModel concurrent loads never duplicate SelectedOrderReturns
        var order = await ctx.Orders.CreateOrderAsync(new CreateOrderRequest(
            null, 0m, PaymentMethod.CASH, 20_000m, "Test return list", [new(prod.Id, 2m)]));
        await ctx.Orders.CreatePartialReturnAsync(new CreateOrderReturnRequest(
            order.Order.Id, PaymentMethod.CASH, "Trả 1 chai", [new(order.Order.Items[0].Id, 1m)]));

        var ordersVm = new OrdersViewModel(ctx.Orders, ctx.StoreSettings, ctx.Session);
        await ordersVm.LoadAsync();
        ordersVm.SelectedOrder = ordersVm.Orders.First(o => o.Id == order.Order.Id);
        await ordersVm.LoadAsync();
        Assert.Single(ordersVm.SelectedOrderReturns);
    }
}
