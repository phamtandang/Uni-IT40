using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Core.Services;

public interface ICategoryService
{
    Task<IReadOnlyList<CategoryDto>> GetAllAsync();
    Task<CategoryDto> CreateAsync(string name, string description = "");
}

public sealed class CategoryService : ICategoryService
{
    private readonly IDbContextFactory<MiniMartDbContext> _dbFactory;
    private readonly SessionContext _session;

    public CategoryService(IDbContextFactory<MiniMartDbContext> dbFactory, SessionContext session)
    {
        _dbFactory = dbFactory;
        _session = session;
    }

    public async Task<IReadOnlyList<CategoryDto>> GetAllAsync()
    {
        _session.RequireRead(AppFunction.PRODUCT_CATALOG);
        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var list = await db.Categories.AsNoTracking()
            .OrderBy(c => c.Id)
            .Select(c => new CategoryDto(
                c.Id,
                c.Name,
                c.Description,
                c.Products.Count(p => p.IsActive)))
            .ToListAsync()
            .ConfigureAwait(false);
        return list;
    }

    public async Task<CategoryDto> CreateAsync(string name, string description = "")
    {
        _session.RequireExecute(AppFunction.PRODUCT_CATALOG);
        var cleanName = (name ?? string.Empty).Trim();
        var cleanDesc = (description ?? string.Empty).Trim();

        if (cleanName.Length < 2)
        {
            throw AppException.BadRequest("Tên danh mục phải có ít nhất 2 ký tự");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var existingNames = await db.Categories.AsNoTracking()
            .Select(c => c.Name)
            .ToListAsync()
            .ConfigureAwait(false);

        if (existingNames.Any(n => string.Equals(n, cleanName, StringComparison.OrdinalIgnoreCase)))
        {
            throw AppException.Conflict("Tên danh mục đã tồn tại");
        }

        var entity = new Category
        {
            Name = cleanName,
            Description = cleanDesc
        };
        db.Categories.Add(entity);
        await db.SaveChangesAsync().ConfigureAwait(false);
        return new CategoryDto(entity.Id, entity.Name, entity.Description, 0);
    }
}
