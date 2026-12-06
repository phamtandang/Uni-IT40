using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Core.Services;

public interface IInventoryService
{
    Task<IReadOnlyList<StockReceiptDto>> GetReceiptsAsync();
    Task<StockReceiptDto> CreateReceiptAsync(CreateStockReceiptRequest request);

    Task<IReadOnlyList<StockCheckDto>> GetStockChecksAsync();
    Task<StockCheckDto> CreateStockCheckAsync(CreateStockCheckRequest request);

    Task<IReadOnlyList<StockIssueDto>> GetStockIssuesAsync();
    Task<StockIssueDto> CreateStockIssueAsync(CreateStockIssueRequest request);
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

    // --- BM03: PHIẾU NHẬP HÀNG ---
    public async Task<IReadOnlyList<StockReceiptDto>> GetReceiptsAsync()
    {
        _session.RequireRead(AppFunction.STOCK_RECEIPT);
        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var list = await db.StockReceipts.AsNoTracking()
            .Include(r => r.Creator)
            .Include(r => r.Items)
            .ThenInclude(i => i.Product)
            .OrderByDescending(r => r.Id)
            .Take(100)
            .ToListAsync()
            .ConfigureAwait(false);

        return list.Select(ToDto).ToList();
    }

    public async Task<StockReceiptDto> CreateReceiptAsync(CreateStockReceiptRequest request)
    {
        var user = _session.RequireExecute(AppFunction.STOCK_RECEIPT);
        var supplier = (request.SupplierName ?? string.Empty).Trim();
        if (supplier.Length < 2)
        {
            throw AppException.BadRequest("Tên nhà cung cấp không được để trống");
        }
        if (request.Items is null || request.Items.Count == 0)
        {
            throw AppException.BadRequest("Phiếu nhập phải có ít nhất 1 sản phẩm");
        }

        // Merge duplicate ProductId lines: sum quantity and compute weighted line cost
        var mergedOrder = new List<int>();
        var mergedLines = new Dictionary<int, (int Quantity, decimal TotalLineCost)>();
        foreach (var item in request.Items)
        {
            if (item.ProductId <= 0) throw AppException.BadRequest("ID sản phẩm không hợp lệ");
            if (item.Quantity <= 0) throw AppException.BadRequest("Số lượng nhập phải > 0");
            if (item.UnitCost < 0) throw AppException.BadRequest("Đơn giá nhập phải >= 0");

            var roundedUnitCost = Math.Round(item.UnitCost, 0, MidpointRounding.AwayFromZero);
            var lineCost = Math.Round(item.Quantity * roundedUnitCost, 0, MidpointRounding.AwayFromZero);
            if (!mergedLines.TryGetValue(item.ProductId, out var acc))
            {
                mergedOrder.Add(item.ProductId);
                mergedLines[item.ProductId] = (item.Quantity, lineCost);
            }
            else
            {
                mergedLines[item.ProductId] = (acc.Quantity + item.Quantity, acc.TotalLineCost + lineCost);
            }
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        return await db.ExecuteInImmediateTransactionAsync(async () =>
        {
            var products = await db.Products
                .Where(p => mergedOrder.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id)
                .ConfigureAwait(false);

            decimal totalCost = 0m;
            foreach (var productId in mergedOrder)
            {
                if (!products.TryGetValue(productId, out var prod))
                {
                    throw AppException.NotFound($"Không tìm thấy sản phẩm ID={productId}");
                }
                if (!prod.IsActive)
                {
                    throw AppException.BadRequest($"Sản phẩm \"{prod.Name}\" đã ngừng kinh doanh, không thể nhập kho");
                }
                totalCost += mergedLines[productId].TotalLineCost;
            }

            var prefix = $"PN{VietnamClock.TodayCodePart}-";
            var existingCodes = await db.StockReceipts.AsNoTracking()
                .Where(r => EF.Functions.Like(r.ReceiptCode, prefix + "%"))
                .Select(r => r.ReceiptCode)
                .ToListAsync()
                .ConfigureAwait(false);
            var code = NextSequenceCode(existingCodes, prefix);

            var receipt = new StockReceipt
            {
                ReceiptCode = code,
                CreatedBy = user.Id,
                SupplierName = supplier,
                TotalCost = Math.Round(totalCost, 0, MidpointRounding.AwayFromZero),
                Note = (request.Note ?? string.Empty).Trim(),
                CreatedAt = VietnamClock.NowTimestamp,
            };

            foreach (var productId in mergedOrder)
            {
                var (inQty, mergedLineCost) = mergedLines[productId];
                var weightedUnitCost = Math.Round(mergedLineCost / inQty, 0, MidpointRounding.AwayFromZero);

                receipt.Items.Add(new StockReceiptItem
                {
                    ProductId = productId,
                    Quantity = inQty,
                    UnitCost = weightedUnitCost,
                    LineTotal = mergedLineCost,
                });

                var prod = products[productId];
                var oldQty = prod.StockQty;
                var oldCost = prod.CostPrice;
                var newQty = oldQty + inQty;
                prod.CostPrice = newQty > 0
                    ? Math.Round(((oldQty * oldCost) + mergedLineCost) / newQty, 0, MidpointRounding.AwayFromZero)
                    : weightedUnitCost;
                prod.StockQty = newQty;
            }

            db.StockReceipts.Add(receipt);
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
    public async Task<IReadOnlyList<StockCheckDto>> GetStockChecksAsync()
    {
        _session.RequireRead(AppFunction.STOCK_CHECK);
        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var list = await db.StockChecks.AsNoTracking()
            .Include(c => c.Creator)
            .Include(c => c.Items)
            .ThenInclude(i => i.Product)
            .OrderByDescending(c => c.Id)
            .Take(100)
            .ToListAsync()
            .ConfigureAwait(false);

        return list.Select(ToDto).ToList();
    }

    public async Task<StockCheckDto> CreateStockCheckAsync(CreateStockCheckRequest request)
    {
        // BM04 balancing overwrites StockQty -> requires Accountable (A) manager approval
        var user = _session.RequireAccountable(AppFunction.STOCK_CHECK);
        if (request.Items is null || request.Items.Count == 0)
        {
            throw AppException.BadRequest("Phiếu kiểm kho phải có ít nhất 1 sản phẩm");
        }

        var seenProductIds = new HashSet<int>();
        foreach (var item in request.Items)
        {
            if (item.ProductId <= 0) throw AppException.BadRequest("ID sản phẩm không hợp lệ");
            if (item.ActualQty < 0) throw AppException.BadRequest("Số lượng thực tế phải >= 0");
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
                var diffQty = item.ActualQty - systemQty;
                check.Items.Add(new StockCheckItem
                {
                    ProductId = prod.Id,
                    SystemQty = systemQty,
                    ActualQty = item.ActualQty,
                    DiffQty = diffQty,
                    Reason = (item.Reason ?? string.Empty).Trim(),
                });

                prod.StockQty = item.ActualQty;
            }

            db.StockChecks.Add(check);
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
    public async Task<IReadOnlyList<StockIssueDto>> GetStockIssuesAsync()
    {
        _session.RequireRead(AppFunction.STOCK_ISSUE);
        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var list = await db.StockIssues.AsNoTracking()
            .Include(i => i.Creator)
            .Include(i => i.Items)
            .ThenInclude(ii => ii.Product)
            .OrderByDescending(i => i.Id)
            .Take(100)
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

        var mergedQty = new Dictionary<int, int>();
        var productOrder = new List<int>();
        foreach (var item in request.Items)
        {
            if (item.ProductId <= 0) throw AppException.BadRequest("ID sản phẩm không hợp lệ");
            if (item.Quantity <= 0) throw AppException.BadRequest("Số lượng xuất phải > 0");
            if (!mergedQty.ContainsKey(item.ProductId))
            {
                productOrder.Add(item.ProductId);
            }
            mergedQty[item.ProductId] = mergedQty.GetValueOrDefault(item.ProductId, 0) + item.Quantity;
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        return await db.ExecuteInImmediateTransactionAsync(async () =>
        {
            var products = await db.Products
                .Where(p => productOrder.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id)
                .ConfigureAwait(false);

            decimal totalCost = 0m;
            var resolved = new List<(Product Prod, int Qty, decimal UnitCost, decimal LineTotal)>();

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
                        $"Sản phẩm \"{prod.Name}\" không đủ tồn kho để xuất (Còn: {prod.StockQty}, Yêu cầu xuất: {qty})");
                }

                var unitCost = Math.Round(prod.CostPrice, 0, MidpointRounding.AwayFromZero);
                var lineTotal = Math.Round(qty * unitCost, 0, MidpointRounding.AwayFromZero);
                totalCost += lineTotal;
                resolved.Add((prod, qty, unitCost, lineTotal));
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
                TotalCost = Math.Round(totalCost, 0, MidpointRounding.AwayFromZero),
                Note = (request.Note ?? string.Empty).Trim(),
                CreatedAt = VietnamClock.NowTimestamp,
            };

            foreach (var (prod, qty, unitCost, lineTotal) in resolved)
            {
                issue.Items.Add(new StockIssueItem
                {
                    ProductId = prod.Id,
                    Quantity = qty,
                    UnitCost = unitCost,
                    LineTotal = lineTotal,
                });
                prod.StockQty -= qty;
            }

            db.StockIssues.Add(issue);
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
                i.LineTotal)).ToList());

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
                i.LineTotal)).ToList());
}
