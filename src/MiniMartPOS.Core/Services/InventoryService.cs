using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Core.Services;

public interface IInventoryService
{
    Task<IReadOnlyList<PurchaseOrderDto>> GetPurchaseOrdersAsync(
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        int pageSize = 50);

    Task<PurchaseOrderDto> CreatePurchaseOrderAsync(CreatePurchaseOrderRequest request);
    Task<PurchaseOrderDto> UpdatePurchaseOrderStatusAsync(int id, PurchaseOrderStatus status);

    Task<IReadOnlyList<StockReceiptDto>> GetReceiptsAsync(
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        int pageSize = 50);

    Task<StockReceiptDto> CreateReceiptAsync(CreateStockReceiptRequest request);

    Task<IReadOnlyList<StockCheckDto>> GetStockChecksAsync(
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        int pageSize = 50);

    Task<StockCheckDto> CreateStockCheckAsync(CreateStockCheckRequest request);

    Task<IReadOnlyList<StockIssueDto>> GetStockIssuesAsync(
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        int pageSize = 50);

    Task<StockIssueDto> CreateStockIssueAsync(CreateStockIssueRequest request);

    Task<IReadOnlyList<ProductBatchDto>> GetExpiringBatchesAsync(int withinDays = 30);
}

public sealed class InventoryService : IInventoryService
{
    private readonly IDbContextFactory<MiniMartDbContext> _dbFactory;
    private readonly SessionContext _session;

    public InventoryService(IDbContextFactory<MiniMartDbContext> dbFactory, SessionContext session)
    {
        _dbFactory = dbFactory;
        _session = session;
    }

