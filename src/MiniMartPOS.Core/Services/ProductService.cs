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
    Task<ProductScanResultDto> FindByBarcodeWithUnitAsync(string code);
    Task<ProductDto> CreateAsync(CreateProductRequest request);
    Task<ProductDto> UpdateAsync(int id, UpdateProductRequest request);
    Task SoftDeleteAsync(int id);

    Task<IReadOnlyList<ProductUnitDto>> GetUnitsAsync(int productId);
    Task<ProductUnitDto> AddUnitAsync(int productId, SaveProductUnitRequest request);
    Task DeleteUnitAsync(int unitId);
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
        var query = db.Products.AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Units)
            .AsQueryable();

        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            var pattern = $"%{term}%";
            query = query.Where(p =>
                EF.Functions.Like(p.Name, pattern) ||
                EF.Functions.Like(p.Sku, pattern) ||
                (p.Barcode != null && EF.Functions.Like(p.Barcode, pattern)) ||
                p.Units.Any(u => u.UnitBarcode != null && EF.Functions.Like(u.UnitBarcode, pattern)));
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
        var scan = await FindByBarcodeWithUnitAsync(code).ConfigureAwait(false);
        return scan.Product;
    }

    public async Task<ProductScanResultDto> FindByBarcodeWithUnitAsync(string code)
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
            .Include(p => p.Units)
            .FirstOrDefaultAsync(p => (p.Barcode == clean || p.Sku == clean) && p.IsActive)
            .ConfigureAwait(false);

        if (prod is not null)
        {
            return new ProductScanResultDto(ToDto(prod), null);
        }

        var unit = await db.ProductUnits.AsNoTracking()
            .FirstOrDefaultAsync(u => u.UnitBarcode == clean)
            .ConfigureAwait(false);

        if (unit is not null)
        {
            var unitProd = await db.Products.AsNoTracking()
                .Include(p => p.Category)
                .Include(p => p.Units)
                .FirstOrDefaultAsync(p => p.Id == unit.ProductId && p.IsActive)
                .ConfigureAwait(false);

            if (unitProd is not null)
            {
                return new ProductScanResultDto(ToDto(unitProd), ToUnitDto(unit));
            }
        }

        throw AppException.NotFound($"Không tìm thấy sản phẩm với mã \"{clean}\"");
    }

    public async Task<ProductDto> CreateAsync(CreateProductRequest request)
    {
        _session.RequireExecute(AppFunction.PRODUCT_CATALOG);

        var sku = (request.Sku ?? string.Empty).Trim();
        var name = (request.Name ?? string.Empty).Trim();
        var unit = string.IsNullOrWhiteSpace(request.Unit) ? "Cái" : request.Unit.Trim();
        var cleanBarcode = string.IsNullOrWhiteSpace(request.Barcode) ? null : request.Barcode.Trim();
        var stockQty = InventoryBatchHelper.RoundQty(request.StockQty);
        var minStock = InventoryBatchHelper.RoundQty(request.MinStock);

        if (sku.Length < 2) throw AppException.BadRequest("Mã SKU không được để trống");
        if (name.Length < 2) throw AppException.BadRequest("Tên sản phẩm phải có ít nhất 2 ký tự");
        if (request.CostPrice < 0) throw AppException.BadRequest("Giá nhập phải >= 0");
        if (request.SalePrice < 0) throw AppException.BadRequest("Giá bán phải >= 0");
        if (stockQty < 0) throw AppException.BadRequest("Tồn kho phải >= 0");
        if (minStock < 0) throw AppException.BadRequest("Tồn kho tối thiểu phải >= 0");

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

        if (cleanBarcode is not null &&
            (await db.Products.AnyAsync(p => p.Barcode == cleanBarcode).ConfigureAwait(false) ||
             await db.ProductUnits.AnyAsync(u => u.UnitBarcode == cleanBarcode).ConfigureAwait(false)))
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
            StockQty = stockQty,
            MinStock = minStock,
            IsActive = request.IsActive,
            CreatedAt = VietnamClock.NowTimestamp
        };

        db.Products.Add(entity);
        await db.SaveChangesAsync().ConfigureAwait(false);

        var created = await db.Products.AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Units)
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

        if (request.StockQty.HasValue && InventoryBatchHelper.RoundQty(request.StockQty.Value) != existing.StockQty)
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

        if (nextBarcode is not null &&
            (await db.Products.AnyAsync(p => p.Barcode == nextBarcode && p.Id != id).ConfigureAwait(false) ||
             await db.ProductUnits.AnyAsync(u => u.UnitBarcode == nextBarcode).ConfigureAwait(false)))
        {
            throw AppException.Conflict($"Mã vạch \"{nextBarcode}\" đã thuộc về sản phẩm khác");
        }

        var oldCost = existing.CostPrice;
        var oldSale = existing.SalePrice;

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
            var nextMin = InventoryBatchHelper.RoundQty(request.MinStock.Value);
            if (nextMin < 0) throw AppException.BadRequest("Tồn kho tối thiểu phải >= 0");
            existing.MinStock = nextMin;
        }

        if (request.IsActive.HasValue)
        {
            existing.IsActive = request.IsActive.Value;
        }

        existing.CategoryId = nextCategoryId;
        existing.Sku = nextSku;
        existing.Barcode = nextBarcode;

        if (existing.CostPrice != oldCost || existing.SalePrice != oldSale)
        {
            AuditLogWriter.AddEntry(
                db,
                _session,
                "PRICE_CHANGE",
                "Product",
                existing.Sku,
                $"Đổi giá {existing.Sku} ({existing.Name}): Giá vốn {oldCost:N0} -> {existing.CostPrice:N0} đ · Giá bán {oldSale:N0} -> {existing.SalePrice:N0} đ");
        }

        await db.SaveChangesAsync().ConfigureAwait(false);

        var updated = await db.Products.AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Units)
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

    public async Task<IReadOnlyList<ProductUnitDto>> GetUnitsAsync(int productId)
    {
        _session.RequireRead(AppFunction.PRODUCT_CATALOG);
        if (productId <= 0) throw AppException.BadRequest("ID sản phẩm không hợp lệ");

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var list = await db.ProductUnits.AsNoTracking()
            .Where(u => u.ProductId == productId)
            .OrderBy(u => u.ConversionFactor)
            .ToListAsync()
            .ConfigureAwait(false);
        return list.Select(ToUnitDto).ToList();
    }

    public async Task<ProductUnitDto> AddUnitAsync(int productId, SaveProductUnitRequest request)
    {
        _session.RequireExecute(AppFunction.PRODUCT_CATALOG);
        if (productId <= 0) throw AppException.BadRequest("ID sản phẩm không hợp lệ");

        var unitName = (request.UnitName ?? string.Empty).Trim();
        var factor = InventoryBatchHelper.RoundQty(request.ConversionFactor);
        var barcode = string.IsNullOrWhiteSpace(request.UnitBarcode) ? null : request.UnitBarcode.Trim();
        var salePrice = Math.Round(request.UnitSalePrice, 0, MidpointRounding.AwayFromZero);

        if (unitName.Length < 1) throw AppException.BadRequest("Tên đơn vị quy đổi không được để trống");
        if (factor <= 0m) throw AppException.BadRequest("Hệ số quy đổi phải > 0");
        if (salePrice < 0m) throw AppException.BadRequest("Giá bán theo đơn vị quy đổi phải >= 0");

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == productId).ConfigureAwait(false)
            ?? throw AppException.NotFound("Không tìm thấy sản phẩm");

        if (barcode is not null &&
            (await db.ProductUnits.AnyAsync(u => u.UnitBarcode == barcode).ConfigureAwait(false) ||
             await db.Products.AnyAsync(p => p.Barcode == barcode).ConfigureAwait(false)))
        {
            throw AppException.Conflict($"Mã vạch đơn vị \"{barcode}\" đã tồn tại");
        }

        var entity = new ProductUnit
        {
            ProductId = product.Id,
            UnitName = unitName,
            ConversionFactor = factor,
            UnitBarcode = barcode,
            UnitSalePrice = salePrice
        };

        db.ProductUnits.Add(entity);
        await db.SaveChangesAsync().ConfigureAwait(false);
        return ToUnitDto(entity);
    }

    public async Task DeleteUnitAsync(int unitId)
    {
        _session.RequireExecute(AppFunction.PRODUCT_CATALOG);
        if (unitId <= 0) throw AppException.BadRequest("ID đơn vị quy đổi không hợp lệ");

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var existing = await db.ProductUnits.FirstOrDefaultAsync(u => u.Id == unitId).ConfigureAwait(false)
            ?? throw AppException.NotFound("Không tìm thấy đơn vị quy đổi");

        db.ProductUnits.Remove(existing);
        await db.SaveChangesAsync().ConfigureAwait(false);
    }

    private static ProductUnitDto ToUnitDto(ProductUnit u) =>
        new(u.Id, u.ProductId, u.UnitName, u.ConversionFactor, u.UnitBarcode, u.UnitSalePrice);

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
            p.CreatedAt,
            p.Units.OrderBy(u => u.ConversionFactor).Select(ToUnitDto).ToList());
}
