using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Core.Services;

public interface IStoreSettingsService
{
    Task<StoreSettingsDto> GetAsync();
    Task<StoreSettingsDto> UpdateAsync(UpdateStoreSettingsRequest request);
}

public sealed partial class StoreSettingsService : IStoreSettingsService
{
    private readonly IDbContextFactory<MiniMartDbContext> _dbFactory;
    private readonly SessionContext _session;

    [GeneratedRegex("^0[35789][0-9]{8}$")]
    private static partial Regex VnMobileRegex();

    [GeneratedRegex("^[0-9]{6}$")]
    private static partial Regex BankBinRegex();

    public StoreSettingsService(IDbContextFactory<MiniMartDbContext> dbFactory, SessionContext session)
    {
        _dbFactory = dbFactory;
        _session = session;
    }

    public async Task<StoreSettingsDto> GetAsync()
    {
        _session.RequireAuthenticated();
        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var entity = await db.StoreSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == 1)
            .ConfigureAwait(false);

        if (entity is null)
        {
            var created = DatabaseSeeder.CreateDefaultStoreSetting();
            db.StoreSettings.Add(created);
            await db.SaveChangesAsync().ConfigureAwait(false);
            return ToDto(created);
        }

        return ToDto(entity);
    }

    public async Task<StoreSettingsDto> UpdateAsync(UpdateStoreSettingsRequest request)
    {
        _session.RequireAccountable(AppFunction.USER_RACI_ADMIN);

        var storeName = (request.StoreName ?? string.Empty).Trim();
        var businessType = (request.BusinessType ?? string.Empty).Trim();
        var address = (request.Address ?? string.Empty).Trim();
        var hotline = (request.Hotline ?? string.Empty).Trim();
        var bankName = (request.BankName ?? string.Empty).Trim();
        var bankCode = (request.BankCode ?? string.Empty).Trim().ToUpperInvariant();
        var bankBin = (request.BankBin ?? string.Empty).Trim();
        var bankAccount = (request.BankAccount ?? string.Empty).Trim();
        var bankAccountName = (request.BankAccountName ?? string.Empty).Trim();
        var momoPhone = (request.MomoPhone ?? string.Empty).Trim();
        var momoName = (request.MomoName ?? string.Empty).Trim();

        if (storeName.Length < 2) throw AppException.BadRequest("Tên cửa hàng không được để trống");
        if (businessType.Length < 2) throw AppException.BadRequest("Loại hình kinh doanh không được để trống");
        if (address.Length < 5) throw AppException.BadRequest("Địa chỉ cửa hàng không được để trống");
        if (!VnMobileRegex().IsMatch(hotline)) throw AppException.BadRequest("Số hotline phải là số di động Việt Nam hợp lệ gồm 10 chữ số (đầu 03/05/07/08/09)");
        if (bankName.Length < 2) throw AppException.BadRequest("Tên ngân hàng không được để trống");
        if (bankCode.Length < 2) throw AppException.BadRequest("Mã ngân hàng không được để trống");
        if (!BankBinRegex().IsMatch(bankBin)) throw AppException.BadRequest("Mã BIN ngân hàng (NAPAS) phải gồm đúng 6 chữ số");
        if (bankAccount.Length < 6) throw AppException.BadRequest("Số tài khoản ngân hàng không hợp lệ");
        if (bankAccountName.Length < 2) throw AppException.BadRequest("Tên chủ tài khoản ngân hàng không được để trống");
        if (!VnMobileRegex().IsMatch(momoPhone)) throw AppException.BadRequest("Số điện thoại ví MoMo phải là số di động Việt Nam hợp lệ gồm 10 chữ số");
        if (momoName.Length < 2) throw AppException.BadRequest("Tên chủ ví MoMo không được để trống");

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var entity = await db.StoreSettings.FirstOrDefaultAsync(s => s.Id == 1).ConfigureAwait(false);
        if (entity is null)
        {
            entity = DatabaseSeeder.CreateDefaultStoreSetting();
            db.StoreSettings.Add(entity);
        }

        entity.StoreName = storeName;
        entity.BusinessType = businessType;
        entity.Address = address;
        entity.Hotline = hotline;
        entity.BankName = bankName;
        entity.BankCode = bankCode;
        entity.BankBin = bankBin;
        entity.BankAccount = bankAccount;
        entity.BankAccountName = bankAccountName;
        entity.MomoPhone = momoPhone;
        entity.MomoName = momoName;
        entity.UpdatedAt = VietnamClock.NowTimestamp;

        AuditLogWriter.AddEntry(
            db,
            _session,
            "STORE_SETTINGS_UPDATE",
            "StoreSetting",
            "1",
            $"Cập nhật cấu hình cửa hàng: {storeName} · Hotline {hotline} · {bankCode} ({bankBin})");

        await db.SaveChangesAsync().ConfigureAwait(false);
        return ToDto(entity);
    }

    private static StoreSettingsDto ToDto(StoreSetting s) =>
        new(
            s.Id,
            s.StoreName,
            s.BusinessType,
            s.Address,
            s.Hotline,
            s.BankName,
            s.BankCode,
            s.BankBin,
            s.BankAccount,
            s.BankAccountName,
            s.MomoPhone,
            s.MomoName,
            s.UpdatedAt);
}
