using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Core.Services;

public interface IProductService
{
    Task<IReadOnlyList<ProductDto>> GetProductsAsync(
        string? search = null,
        int? categoryId = null,
        bool lowStockOnly = false,
        bool activeOnly = false);

    Task<ProductDto> FindByBarcodeOrSkuAsync(string code);
    Task<ProductDto> CreateAsync(CreateProductRequest request);
    Task<ProductDto> UpdateAsync(int id, UpdateProductRequest request);
    Task SoftDeleteAsync(int id);
}

public sealed class ProductService : IProductService
{
    private readonly IDbContextFactory<MiniMartDbContext> _dbFactory;
    private readonly SessionContext _session;

    public ProductService(IDbContextFactory<MiniMartDbContext> dbFactory, SessionContext session)
    {
        _dbFactory = dbFactory;
        _session = session;
    }

    public async Task<IReadOnlyList<ProductDto>> GetProductsAsync(
        string? search = null,
        int? categoryId = null,
        bool lowStockOnly = false,
        bool activeOnly = false)
    {
        _session.RequireRead(AppFunction.PRODUCT_CATALOG);
        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var query = db.Products.AsNoTracking().Include(p => p.Category).AsQueryable();

        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            var pattern = $"%{term}%";
            query = query.Where(p =>
                EF.Functions.Like(p.Name, pattern) ||
                EF.Functions.Like(p.Sku, pattern) ||
                (p.Barcode != null && EF.Functions.Like(p.Barcode, pattern)));
        }

        if (categoryId.HasValue && categoryId.Value > 0)
        {
            query = query.Where(p => p.CategoryId == categoryId.Value);
        }

        if (lowStockOnly)
        {
            query = query.Where(p => p.StockQty <= p.MinStock && p.IsActive);
        }

        if (activeOnly)
        {
            query = query.Where(p => p.IsActive);
        }

        var items = await query
            .OrderByDescending(p => p.IsActive)
            .ThenByDescending(p => p.Id)
            .ToListAsync()
            .ConfigureAwait(false);

