using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Security;
using Xunit;

namespace MiniMartPOS.Tests;

public sealed class CategoryTests
{
    [Fact]
    public async Task TC35_Category_CreateUpdateDelete_AndRejectCaseInsensitiveDuplicate()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thukho1", "123456");

        var created = await ctx.Categories.CreateAsync("Đồ ăn vặt", "Khô gà, khô bò, hạt điều");
        Assert.Equal("Đồ ăn vặt", created.Name);
        Assert.Equal(0, created.ProductCount);

        var dupEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Categories.CreateAsync("đồ ăn vặt", "Trùng tên khác hoa thường"));
        Assert.Equal(409, dupEx.StatusCode);

        var updated = await ctx.Categories.UpdateAsync(
            created.Id,
            new SaveCategoryRequest("Đồ ăn vặt & Hạt", "Cập nhật mô tả"));
        Assert.Equal("Đồ ăn vặt & Hạt", updated.Name);
        Assert.Equal("Cập nhật mô tả", updated.Description);

        await ctx.Categories.DeleteAsync(created.Id);
        var all = await ctx.Categories.GetAllAsync();
        Assert.DoesNotContain(all, c => c.Id == created.Id);
    }

    [Fact]
    public async Task TC36_Category_DeleteReferencedThrowsConflict_ValidationAndRaciEnforced()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thukho1", "123456");

        var all = await ctx.Categories.GetAllAsync();
        var drinks = all.First(c => c.Name == "Đồ uống");
        Assert.True(drinks.ProductCount > 0);

        // Cannot delete category referenced by products -> 409
        var refEx = await Assert.ThrowsAsync<AppException>(() => ctx.Categories.DeleteAsync(drinks.Id));
        Assert.Equal(409, refEx.StatusCode);

        // Name < 2 chars -> 400
        var shortEx = await Assert.ThrowsAsync<AppException>(() => ctx.Categories.CreateAsync("A"));
        Assert.Equal(400, shortEx.StatusCode);

        // Cashier (RACI = I) cannot create/update/delete categories -> 403
        await ctx.Auth.LoginAsync("thungan1", "123456");
        var forbidCreate = await Assert.ThrowsAsync<AppException>(() => ctx.Categories.CreateAsync("Mới"));
        Assert.Equal(403, forbidCreate.StatusCode);
        var forbidUpdate = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Categories.UpdateAsync(drinks.Id, new SaveCategoryRequest("Đổi tên")));
        Assert.Equal(403, forbidUpdate.StatusCode);
        var forbidDelete = await Assert.ThrowsAsync<AppException>(() => ctx.Categories.DeleteAsync(drinks.Id));
        Assert.Equal(403, forbidDelete.StatusCode);
    }
}
