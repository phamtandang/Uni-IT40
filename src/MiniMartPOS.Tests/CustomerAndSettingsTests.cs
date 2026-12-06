using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Export;
using MiniMartPOS.Core.Security;
using Xunit;

namespace MiniMartPOS.Tests;

public sealed class CustomerAndSettingsTests
{
    [Fact]
    public async Task TC37_Customer_StrictVnPhone_UpdateDelete_AndPagination()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thungan1", "123456");

        // Reject invalid VN mobile formats (9 digits, 11 digits, invalid prefix 01/12)
        foreach (var badPhone in new[] { "123456789", "0123456789", "09012345678", "09012345" })
        {
            var badEx = await Assert.ThrowsAsync<AppException>(() =>
                ctx.Customers.CreateAsync("Khách Test", badPhone));
            Assert.Equal(400, badEx.StatusCode);
        }

        // Create valid VN 10-digit mobile
        var created = await ctx.Customers.CreateAsync("Lê Thanh Bình", "0905123456");
        Assert.Equal("0905123456", created.Phone);

        // Update customer
        var updated = await ctx.Customers.UpdateAsync(
            created.Id,
            new SaveCustomerRequest("Lê Thanh Bình (VIP)", "0868123456"));
        Assert.Equal("Lê Thanh Bình (VIP)", updated.Name);
        Assert.Equal("0868123456", updated.Phone);

