using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Core.Services;

public interface ICustomerService
{
    Task<IReadOnlyList<CustomerDto>> GetCustomersAsync(string? search = null, int page = 1, int pageSize = 50);
    Task<CustomerDto> CreateAsync(string name, string phone);
    Task<CustomerDto> UpdateAsync(int id, SaveCustomerRequest request);
    Task DeleteAsync(int id);
    Task<IReadOnlyList<PointTransactionDto>> GetPointHistoryAsync(int customerId);
}

public sealed partial class CustomerService : ICustomerService
{
    private readonly IDbContextFactory<MiniMartDbContext> _dbFactory;
    private readonly SessionContext _session;

    [GeneratedRegex("^0[35789][0-9]{8}$")]
    private static partial Regex PhoneRegex();

    public CustomerService(IDbContextFactory<MiniMartDbContext> dbFactory, SessionContext session)
    {
        _dbFactory = dbFactory;
        _session = session;
    }

    public async Task<IReadOnlyList<CustomerDto>> GetCustomersAsync(string? search = null, int page = 1, int pageSize = 50)
    {
        _session.RequireRead(AppFunction.CUSTOMER_LOYALTY);
        var term = search?.Trim();
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 200);

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var query = db.Customers.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(term))
        {
            var pattern = $"%{term}%";
            query = query.Where(c => EF.Functions.Like(c.Name, pattern) || EF.Functions.Like(c.Phone, pattern));
        }

        var items = await query
            .OrderByDescending(c => c.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync()
            .ConfigureAwait(false);

        return items.Select(ToDto).ToList();
    }

    public async Task<CustomerDto> CreateAsync(string name, string phone)
    {
        _session.RequireExecute(AppFunction.CUSTOMER_LOYALTY);
        var cleanName = (name ?? string.Empty).Trim();
        var cleanPhone = (phone ?? string.Empty).Trim();

        if (cleanName.Length < 2)
        {
            throw AppException.BadRequest("Tên khách hàng phải có ít nhất 2 ký tự");
        }
        if (!PhoneRegex().IsMatch(cleanPhone))
        {
            throw AppException.BadRequest("Số điện thoại phải là số di động Việt Nam hợp lệ gồm 10 chữ số (đầu 03/05/07/08/09)");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        if (await db.Customers.AnyAsync(c => c.Phone == cleanPhone).ConfigureAwait(false))
        {
            throw AppException.Conflict($"Số điện thoại \"{cleanPhone}\" đã được đăng ký thành viên");
        }

        var entity = new Customer
        {
            Name = cleanName,
            Phone = cleanPhone,
            Points = 0,
            CreatedAt = VietnamClock.NowTimestamp
        };

        db.Customers.Add(entity);
        await db.SaveChangesAsync().ConfigureAwait(false);
        return ToDto(entity);
    }

    public async Task<CustomerDto> UpdateAsync(int id, SaveCustomerRequest request)
    {
        _session.RequireExecute(AppFunction.CUSTOMER_LOYALTY);
        if (id <= 0) throw AppException.BadRequest("ID khách hàng không hợp lệ");

        var cleanName = (request.Name ?? string.Empty).Trim();
        var cleanPhone = (request.Phone ?? string.Empty).Trim();

        if (cleanName.Length < 2)
        {
            throw AppException.BadRequest("Tên khách hàng phải có ít nhất 2 ký tự");
        }
        if (!PhoneRegex().IsMatch(cleanPhone))
        {
            throw AppException.BadRequest("Số điện thoại phải là số di động Việt Nam hợp lệ gồm 10 chữ số (đầu 03/05/07/08/09)");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var existing = await db.Customers.FirstOrDefaultAsync(c => c.Id == id).ConfigureAwait(false)
            ?? throw AppException.NotFound("Không tìm thấy khách hàng thành viên");

        if (await db.Customers.AnyAsync(c => c.Phone == cleanPhone && c.Id != id).ConfigureAwait(false))
        {
            throw AppException.Conflict($"Số điện thoại \"{cleanPhone}\" đã thuộc về khách hàng khác");
        }

        existing.Name = cleanName;
        existing.Phone = cleanPhone;
        await db.SaveChangesAsync().ConfigureAwait(false);
        return ToDto(existing);
    }

    public async Task DeleteAsync(int id)
    {
        _session.RequireExecute(AppFunction.CUSTOMER_LOYALTY);
        if (id <= 0) throw AppException.BadRequest("ID khách hàng không hợp lệ");

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var existing = await db.Customers.FirstOrDefaultAsync(c => c.Id == id).ConfigureAwait(false)
            ?? throw AppException.NotFound("Không tìm thấy khách hàng thành viên");

        if (await db.Orders.AnyAsync(o => o.CustomerId == id).ConfigureAwait(false))
        {
            throw AppException.Conflict("Không thể xóa khách hàng đã có lịch sử hóa đơn");
        }

        db.Customers.Remove(existing);
        await db.SaveChangesAsync().ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PointTransactionDto>> GetPointHistoryAsync(int customerId)
    {
        _session.RequireRead(AppFunction.CUSTOMER_LOYALTY);
        if (customerId <= 0) throw AppException.BadRequest("ID khách hàng không hợp lệ");

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var list = await db.PointTransactions.AsNoTracking()
            .Include(t => t.Order)
            .Include(t => t.OrderReturn)
            .Where(t => t.CustomerId == customerId)
            .OrderByDescending(t => t.Id)
            .Take(100)
            .ToListAsync()
            .ConfigureAwait(false);

        return list.Select(t => new PointTransactionDto(
            t.Id,
            t.CustomerId,
            t.OrderId,
            t.Order?.OrderCode,
            t.OrderReturnId,
            t.OrderReturn?.ReturnCode,
            t.PointsDelta,
            t.BalanceAfter,
            t.Type,
            t.Note,
            t.CreatedAt)).ToList();
    }

    private static CustomerDto ToDto(Customer c) =>
        new(c.Id, c.Name, c.Phone, c.Points, c.CreatedAt);
}
