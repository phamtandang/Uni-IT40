using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Security;
using Xunit;

namespace MiniMartPOS.Tests;

public sealed class ProductTests
{
    [Fact]
    public async Task TC06_TC07_SearchByNameAndBarcode_AndFilterLowStock()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thungan1", "123456");

        var byName = await ctx.Products.GetProductsAsync(search: "Lavie");
        Assert.Single(byName);
        Assert.Equal("DU001", byName[0].Sku);

        var byBarcode = await ctx.Products.FindByBarcodeOrSkuAsync("8935049500112");
        Assert.Equal("DU001", byBarcode.Sku);

        var lowStock = await ctx.Products.GetProductsAsync(lowStockOnly: true);
        Assert.NotEmpty(lowStock);
        Assert.All(lowStock, p => Assert.True(p.StockQty <= p.MinStock));
    }

    [Fact]
    public async Task TC08_TC09_CreateUpdateSoftDelete_AndRejectDuplicateSku()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thukho1", "123456");

        var created = await ctx.Products.CreateAsync(new CreateProductRequest(
            CategoryId: 1,
            Sku: "DU099",
            Barcode: "8939999000111",
            Name: "Trà Ô Long Tea+ 450ml",
            Unit: "Chai",
            CostPrice: 8000,
            SalePrice: 12000,
            StockQty: 24,
            MinStock: 5));
        Assert.Equal("DU099", created.Sku);

        var dupEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Products.CreateAsync(new CreateProductRequest(1, "DU099", null, "Trùng SKU", "Chai", 5000, 8000)));
        Assert.Equal(409, dupEx.StatusCode);

        var updated = await ctx.Products.UpdateAsync(created.Id, new UpdateProductRequest(SalePrice: 13000));
        Assert.Equal(13000m, updated.SalePrice);

        await ctx.Products.SoftDeleteAsync(created.Id);
        var activeOnly = await ctx.Products.GetProductsAsync(search: "DU099", activeOnly: true);
        Assert.Empty(activeOnly);
    }

    [Fact]
    public async Task TC30_UpdateProduct_BlocksDirectStockQtyModification_AllowsUnchangedStockQty()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thukho1", "123456");

        var lavie = await ctx.Products.FindByBarcodeOrSkuAsync("DU001");

        // Attempting to change StockQty directly via ProductService.UpdateAsync must fail with 400
        var ex = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Products.UpdateAsync(lavie.Id, new UpdateProductRequest(StockQty: lavie.StockQty + 50)));
        Assert.Equal(400, ex.StatusCode);

        // Updating other fields while keeping StockQty unchanged (or null) succeeds
        var ok = await ctx.Products.UpdateAsync(
            lavie.Id,
            new UpdateProductRequest(SalePrice: 5500m, StockQty: lavie.StockQty));
        Assert.Equal(5500m, ok.SalePrice);
        Assert.Equal(lavie.StockQty, ok.StockQty);
    }

    [Fact]
    public async Task TC49_Product_DuplicateBarcodeClearBarcodeAndNegativePriceGuards()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thukho1", "123456");

        // Duplicate barcode -> 409
        var dupBc = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Products.CreateAsync(new CreateProductRequest(1, "BC001", "8935049500112", "Trùng mã vạch", "Chai", 3000, 5000)));
        Assert.Equal(409, dupBc.StatusCode);

        // Negative prices -> 400
        var negPrice = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Products.CreateAsync(new CreateProductRequest(1, "BC002", null, "Giá âm", "Chai", -100, 5000)));
        Assert.Equal(400, negPrice.StatusCode);

        // ClearBarcode clears barcode to null
        var created = await ctx.Products.CreateAsync(new CreateProductRequest(
            1, "BC003", "8930000111222", "SP Xóa Barcode", "Gói", 4000, 7000));
        Assert.Equal("8930000111222", created.Barcode);

        var cleared = await ctx.Products.UpdateAsync(created.Id, new UpdateProductRequest(ClearBarcode: true));
        Assert.Null(cleared.Barcode);
    }
}