        return items.Select(ToDto).ToList();
    }

    public async Task<ProductDto> FindByBarcodeOrSkuAsync(string code)
    {
        _session.RequireRead(AppFunction.PRODUCT_CATALOG);
        var clean = (code ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(clean))
        {
            throw AppException.BadRequest("Mã vạch / SKU không được để trống");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var prod = await db.Products.AsNoTracking()
            .Include(p => p.Category)
            .FirstOrDefaultAsync(p => (p.Barcode == clean || p.Sku == clean) && p.IsActive)
            .ConfigureAwait(false);

        if (prod is null)
        {
            throw AppException.NotFound($"Không tìm thấy sản phẩm với mã \"{clean}\"");
        }

        return ToDto(prod);
    }

    public async Task<ProductDto> CreateAsync(CreateProductRequest request)
    {
        _session.RequireExecute(AppFunction.PRODUCT_CATALOG);

        var sku = (request.Sku ?? string.Empty).Trim();
        var name = (request.Name ?? string.Empty).Trim();
        var unit = string.IsNullOrWhiteSpace(request.Unit) ? "Cái" : request.Unit.Trim();
        var cleanBarcode = string.IsNullOrWhiteSpace(request.Barcode) ? null : request.Barcode.Trim();

        if (sku.Length < 2) throw AppException.BadRequest("Mã SKU không được để trống");
        if (name.Length < 2) throw AppException.BadRequest("Tên sản phẩm phải có ít nhất 2 ký tự");
        if (request.CostPrice < 0) throw AppException.BadRequest("Giá nhập phải >= 0");
        if (request.SalePrice < 0) throw AppException.BadRequest("Giá bán phải >= 0");
        if (request.StockQty < 0) throw AppException.BadRequest("Tồn kho phải >= 0");
        if (request.MinStock < 0) throw AppException.BadRequest("Tồn kho tối thiểu phải >= 0");

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var categoryExists = await db.Categories.AnyAsync(c => c.Id == request.CategoryId).ConfigureAwait(false);
        if (!categoryExists)
        {
            throw AppException.NotFound("Không tìm thấy danh mục sản phẩm");
        }

        if (await db.Products.AnyAsync(p => p.Sku == sku).ConfigureAwait(false))
        {
            throw AppException.Conflict($"Mã SKU \"{sku}\" đã tồn tại");
        }

        if (cleanBarcode is not null && await db.Products.AnyAsync(p => p.Barcode == cleanBarcode).ConfigureAwait(false))
        {
            throw AppException.Conflict($"Mã vạch \"{cleanBarcode}\" đã tồn tại");
        }

        var entity = new Product
        {
            CategoryId = request.CategoryId,
            Sku = sku,
            Barcode = cleanBarcode,
            Name = name,
            Unit = unit,
            CostPrice = Math.Round(request.CostPrice, 0, MidpointRounding.AwayFromZero),
            SalePrice = Math.Round(request.SalePrice, 0, MidpointRounding.AwayFromZero),
            StockQty = request.StockQty,
            MinStock = request.MinStock,
            IsActive = request.IsActive,
            CreatedAt = VietnamClock.NowTimestamp
        };

        db.Products.Add(entity);
        await db.SaveChangesAsync().ConfigureAwait(false);

        var created = await db.Products.AsNoTracking()
            .Include(p => p.Category)
            .FirstAsync(p => p.Id == entity.Id)
            .ConfigureAwait(false);
        return ToDto(created);
    }

    public async Task<ProductDto> UpdateAsync(int id, UpdateProductRequest request)
    {
        _session.RequireExecute(AppFunction.PRODUCT_CATALOG);
        if (id <= 0) throw AppException.BadRequest("ID sản phẩm không hợp lệ");

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var existing = await db.Products.FirstOrDefaultAsync(p => p.Id == id).ConfigureAwait(false);
        if (existing is null)
        {
            throw AppException.NotFound("Không tìm thấy sản phẩm");
        }

        if (request.StockQty.HasValue && request.StockQty.Value != existing.StockQty)
        {
            throw AppException.BadRequest("Không được sửa trực tiếp tồn kho. Vui lòng lập phiếu Nhập/Kiểm/Xuất kho (BM03–BM05).");
        }

        var nextCategoryId = request.CategoryId ?? existing.CategoryId;
        if (!await db.Categories.AnyAsync(c => c.Id == nextCategoryId).ConfigureAwait(false))
        {
            throw AppException.NotFound("Không tìm thấy danh mục");
        }

        var nextSku = request.Sku is not null ? request.Sku.Trim() : existing.Sku;
        if (nextSku.Length < 2) throw AppException.BadRequest("Mã SKU không được để trống");

        if (await db.Products.AnyAsync(p => p.Sku == nextSku && p.Id != id).ConfigureAwait(false))
        {
            throw AppException.Conflict($"Mã SKU \"{nextSku}\" đã thuộc về sản phẩm khác");
        }

        string? nextBarcode = existing.Barcode;
        if (request.ClearBarcode)
        {
            nextBarcode = null;
        }
        else if (request.Barcode is not null)
        {
            nextBarcode = string.IsNullOrWhiteSpace(request.Barcode) ? null : request.Barcode.Trim();
        }

        if (nextBarcode is not null && await db.Products.AnyAsync(p => p.Barcode == nextBarcode && p.Id != id).ConfigureAwait(false))
        {
            throw AppException.Conflict($"Mã vạch \"{nextBarcode}\" đã thuộc về sản phẩm khác");
        }

        if (request.Name is not null)
        {
            var trimmedName = request.Name.Trim();
            if (trimmedName.Length < 2) throw AppException.BadRequest("Tên sản phẩm phải có ít nhất 2 ký tự");
            existing.Name = trimmedName;
        }

        if (request.Unit is not null)
        {
            var trimmedUnit = request.Unit.Trim();
            if (trimmedUnit.Length < 1) throw AppException.BadRequest("Đơn vị tính không được để trống");
            existing.Unit = trimmedUnit;
        }

        if (request.CostPrice.HasValue)
        {
            if (request.CostPrice.Value < 0) throw AppException.BadRequest("Giá nhập phải >= 0");
            existing.CostPrice = Math.Round(request.CostPrice.Value, 0, MidpointRounding.AwayFromZero);
        }

        if (request.SalePrice.HasValue)
        {
            if (request.SalePrice.Value < 0) throw AppException.BadRequest("Giá bán phải >= 0");
            existing.SalePrice = Math.Round(request.SalePrice.Value, 0, MidpointRounding.AwayFromZero);
        }

        if (request.MinStock.HasValue)
        {
            if (request.MinStock.Value < 0) throw AppException.BadRequest("Tồn kho tối thiểu phải >= 0");
            existing.MinStock = request.MinStock.Value;
        }

        if (request.IsActive.HasValue)
        {
            existing.IsActive = request.IsActive.Value;
        }

        existing.CategoryId = nextCategoryId;
        existing.Sku = nextSku;
        existing.Barcode = nextBarcode;

        await db.SaveChangesAsync().ConfigureAwait(false);

        var updated = await db.Products.AsNoTracking()
            .Include(p => p.Category)
            .FirstAsync(p => p.Id == id)
            .ConfigureAwait(false);
        return ToDto(updated);
    }

    public async Task SoftDeleteAsync(int id)
    {
        _session.RequireExecute(AppFunction.PRODUCT_CATALOG);
        if (id <= 0) throw AppException.BadRequest("ID sản phẩm không hợp lệ");

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var existing = await db.Products.FirstOrDefaultAsync(p => p.Id == id).ConfigureAwait(false);
        if (existing is null)
        {
            throw AppException.NotFound("Không tìm thấy sản phẩm");
        }

        existing.IsActive = false;
        await db.SaveChangesAsync().ConfigureAwait(false);
    }

    private static ProductDto ToDto(Product p) =>
        new(
            p.Id,
            p.CategoryId,
            p.Category?.Name ?? string.Empty,
            p.Sku,
            p.Barcode,
            p.Name,
            p.Unit,
            p.CostPrice,
            p.SalePrice,
            p.StockQty,
            p.MinStock,
            p.IsActive,
            p.CreatedAt);
}
