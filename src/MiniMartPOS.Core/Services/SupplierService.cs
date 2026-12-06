using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Core.Services;

public interface ISupplierService
{
    Task<IReadOnlyList<SupplierDto>> GetAllAsync(string? search = null, bool activeOnly = false);
    Task<SupplierDto> CreateAsync(SaveSupplierRequest request);
    Task<SupplierDto> UpdateAsync(int id, SaveSupplierRequest request);
    Task<SupplierDto> ToggleActiveAsync(int id);
}

public sealed partial class SupplierService : ISupplierService
{
    private readonly IDbContextFactory<MiniMartDbContext> _dbFactory;
    private readonly SessionContext _session;

    [GeneratedRegex("^0[35789][0-9]{8}$")]
    private static partial Regex VnMobileRegex();

    public SupplierService(IDbContextFactory<MiniMartDbContext> dbFactory, SessionContext session)
    {
        _dbFactory = dbFactory;
        _session = session;
    }

    public async Task<IReadOnlyList<SupplierDto>> GetAllAsync(string? search = null, bool activeOnly = false)
    {
        _session.RequireRead(AppFunction.STOCK_RECEIPT);
        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var query = db.Suppliers.AsNoTracking().AsQueryable();

        if (activeOnly)
        {
            query = query.Where(s => s.IsActive);
        }

        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            var pattern = $"%{term}%";
            query = query.Where(s =>
                EF.Functions.Like(s.Code, pattern) ||
                EF.Functions.Like(s.Name, pattern) ||
                EF.Functions.Like(s.Phone, pattern));
        }

        var list = await query
            .OrderByDescending(s => s.IsActive)
            .ThenBy(s => s.Name)
            .ToListAsync()
            .ConfigureAwait(false);

        return list.Select(ToDto).ToList();
    }

    public async Task<SupplierDto> CreateAsync(SaveSupplierRequest request)
    {
        _session.RequireExecute(AppFunction.STOCK_RECEIPT);
        var (code, name, phone, address, taxCode, note) = ValidateRequest(request);

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        if (await db.Suppliers.AnyAsync(s => s.Code == code).ConfigureAwait(false))
        {
            throw AppException.Conflict($"Mã nhà cung cấp \"{code}\" đã tồn tại");
        }

        var entity = new Supplier
        {
            Code = code,
            Name = name,
            Phone = phone,
            Address = address,
            TaxCode = taxCode,
            Note = note,
            IsActive = true,
            CreatedAt = VietnamClock.NowTimestamp
        };

        db.Suppliers.Add(entity);
        await db.SaveChangesAsync().ConfigureAwait(false);
        return ToDto(entity);
    }

    public async Task<SupplierDto> UpdateAsync(int id, SaveSupplierRequest request)
    {
        _session.RequireExecute(AppFunction.STOCK_RECEIPT);
        if (id <= 0) throw AppException.BadRequest("ID nhà cung cấp không hợp lệ");

        var (code, name, phone, address, taxCode, note) = ValidateRequest(request);

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var existing = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == id).ConfigureAwait(false)
            ?? throw AppException.NotFound("Không tìm thấy nhà cung cấp");

        if (await db.Suppliers.AnyAsync(s => s.Code == code && s.Id != id).ConfigureAwait(false))
        {
            throw AppException.Conflict($"Mã nhà cung cấp \"{code}\" đã thuộc về nhà cung cấp khác");
        }

        existing.Code = code;
        existing.Name = name;
        existing.Phone = phone;
        existing.Address = address;
        existing.TaxCode = taxCode;
        existing.Note = note;
        await db.SaveChangesAsync().ConfigureAwait(false);
        return ToDto(existing);
    }

    public async Task<SupplierDto> ToggleActiveAsync(int id)
    {
        _session.RequireExecute(AppFunction.STOCK_RECEIPT);
        if (id <= 0) throw AppException.BadRequest("ID nhà cung cấp không hợp lệ");

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var existing = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == id).ConfigureAwait(false)
            ?? throw AppException.NotFound("Không tìm thấy nhà cung cấp");

        existing.IsActive = !existing.IsActive;
        await db.SaveChangesAsync().ConfigureAwait(false);
        return ToDto(existing);
    }

    private static (string Code, string Name, string Phone, string Address, string? TaxCode, string Note) ValidateRequest(
        SaveSupplierRequest request)
    {
        var code = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        var name = (request.Name ?? string.Empty).Trim();
        var phone = (request.Phone ?? string.Empty).Trim();
        var address = (request.Address ?? string.Empty).Trim();
        var taxCode = string.IsNullOrWhiteSpace(request.TaxCode) ? null : request.TaxCode.Trim();
        var note = (request.Note ?? string.Empty).Trim();

        if (code.Length < 2) throw AppException.BadRequest("Mã nhà cung cấp phải có ít nhất 2 ký tự");
        if (name.Length < 2) throw AppException.BadRequest("Tên nhà cung cấp phải có ít nhất 2 ký tự");
        if (!VnMobileRegex().IsMatch(phone))
        {
            throw AppException.BadRequest("Số điện thoại nhà cung cấp phải là số di động Việt Nam hợp lệ gồm 10 chữ số");
        }

        return (code, name, phone, address, taxCode, note);
    }

    private static SupplierDto ToDto(Supplier s) =>
        new(s.Id, s.Code, s.Name, s.Phone, s.Address, s.TaxCode, s.Note, s.IsActive, s.CreatedAt);
}
