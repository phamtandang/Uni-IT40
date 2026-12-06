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
    Task<IReadOnlyList<CustomerDto>> GetCustomersAsync(string? search = null);
    Task<CustomerDto> CreateAsync(string name, string phone);
}

public sealed partial class CustomerService : ICustomerService
{
    private readonly IDbContextFactory<MiniMartDbContext> _dbFactory;
    private readonly SessionContext _session;

    [GeneratedRegex("^[0-9]{9,11}$")]
    private static partial Regex PhoneRegex();

    public CustomerService(IDbContextFactory<MiniMartDbContext> dbFactory, SessionContext session)
    {
        _dbFactory = dbFactory;
        _session = session;
    }

    public async Task<IReadOnlyList<CustomerDto>> GetCustomersAsync(string? search = null)
    {
        _session.RequireRead(AppFunction.CUSTOMER_LOYALTY);
        var term = search?.Trim();

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var query = db.Customers.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(term))
        {
            var pattern = $"%{term}%";
            query = query.Where(c => EF.Functions.Like(c.Name, pattern) || EF.Functions.Like(c.Phone, pattern));
            var filtered = await query.OrderByDescending(c => c.Id).Take(50).ToListAsync().ConfigureAwait(false);
            return filtered.Select(ToDto).ToList();
        }

        var all = await query.OrderByDescending(c => c.Id).Take(100).ToListAsync().ConfigureAwait(false);
        return all.Select(ToDto).ToList();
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
            throw AppException.BadRequest("Số điện thoại phải gồm 9–11 chữ số");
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

    private static CustomerDto ToDto(Customer c) =>
        new(c.Id, c.Name, c.Phone, c.Points, c.CreatedAt);
}
