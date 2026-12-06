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
    Task<CategoryDto> UpdateAsync(int id, SaveCategoryRequest request);
    Task DeleteAsync(int id);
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

    public async Task<CategoryDto> UpdateAsync(int id, SaveCategoryRequest request)
    {
        _session.RequireExecute(AppFunction.PRODUCT_CATALOG);
        if (id <= 0) throw AppException.BadRequest("ID danh mục không hợp lệ");

        var cleanName = (request.Name ?? string.Empty).Trim();
        var cleanDesc = (request.Description ?? string.Empty).Trim();
        if (cleanName.Length < 2)
        {
            throw AppException.BadRequest("Tên danh mục phải có ít nhất 2 ký tự");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var existing = await db.Categories.FirstOrDefaultAsync(c => c.Id == id).ConfigureAwait(false)
            ?? throw AppException.NotFound("Không tìm thấy danh mục sản phẩm");

        var otherNames = await db.Categories.AsNoTracking()
            .Where(c => c.Id != id)
            .Select(c => c.Name)
            .ToListAsync()
            .ConfigureAwait(false);

        if (otherNames.Any(n => string.Equals(n, cleanName, StringComparison.OrdinalIgnoreCase)))
        {
            throw AppException.Conflict("Tên danh mục đã tồn tại");
        }

        existing.Name = cleanName;
        existing.Description = cleanDesc;
        await db.SaveChangesAsync().ConfigureAwait(false);

        var activeCount = await db.Products.CountAsync(p => p.CategoryId == id && p.IsActive).ConfigureAwait(false);
        return new CategoryDto(existing.Id, existing.Name, existing.Description, activeCount);
    }

    public async Task DeleteAsync(int id)
    {
        _session.RequireExecute(AppFunction.PRODUCT_CATALOG);
        if (id <= 0) throw AppException.BadRequest("ID danh mục không hợp lệ");

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var existing = await db.Categories.FirstOrDefaultAsync(c => c.Id == id).ConfigureAwait(false)
            ?? throw AppException.NotFound("Không tìm thấy danh mục sản phẩm");

        if (await db.Products.AnyAsync(p => p.CategoryId == id).ConfigureAwait(false))
        {
            throw AppException.Conflict("Không thể xóa danh mục đang có sản phẩm tham chiếu");
        }

        db.Categories.Remove(existing);
        await db.SaveChangesAsync().ConfigureAwait(false);
    }
}