        // Reject duplicate phone with existing customer
        var dupEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Customers.UpdateAsync(created.Id, new SaveCustomerRequest("Trùng SĐT", "0912345678")));
        Assert.Equal(409, dupEx.StatusCode);

        // Pagination check
        var page1 = await ctx.Customers.GetCustomersAsync(page: 1, pageSize: 2);
        var page2 = await ctx.Customers.GetCustomersAsync(page: 2, pageSize: 2);
        Assert.Equal(2, page1.Count);
        Assert.Equal(2, page2.Count);
        Assert.DoesNotContain(page1[0].Id, page2.Select(c => c.Id));

        // Delete unreferenced customer succeeds
        await ctx.Customers.DeleteAsync(created.Id);
        var afterDelete = await ctx.Customers.GetCustomersAsync("0868123456");
        Assert.Empty(afterDelete);

        // Delete customer with existing orders -> 409 Conflict
        var existingWithOrder = Assert.Single(await ctx.Customers.GetCustomersAsync("0912345678"));
        var hasOrderEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Customers.DeleteAsync(existingWithOrder.Id));
        Assert.Equal(409, hasOrderEx.StatusCode);
    }

    [Fact]
    public async Task TC38_StoreSettings_GetDefault_UpdateByAdmin_AndValidationAndRbac()
    {
        await using var ctx = new TestContext();

        // Unauthenticated cannot read settings
        var unauthEx = await Assert.ThrowsAsync<AppException>(() => ctx.StoreSettings.GetAsync());
        Assert.Equal(401, unauthEx.StatusCode);

        // Cashier can read live settings, cannot update (403)
        await ctx.Auth.LoginAsync("thungan1", "123456");
        var settings = await ctx.StoreSettings.GetAsync();
        Assert.Equal("2K-MINISHOP AND FOOD", settings.StoreName);
        Assert.Equal("Hộ Kinh Doanh (HKD)", settings.BusinessType);
        Assert.Equal("0903456789", settings.Hotline);
        Assert.Equal("970422", settings.BankBin);

        var storeInfo = settings.ToStoreInfo();
        var qr = QrPayloadBuilder.BuildPayload(QrPaymentMode.Bank, "HD20261206-0099", 50000m, storeInfo);
        Assert.Contains("000697042201100903456789", qr);

        var forbidUpdate = await Assert.ThrowsAsync<AppException>(() =>
            ctx.StoreSettings.UpdateAsync(new UpdateStoreSettingsRequest(
                "2K-MINISHOP AND FOOD", "Hộ Kinh Doanh (HKD)", "48 Hồ Biểu Chánh, Đà Nẵng",
                "0903456789", "MB Bank", "MB", "970422", "0903456789", "HKD 2K-MINISHOP AND FOOD",
                "0903456789", "HKD 2K-MINISHOP AND FOOD")));
        Assert.Equal(403, forbidUpdate.StatusCode);

        // Admin validates bad phone (11 digits) & bad BIN (5 digits)
        await ctx.Auth.LoginAsync("admin", "admin123");
        var badPhoneEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.StoreSettings.UpdateAsync(new UpdateStoreSettingsRequest(
                "2K-MINISHOP AND FOOD", "Hộ Kinh Doanh (HKD)", "48 Hồ Biểu Chánh, Đà Nẵng",
                "09012345678", "MB Bank", "MB", "970422", "0903456789", "HKD 2K-MINISHOP AND FOOD",
                "0903456789", "HKD 2K-MINISHOP AND FOOD")));
        Assert.Equal(400, badPhoneEx.StatusCode);

        var badBinEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.StoreSettings.UpdateAsync(new UpdateStoreSettingsRequest(
                "2K-MINISHOP AND FOOD", "Hộ Kinh Doanh (HKD)", "48 Hồ Biểu Chánh, Đà Nẵng",
                "0903456789", "MB Bank", "MB", "97042", "0903456789", "HKD 2K-MINISHOP AND FOOD",
                "0903456789", "HKD 2K-MINISHOP AND FOOD")));
        Assert.Equal(400, badBinEx.StatusCode);

        // Admin updates store settings cleanly
        var updated = await ctx.StoreSettings.UpdateAsync(new UpdateStoreSettingsRequest(
            "2K-MINISHOP AND FOOD (Cơ sở 1)", "Hộ Kinh Doanh (HKD)",
            "48 Hồ Biểu Chánh, Hòa Cường, Đà Nẵng", "0905999888",
            "Vietcombank", "VCB", "970436", "0041000123456", "HKD 2K-MINISHOP AND FOOD",
            "0905999888", "HKD 2K-MINISHOP AND FOOD"));
        Assert.Equal("0905999888", updated.Hotline);
        Assert.Equal("970436", updated.BankBin);
        Assert.Equal("VCB", updated.BankCode);

        var reloaded = await ctx.StoreSettings.GetAsync();
        Assert.Equal("2K-MINISHOP AND FOOD (Cơ sở 1)", reloaded.StoreName);
        Assert.Equal("970436", reloaded.ToStoreInfo().BankBin);
    }

    [Fact]
    public async Task TC39_DatabaseBackup_VacuumInto_VerifiesIntegrityAndEnforcesAdminRbac()
    {
        await using var ctx = new TestContext();
        var tempDir = Path.Combine(Path.GetTempPath(), $"minimart_backup_test_{Guid.NewGuid():N}");
        var backupFile = Path.Combine(tempDir, "minimart_snapshot.db");

        try
        {
            // Non-admin cannot create backup -> 403
            await ctx.Auth.LoginAsync("thungan1", "123456");
            var forbidEx = await Assert.ThrowsAsync<AppException>(() =>
                ctx.Backup.CreateBackupAsync(backupFile));
            Assert.Equal(403, forbidEx.StatusCode);

            // Admin runs VACUUM INTO + PRAGMA integrity_check
            await ctx.Auth.LoginAsync("admin", "admin123");
            var result = await ctx.Backup.CreateBackupAsync(backupFile);

            Assert.True(File.Exists(result.FilePath));
            Assert.True(result.SizeBytes > 0);
            Assert.True(result.IntegrityOk);
            Assert.False(string.IsNullOrWhiteSpace(result.CreatedAt));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task TC40_DocumentExportHelper_GeneratesPrintReadyHtmlAndCsvForBm02ToBm05()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("admin", "admin123");

        var store = (await ctx.StoreSettings.GetAsync()).ToStoreInfo();
        var po = Assert.Single(await ctx.Inventory.GetPurchaseOrdersAsync());
        var receipt = Assert.Single(await ctx.Inventory.GetReceiptsAsync());
        var check = Assert.Single(await ctx.Inventory.GetStockChecksAsync());
        var issue = Assert.Single(await ctx.Inventory.GetStockIssuesAsync());

        var bm02Html = DocumentExportHelper.ExportPurchaseOrderHtml(po, store);
        var bm02Csv = DocumentExportHelper.ExportPurchaseOrderCsv(po);
        Assert.Contains("BM02", bm02Html);
        Assert.Contains("2K-MINISHOP AND FOOD", bm02Html);
        Assert.Contains("0903456789", bm02Html);
        Assert.Contains(po.OrderCode, bm02Html);
        Assert.Contains(po.OrderCode, bm02Csv);

        var bm03Html = DocumentExportHelper.ExportStockReceiptHtml(receipt, store);
        var bm03Csv = DocumentExportHelper.ExportStockReceiptCsv(receipt);
        Assert.Contains("BM03", bm03Html);
        Assert.Contains(receipt.ReceiptCode, bm03Html);
        Assert.Contains(receipt.ReceiptCode, bm03Csv);

        var bm04Html = DocumentExportHelper.ExportStockCheckHtml(check, store);
        var bm04Csv = DocumentExportHelper.ExportStockCheckCsv(check);
        Assert.Contains("BM04", bm04Html);
        Assert.Contains(check.CheckCode, bm04Html);
        Assert.Contains(check.CheckCode, bm04Csv);

        var bm05Html = DocumentExportHelper.ExportStockIssueHtml(issue, store);
        var bm05Csv = DocumentExportHelper.ExportStockIssueCsv(issue);
        Assert.Contains("BM05", bm05Html);
        Assert.Contains(issue.IssueCode, bm05Html);
        Assert.Contains(issue.IssueCode, bm05Csv);
    }
}