    // --- BM02: ĐƠN ĐẶT / ĐỀ NGHỊ NHẬP HÀNG ---
    public async Task<IReadOnlyList<PurchaseOrderDto>> GetPurchaseOrdersAsync(
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        int pageSize = 50)
    {
        _session.RequireRead(AppFunction.STOCK_RECEIPT);
        ValidateDateRange(fromDate, toDate);
        var (safePage, safePageSize) = NormalizePaging(page, pageSize);

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var query = db.PurchaseOrders.AsNoTracking()
            .Include(po => po.Creator)
            .Include(po => po.Items)
            .AsQueryable();

        if (fromDate.HasValue)
        {
            var fromStr = fromDate.Value.Date.ToString("yyyy-MM-dd 00:00:00");
            query = query.Where(po => string.Compare(po.CreatedAt, fromStr) >= 0);
        }
        if (toDate.HasValue)
        {
            var toStr = toDate.Value.Date.ToString("yyyy-MM-dd 23:59:59");
            query = query.Where(po => string.Compare(po.CreatedAt, toStr) <= 0);
        }

        var list = await query
            .OrderByDescending(po => po.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync()
            .ConfigureAwait(false);

        return list.Select(ToDto).ToList();
    }

    public async Task<PurchaseOrderDto> CreatePurchaseOrderAsync(CreatePurchaseOrderRequest request)
    {
        var user = _session.RequireExecute(AppFunction.STOCK_RECEIPT);
        if (request.Items is null || request.Items.Count == 0)
        {
            throw AppException.BadRequest("Đơn đặt nhập hàng phải có ít nhất 1 sản phẩm");
        }

        var mergedOrder = new List<int>();
        var mergedLines = new Dictionary<int, (decimal OrderedQty, decimal TotalLineCost)>();
        foreach (var item in request.Items)
        {
            if (item.ProductId <= 0) throw AppException.BadRequest("ID sản phẩm không hợp lệ");
            var qty = InventoryBatchHelper.RoundQty(item.OrderedQty);
            if (qty <= 0m) throw AppException.BadRequest("Số lượng đặt nhập phải > 0");
            if (item.EstimatedUnitCost < 0m) throw AppException.BadRequest("Đơn giá dự kiến phải >= 0");

            var roundedCost = Math.Round(item.EstimatedUnitCost, 0, MidpointRounding.AwayFromZero);
            var lineCost = Math.Round(qty * roundedCost, 0, MidpointRounding.AwayFromZero);
            if (!mergedLines.TryGetValue(item.ProductId, out var acc))
            {
                mergedOrder.Add(item.ProductId);
                mergedLines[item.ProductId] = (qty, lineCost);
            }
            else
            {
                mergedLines[item.ProductId] = (
                    InventoryBatchHelper.RoundQty(acc.OrderedQty + qty),
                    acc.TotalLineCost + lineCost);
            }
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        return await db.ExecuteInImmediateTransactionAsync(async () =>
        {
            var supplier = (request.SupplierName ?? string.Empty).Trim();
            int? supplierId = request.SupplierId;
            if (supplierId.HasValue)
            {
                var sup = await db.Suppliers.AsNoTracking()
                    .FirstOrDefaultAsync(s => s.Id == supplierId.Value)
                    .ConfigureAwait(false)
                    ?? throw AppException.NotFound("Không tìm thấy nhà cung cấp");
                if (string.IsNullOrWhiteSpace(supplier))
                {
                    supplier = sup.Name;
                }
            }
            if (supplier.Length < 2)
            {
                throw AppException.BadRequest("Tên nhà cung cấp không được để trống");
            }

            var products = await db.Products.AsNoTracking()
                .Where(p => mergedOrder.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id)
                .ConfigureAwait(false);

            decimal totalEstimated = 0m;
            foreach (var productId in mergedOrder)
            {
                if (!products.TryGetValue(productId, out var prod))
                {
                    throw AppException.NotFound($"Không tìm thấy sản phẩm ID={productId}");
                }
                if (!prod.IsActive)
                {
                    throw AppException.BadRequest($"Sản phẩm \"{prod.Name}\" đã ngừng kinh doanh, không thể đặt nhập");
                }
                totalEstimated += mergedLines[productId].TotalLineCost;
            }

            var prefix = $"DN{VietnamClock.TodayCodePart}-";
            var existingCodes = await db.PurchaseOrders.AsNoTracking()
                .Where(po => EF.Functions.Like(po.OrderCode, prefix + "%"))
                .Select(po => po.OrderCode)
                .ToListAsync()
                .ConfigureAwait(false);
            var code = NextSequenceCode(existingCodes, prefix);

            var po = new PurchaseOrder
            {
                OrderCode = code,
                SupplierId = supplierId,
                SupplierName = supplier,
                ExpectedDeliveryDate = string.IsNullOrWhiteSpace(request.ExpectedDeliveryDate)
                    ? null
                    : request.ExpectedDeliveryDate.Trim(),
                Note = (request.Note ?? string.Empty).Trim(),
                Status = PurchaseOrderStatus.DRAFT,
                TotalEstimatedAmount = Math.Round(totalEstimated, 0, MidpointRounding.AwayFromZero),
                CreatedBy = user.Id,
                CreatedAt = VietnamClock.NowTimestamp,
            };

            foreach (var productId in mergedOrder)
            {
                var prod = products[productId];
                var (qty, lineTotal) = mergedLines[productId];
                var estUnitCost = Math.Round(lineTotal / qty, 0, MidpointRounding.AwayFromZero);

                po.Items.Add(new PurchaseOrderItem
                {
                    ProductId = prod.Id,
                    ProductName = prod.Name,
                    Sku = prod.Sku,
                    Unit = prod.Unit,
                    OrderedQty = qty,
                    EstimatedUnitCost = estUnitCost,
                    LineTotal = lineTotal,
                });
            }

            db.PurchaseOrders.Add(po);
            await db.SaveChangesAsync().ConfigureAwait(false);

            var created = await db.PurchaseOrders.AsNoTracking()
                .Include(x => x.Creator)
                .Include(x => x.Items)
                .FirstAsync(x => x.Id == po.Id)
                .ConfigureAwait(false);
            return ToDto(created);
        }).ConfigureAwait(false);
    }

    public async Task<PurchaseOrderDto> UpdatePurchaseOrderStatusAsync(int id, PurchaseOrderStatus status)
    {
        _session.RequireAccountable(AppFunction.STOCK_RECEIPT);
        if (id <= 0) throw AppException.BadRequest("ID đơn đặt nhập hàng không hợp lệ");

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        return await db.ExecuteInImmediateTransactionAsync(async () =>
        {
            var po = await db.PurchaseOrders
                .Include(x => x.Creator)
                .Include(x => x.Items)
                .FirstOrDefaultAsync(x => x.Id == id)
                .ConfigureAwait(false)
                ?? throw AppException.NotFound("Không tìm thấy đơn đặt nhập hàng (BM02)");

            if (po.Status == PurchaseOrderStatus.RECEIVED)
            {
                throw AppException.Conflict("Đơn đặt nhập hàng đã được nhập kho (RECEIVED), không thể thay đổi trạng thái");
            }
            if (po.Status == PurchaseOrderStatus.CANCELLED)
            {
                throw AppException.Conflict("Đơn đặt nhập hàng đã bị hủy (CANCELLED), không thể thay đổi trạng thái");
            }
            if (status == PurchaseOrderStatus.DRAFT && po.Status != PurchaseOrderStatus.DRAFT)
            {
                throw AppException.BadRequest("Không thể chuyển ngược đơn đặt nhập hàng về trạng thái DRAFT");
            }

            po.Status = status;
            await db.SaveChangesAsync().ConfigureAwait(false);
            return ToDto(po);
        }).ConfigureAwait(false);
    }

    // --- BM03: PHIẾU NHẬP HÀNG ---
    public async Task<IReadOnlyList<StockReceiptDto>> GetReceiptsAsync(
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        int pageSize = 50)
    {
        _session.RequireRead(AppFunction.STOCK_RECEIPT);
        ValidateDateRange(fromDate, toDate);
        var (safePage, safePageSize) = NormalizePaging(page, pageSize);

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var query = db.StockReceipts.AsNoTracking()
            .Include(r => r.Creator)
            .Include(r => r.Items)
            .ThenInclude(i => i.Product)
            .AsQueryable();

        if (fromDate.HasValue)
        {
            var fromStr = fromDate.Value.Date.ToString("yyyy-MM-dd 00:00:00");
            query = query.Where(r => string.Compare(r.CreatedAt, fromStr) >= 0);
        }
        if (toDate.HasValue)
        {
            var toStr = toDate.Value.Date.ToString("yyyy-MM-dd 23:59:59");
            query = query.Where(r => string.Compare(r.CreatedAt, toStr) <= 0);
        }

        var list = await query
            .OrderByDescending(r => r.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync()
            .ConfigureAwait(false);

        return list.Select(ToDto).ToList();
    }

    public async Task<StockReceiptDto> CreateReceiptAsync(CreateStockReceiptRequest request)
    {
        var user = _session.RequireExecute(AppFunction.STOCK_RECEIPT);
        if (request.Items is null || request.Items.Count == 0)
        {
            throw AppException.BadRequest("Phiếu nhập phải có ít nhất 1 sản phẩm");
        }

        // Merge duplicate (ProductId, BatchCode, ExpiryDate) lines
        var mergedOrder = new List<(int ProductId, string? BatchCode, DateTime? ExpiryDate)>();
        var mergedLines = new Dictionary<(int ProductId, string? BatchCode, DateTime? ExpiryDate), (decimal Quantity, decimal TotalLineCost)>();
        foreach (var item in request.Items)
        {
            if (item.ProductId <= 0) throw AppException.BadRequest("ID sản phẩm không hợp lệ");
            var qty = InventoryBatchHelper.RoundQty(item.Quantity);
            if (qty <= 0m) throw AppException.BadRequest("Số lượng nhập phải > 0");
            if (item.UnitCost < 0m) throw AppException.BadRequest("Đơn giá nhập phải >= 0");

            var cleanBatch = string.IsNullOrWhiteSpace(item.BatchCode) ? null : item.BatchCode.Trim();
            var expDate = item.ExpiryDate?.Date;
            var key = (item.ProductId, cleanBatch, expDate);
            var roundedUnitCost = Math.Round(item.UnitCost, 0, MidpointRounding.AwayFromZero);
            var lineCost = Math.Round(qty * roundedUnitCost, 0, MidpointRounding.AwayFromZero);

            if (!mergedLines.TryGetValue(key, out var acc))
            {
                mergedOrder.Add(key);
                mergedLines[key] = (qty, lineCost);
            }
            else
            {
                mergedLines[key] = (
                    InventoryBatchHelper.RoundQty(acc.Quantity + qty),
                    acc.TotalLineCost + lineCost);
            }
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        return await db.ExecuteInImmediateTransactionAsync(async () =>
        {
            var supplier = (request.SupplierName ?? string.Empty).Trim();
            int? supplierId = request.SupplierId;
            if (supplierId.HasValue)
            {
                var sup = await db.Suppliers.AsNoTracking()
                    .FirstOrDefaultAsync(s => s.Id == supplierId.Value)
                    .ConfigureAwait(false)
                    ?? throw AppException.NotFound("Không tìm thấy nhà cung cấp");
                if (string.IsNullOrWhiteSpace(supplier))
                {
                    supplier = sup.Name;
                }
            }
            if (supplier.Length < 2)
            {
                throw AppException.BadRequest("Tên nhà cung cấp không được để trống");
            }

            PurchaseOrder? linkedPo = null;
            if (request.PurchaseOrderId.HasValue)
            {
                linkedPo = await db.PurchaseOrders
                    .FirstOrDefaultAsync(po => po.Id == request.PurchaseOrderId.Value)
                    .ConfigureAwait(false);
                if (linkedPo is null)
                {
                    throw AppException.NotFound("Không tìm thấy đơn đặt nhập hàng (BM02) tham chiếu");
                }
                if (linkedPo.Status == PurchaseOrderStatus.CANCELLED)
                {
                    throw AppException.Conflict("Đơn đặt nhập hàng tham chiếu đã bị hủy");
                }
                if (linkedPo.Status == PurchaseOrderStatus.RECEIVED)
                {
                    throw AppException.Conflict("Đơn đặt nhập hàng tham chiếu đã được nhập kho trước đó");
                }
            }

            var productIds = mergedOrder.Select(k => k.ProductId).Distinct().ToList();
            var products = await db.Products
                .Where(p => productIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id)
                .ConfigureAwait(false);

            decimal totalCost = 0m;
            foreach (var key in mergedOrder)
            {
                if (!products.TryGetValue(key.ProductId, out var prod))
                {
                    throw AppException.NotFound($"Không tìm thấy sản phẩm ID={key.ProductId}");
                }
                if (!prod.IsActive)
                {
                    throw AppException.BadRequest($"Sản phẩm \"{prod.Name}\" đã ngừng kinh doanh, không thể nhập kho");
                }
                totalCost += mergedLines[key].TotalLineCost;
            }

            var todayCode = VietnamClock.TodayCodePart;
            var prefix = $"PN{todayCode}-";
            var existingCodes = await db.StockReceipts.AsNoTracking()
                .Where(r => EF.Functions.Like(r.ReceiptCode, prefix + "%"))
                .Select(r => r.ReceiptCode)
                .ToListAsync()
                .ConfigureAwait(false);
            var code = NextSequenceCode(existingCodes, prefix);
            var nowText = VietnamClock.NowTimestamp;

            var receipt = new StockReceipt
            {
                ReceiptCode = code,
                CreatedBy = user.Id,
                PurchaseOrderId = linkedPo?.Id,
                PurchaseOrderCode = linkedPo?.OrderCode,
                SupplierId = supplierId ?? linkedPo?.SupplierId,
                SupplierName = supplier,
                TotalCost = Math.Round(totalCost, 0, MidpointRounding.AwayFromZero),
                Note = (request.Note ?? string.Empty).Trim(),
                CreatedAt = nowText,
            };

            var pendingBatches = new List<(Product Prod, decimal Qty, decimal UnitCost, string BatchCode, DateTime? ExpiryDate)>();
            var batchSeq = 1;
            foreach (var key in mergedOrder)
            {
                var (inQty, mergedLineCost) = mergedLines[key];
                var weightedUnitCost = Math.Round(mergedLineCost / inQty, 0, MidpointRounding.AwayFromZero);
                var prod = products[key.ProductId];
                var batchCode = key.BatchCode ?? $"LO-{prod.Sku}-{todayCode}-{batchSeq++:D2}";

                receipt.Items.Add(new StockReceiptItem
                {
                    ProductId = prod.Id,
                    Quantity = inQty,
                    UnitCost = weightedUnitCost,
                    LineTotal = mergedLineCost,
                    BatchCode = batchCode,
                    ExpiryDate = key.ExpiryDate
                });

                var oldQty = prod.StockQty;
                var oldCost = prod.CostPrice;
                var newQty = InventoryBatchHelper.RoundQty(oldQty + inQty);
                prod.CostPrice = newQty > 0m
                    ? Math.Round(((oldQty * oldCost) + mergedLineCost) / newQty, 0, MidpointRounding.AwayFromZero)
                    : weightedUnitCost;
                prod.StockQty = newQty;

                pendingBatches.Add((prod, inQty, weightedUnitCost, batchCode, key.ExpiryDate));
            }

            if (linkedPo is not null)
            {
                linkedPo.Status = PurchaseOrderStatus.RECEIVED;
            }

            db.StockReceipts.Add(receipt);
            await db.SaveChangesAsync().ConfigureAwait(false);

            foreach (var (prod, qty, unitCost, batchCode, expiryDate) in pendingBatches)
            {
                db.ProductBatches.Add(new ProductBatch
                {
                    ProductId = prod.Id,
                    BatchCode = batchCode,
                    ExpiryDate = expiryDate,
                    InitialQty = qty,
                    RemainingQty = qty,
                    UnitCost = unitCost,
                    StockReceiptId = receipt.Id,
                    ReceivedAt = nowText
                });
            }
            await db.SaveChangesAsync().ConfigureAwait(false);

            var created = await db.StockReceipts.AsNoTracking()
                .Include(r => r.Creator)
                .Include(r => r.Items)
                .ThenInclude(i => i.Product)
                .FirstAsync(r => r.Id == receipt.Id)
                .ConfigureAwait(false);
            return ToDto(created);
        }).ConfigureAwait(false);
    }

    // --- BM04: PHIẾU KIỂM KHO ---
    public async Task<IReadOnlyList<StockCheckDto>> GetStockChecksAsync(
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        int pageSize = 50)
    {
        _session.RequireRead(AppFunction.STOCK_CHECK);
        ValidateDateRange(fromDate, toDate);
        var (safePage, safePageSize) = NormalizePaging(page, pageSize);

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var query = db.StockChecks.AsNoTracking()
            .Include(c => c.Creator)
            .Include(c => c.Items)
            .ThenInclude(i => i.Product)
            .AsQueryable();

        if (fromDate.HasValue)
        {
            var fromStr = fromDate.Value.Date.ToString("yyyy-MM-dd 00:00:00");
            query = query.Where(c => string.Compare(c.CreatedAt, fromStr) >= 0);
        }
        if (toDate.HasValue)
        {
            var toStr = toDate.Value.Date.ToString("yyyy-MM-dd 23:59:59");
            query = query.Where(c => string.Compare(c.CreatedAt, toStr) <= 0);
        }

        var list = await query
            .OrderByDescending(c => c.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync()
            .ConfigureAwait(false);

        return list.Select(ToDto).ToList();
    }

    public async Task<StockCheckDto> CreateStockCheckAsync(CreateStockCheckRequest request)
    {
        var user = _session.RequireAccountable(AppFunction.STOCK_CHECK);
        if (request.Items is null || request.Items.Count == 0)
        {
            throw AppException.BadRequest("Phiếu kiểm kho phải có ít nhất 1 sản phẩm");
        }

        var seenProductIds = new HashSet<int>();
        foreach (var item in request.Items)
        {
            if (item.ProductId <= 0) throw AppException.BadRequest("ID sản phẩm không hợp lệ");
            if (item.ActualQty < 0m) throw AppException.BadRequest("Số lượng thực tế phải >= 0");
            if (!seenProductIds.Add(item.ProductId))
            {
                throw AppException.BadRequest($"Sản phẩm ID={item.ProductId} bị trùng lặp trong phiếu kiểm kho");
            }
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        return await db.ExecuteInImmediateTransactionAsync(async () =>
        {
            var productIds = seenProductIds.ToList();
            var products = await db.Products
                .Where(p => productIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id)
                .ConfigureAwait(false);

            var prefix = $"KK{VietnamClock.TodayCodePart}-";
            var existingCodes = await db.StockChecks.AsNoTracking()
                .Where(c => EF.Functions.Like(c.CheckCode, prefix + "%"))
                .Select(c => c.CheckCode)
                .ToListAsync()
                .ConfigureAwait(false);
            var code = NextSequenceCode(existingCodes, prefix);

            var check = new StockCheck
            {
                CheckCode = code,
                CreatedBy = user.Id,
                Note = (request.Note ?? string.Empty).Trim(),
                CreatedAt = VietnamClock.NowTimestamp,
            };

            foreach (var item in request.Items)
            {
                if (!products.TryGetValue(item.ProductId, out var prod))
                {
                    throw AppException.NotFound($"Không tìm thấy sản phẩm ID={item.ProductId}");
                }

                var systemQty = prod.StockQty;
                var actualQty = InventoryBatchHelper.RoundQty(item.ActualQty);
                var diffQty = InventoryBatchHelper.RoundQty(actualQty - systemQty);
                check.Items.Add(new StockCheckItem
                {
                    ProductId = prod.Id,
                    SystemQty = systemQty,
                    ActualQty = actualQty,
                    DiffQty = diffQty,
                    Reason = (item.Reason ?? string.Empty).Trim(),
                });

                prod.StockQty = actualQty;
            }

            db.StockChecks.Add(check);
            AuditLogWriter.AddEntry(
                db,
                _session,
                "STOCK_CHECK",
                "StockCheck",
                check.CheckCode,
                $"Duyệt cân bằng phiếu kiểm kho {check.CheckCode} ({check.Items.Count} mặt hàng)");
            await db.SaveChangesAsync().ConfigureAwait(false);

            var created = await db.StockChecks.AsNoTracking()
                .Include(c => c.Creator)
                .Include(c => c.Items)
                .ThenInclude(i => i.Product)
                .FirstAsync(c => c.Id == check.Id)
                .ConfigureAwait(false);
            return ToDto(created);
        }).ConfigureAwait(false);
    }

    // --- BM05: PHIẾU XUẤT HÀNG ---
    public async Task<IReadOnlyList<StockIssueDto>> GetStockIssuesAsync(
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        int pageSize = 50)
    {
        _session.RequireRead(AppFunction.STOCK_ISSUE);
        ValidateDateRange(fromDate, toDate);
        var (safePage, safePageSize) = NormalizePaging(page, pageSize);

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var query = db.StockIssues.AsNoTracking()
            .Include(i => i.Creator)
            .Include(i => i.Items)
            .ThenInclude(ii => ii.Product)
            .AsQueryable();

        if (fromDate.HasValue)
        {
            var fromStr = fromDate.Value.Date.ToString("yyyy-MM-dd 00:00:00");
            query = query.Where(i => string.Compare(i.CreatedAt, fromStr) >= 0);
        }
        if (toDate.HasValue)
        {
            var toStr = toDate.Value.Date.ToString("yyyy-MM-dd 23:59:59");
            query = query.Where(i => string.Compare(i.CreatedAt, toStr) <= 0);
        }

        var list = await query
            .OrderByDescending(i => i.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync()
            .ConfigureAwait(false);

        return list.Select(ToDto).ToList();
    }

    public async Task<StockIssueDto> CreateStockIssueAsync(CreateStockIssueRequest request)
    {
        var user = _session.RequireExecute(AppFunction.STOCK_ISSUE);
        if (request.Items is null || request.Items.Count == 0)
        {
            throw AppException.BadRequest("Phiếu xuất phải có ít nhất 1 sản phẩm");
        }

        var mergedQty = new Dictionary<int, decimal>();
        var mergedReasons = new Dictionary<int, List<string>>();
        var productOrder = new List<int>();
        foreach (var item in request.Items)
        {
            if (item.ProductId <= 0) throw AppException.BadRequest("ID sản phẩm không hợp lệ");
            var qty = InventoryBatchHelper.RoundQty(item.Quantity);
            if (qty <= 0m) throw AppException.BadRequest("Số lượng xuất phải > 0");
            if (!mergedQty.ContainsKey(item.ProductId))
            {
                productOrder.Add(item.ProductId);
                mergedReasons[item.ProductId] = [];
            }
            mergedQty[item.ProductId] = InventoryBatchHelper.RoundQty(mergedQty.GetValueOrDefault(item.ProductId, 0m) + qty);

            var cleanReason = (item.Reason ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(cleanReason) && !mergedReasons[item.ProductId].Contains(cleanReason))
            {
                mergedReasons[item.ProductId].Add(cleanReason);
            }
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        return await db.ExecuteInImmediateTransactionAsync(async () =>
        {
            var supplierName = string.IsNullOrWhiteSpace(request.SupplierName) ? null : request.SupplierName.Trim();
            int? supplierId = request.SupplierId;
            if (supplierId.HasValue)
            {
                var sup = await db.Suppliers.AsNoTracking()
                    .FirstOrDefaultAsync(s => s.Id == supplierId.Value)
                    .ConfigureAwait(false)
                    ?? throw AppException.NotFound("Không tìm thấy nhà cung cấp");
                supplierName ??= sup.Name;
            }

            var products = await db.Products
                .Where(p => productOrder.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id)
                .ConfigureAwait(false);

            decimal totalCost = 0m;
            var resolved = new List<(Product Prod, decimal Qty, decimal UnitCost, decimal LineTotal, string? Reason)>();

            foreach (var productId in productOrder)
            {
                var qty = mergedQty[productId];
                if (!products.TryGetValue(productId, out var prod))
                {
                    throw AppException.NotFound($"Không tìm thấy sản phẩm ID={productId}");
                }
                if (prod.StockQty < qty)
                {
                    throw AppException.Conflict(
                        $"Sản phẩm \"{prod.Name}\" không đủ tồn kho để xuất (Còn: {prod.StockQty:0.###}, Yêu cầu xuất: {qty:0.###})");
                }

                var unitCost = Math.Round(prod.CostPrice, 0, MidpointRounding.AwayFromZero);
                var lineTotal = Math.Round(qty * unitCost, 0, MidpointRounding.AwayFromZero);
                totalCost += lineTotal;
                var combinedReason = mergedReasons[productId].Count > 0
                    ? string.Join("; ", mergedReasons[productId])
                    : null;
                resolved.Add((prod, qty, unitCost, lineTotal, combinedReason));
            }

            var prefix = $"PX{VietnamClock.TodayCodePart}-";
            var existingCodes = await db.StockIssues.AsNoTracking()
                .Where(i => EF.Functions.Like(i.IssueCode, prefix + "%"))
                .Select(i => i.IssueCode)
                .ToListAsync()
                .ConfigureAwait(false);
            var code = NextSequenceCode(existingCodes, prefix);

            var issue = new StockIssue
            {
                IssueCode = code,
                CreatedBy = user.Id,
                IssueType = request.IssueType,
                SupplierId = supplierId,
                SupplierName = supplierName,
                TotalCost = Math.Round(totalCost, 0, MidpointRounding.AwayFromZero),
                Note = (request.Note ?? string.Empty).Trim(),
                CreatedAt = VietnamClock.NowTimestamp,
            };

            foreach (var (prod, qty, unitCost, lineTotal, reason) in resolved)
            {
                issue.Items.Add(new StockIssueItem
                {
                    ProductId = prod.Id,
                    Quantity = qty,
                    UnitCost = unitCost,
                    LineTotal = lineTotal,
                    Reason = reason,
                });
                prod.StockQty = InventoryBatchHelper.RoundQty(prod.StockQty - qty);
                await InventoryBatchHelper.DeductFefoAsync(db, prod.Id, qty).ConfigureAwait(false);
            }

            db.StockIssues.Add(issue);
            AuditLogWriter.AddEntry(
                db,
                _session,
                "STOCK_ISSUE",
                "StockIssue",
                issue.IssueCode,
                $"Xuất kho {issue.IssueCode} ({issue.IssueType}) · Tổng giá vốn: {issue.TotalCost:N0} đ");
            await db.SaveChangesAsync().ConfigureAwait(false);

            var created = await db.StockIssues.AsNoTracking()
                .Include(i => i.Creator)
                .Include(i => i.Items)
                .ThenInclude(ii => ii.Product)
                .FirstAsync(i => i.Id == issue.Id)
                .ConfigureAwait(false);
            return ToDto(created);
        }).ConfigureAwait(false);
    }

    // --- FEFO: CẢNH BÁO LÔ CẬN DATE / HẾT HẠN ---
    public async Task<IReadOnlyList<ProductBatchDto>> GetExpiringBatchesAsync(int withinDays = 30)
    {
        _session.RequireAuthenticated();
        if (!_session.HasReadAccess(AppFunction.STOCK_RECEIPT) &&
            !_session.HasReadAccess(AppFunction.STOCK_CHECK) &&
            !_session.HasReadAccess(AppFunction.STOCK_ISSUE) &&
            !_session.HasReadAccess(AppFunction.REPORTS_ANALYTICS) &&
            !_session.HasReadAccess(AppFunction.PRODUCT_CATALOG))
        {
            throw AppException.Forbidden("Tài khoản chưa được cấp quyền xem cảnh báo hạn sử dụng (FEFO)");
        }

        var safeDays = Math.Max(0, withinDays);
        var today = VietnamClock.Now.Date;
        var cutoff = today.AddDays(safeDays);

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var batches = await db.ProductBatches.AsNoTracking()
            .Include(b => b.Product)
            .Where(b => b.RemainingQty > 0m && b.ExpiryDate != null)
            .ToListAsync()
            .ConfigureAwait(false);

        return batches
            .Where(b => b.ExpiryDate!.Value.Date <= cutoff)
            .OrderBy(b => b.ExpiryDate!.Value.Date)
            .ThenBy(b => b.Id)
            .Select(b =>
            {
                var daysLeft = (int)(b.ExpiryDate!.Value.Date - today).TotalDays;
                return new ProductBatchDto(
                    b.Id,
                    b.ProductId,
                    b.Product?.Sku ?? string.Empty,
                    b.Product?.Name ?? string.Empty,
                    b.Product?.Unit ?? string.Empty,
                    b.BatchCode,
                    b.ExpiryDate,
                    b.InitialQty,
                    b.RemainingQty,
                    b.UnitCost,
                    b.StockReceiptId,
                    b.ReceivedAt,
                    daysLeft,
                    daysLeft < 0);
            })
            .ToList();
    }

    private static void ValidateDateRange(DateTime? fromDate, DateTime? toDate)
    {
        if (fromDate.HasValue && toDate.HasValue && fromDate.Value.Date > toDate.Value.Date)
        {
            throw AppException.BadRequest("Ngày bắt đầu không được lớn hơn ngày kết thúc");
        }
    }

    private static (int Page, int PageSize) NormalizePaging(int page, int pageSize) =>
        (Math.Max(1, page), Math.Clamp(pageSize, 1, 200));

    private static string NextSequenceCode(IEnumerable<string> existingCodes, string prefix)
    {
        var maxSeq = 0;
        foreach (var code in existingCodes)
        {
            if (code.Length > prefix.Length &&
                int.TryParse(code.AsSpan(prefix.Length), out var seq) &&
                seq > maxSeq)
            {
                maxSeq = seq;
            }
        }
        return $"{prefix}{(maxSeq + 1):D4}";
    }

    private static PurchaseOrderDto ToDto(PurchaseOrder po) =>
        new(
            po.Id,
            po.OrderCode,
            po.SupplierName,
            po.ExpectedDeliveryDate,
            po.Note,
            po.Status,
            po.TotalEstimatedAmount,
            po.CreatedBy,
            po.Creator?.FullName ?? string.Empty,
            po.CreatedAt,
            po.Items.Select(i => new PurchaseOrderItemDto(
                i.Id,
                i.PurchaseOrderId,
                i.ProductId,
                i.ProductName,
                i.Sku,
                i.Unit,
                i.OrderedQty,
                i.EstimatedUnitCost,
                i.LineTotal)).ToList(),
            po.SupplierId);

    private static StockReceiptDto ToDto(StockReceipt r) =>
        new(
            r.Id,
            r.ReceiptCode,
            r.CreatedBy,
            r.Creator?.FullName ?? string.Empty,
            r.SupplierName,
            r.TotalCost,
            r.Note,
            r.CreatedAt,
            r.Items.Select(i => new StockReceiptItemDto(
                i.Id,
                i.ReceiptId,
                i.ProductId,
                i.Product?.Name ?? string.Empty,
                i.Product?.Sku ?? string.Empty,
                i.Product?.Unit ?? string.Empty,
                i.Quantity,
                i.UnitCost,
                i.LineTotal,
                i.BatchCode,
                i.ExpiryDate)).ToList(),
            r.PurchaseOrderId,
            r.PurchaseOrderCode,
            r.SupplierId);

    private static StockCheckDto ToDto(StockCheck c) =>
        new(
            c.Id,
            c.CheckCode,
            c.CreatedBy,
            c.Creator?.FullName ?? string.Empty,
            c.Note,
            c.CreatedAt,
            c.Items.Select(i => new StockCheckItemDto(
                i.Id,
                i.CheckId,
                i.ProductId,
                i.Product?.Name ?? string.Empty,
                i.Product?.Sku ?? string.Empty,
                i.Product?.Unit ?? string.Empty,
                i.SystemQty,
                i.ActualQty,
                i.DiffQty,
                i.Reason)).ToList());

    private static StockIssueDto ToDto(StockIssue s) =>
        new(
            s.Id,
            s.IssueCode,
            s.CreatedBy,
            s.Creator?.FullName ?? string.Empty,
            s.IssueType,
            s.TotalCost,
            s.Note,
            s.CreatedAt,
            s.Items.Select(i => new StockIssueItemDto(
                i.Id,
                i.IssueId,
                i.ProductId,
                i.Product?.Name ?? string.Empty,
                i.Product?.Sku ?? string.Empty,
                i.Product?.Unit ?? string.Empty,
                i.Quantity,
                i.UnitCost,
                i.LineTotal,
                i.Reason)).ToList(),
            s.SupplierName,
            s.SupplierId);
}
