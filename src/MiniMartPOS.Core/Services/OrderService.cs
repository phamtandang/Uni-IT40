using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Core.Services;

public interface IOrderService
{
    Task<IReadOnlyList<OrderDto>> GetOrdersAsync(
        OrderStatus? status = null,
        string? search = null,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        int pageSize = 50);

    Task<OrderDto> GetOrderByIdAsync(int id);
    Task<CreateOrderResult> CreateOrderAsync(CreateOrderRequest request);
    Task<OrderDto> CancelOrderAsync(int id, string? cancelReason = null);

    Task<OrderReturnDto> CreatePartialReturnAsync(CreateOrderReturnRequest request);
    Task<IReadOnlyList<OrderReturnDto>> GetOrderReturnsAsync(
        int? orderId = null,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        int pageSize = 50);
}

public sealed class OrderService : IOrderService
{
    public const decimal PointRedeemValueVnd = 1_000m;
    public const decimal PointEarnStepVnd = 10_000m;

    private readonly IDbContextFactory<MiniMartDbContext> _dbFactory;
    private readonly SessionContext _session;

    public OrderService(IDbContextFactory<MiniMartDbContext> dbFactory, SessionContext session)
    {
        _dbFactory = dbFactory;
        _session = session;
    }

    public async Task<IReadOnlyList<OrderDto>> GetOrdersAsync(
        OrderStatus? status = null,
        string? search = null,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        int pageSize = 50)
    {
        _session.RequireRead(AppFunction.ORDER_HISTORY);
        if (fromDate.HasValue && toDate.HasValue && fromDate.Value.Date > toDate.Value.Date)
        {
            throw AppException.BadRequest("Ngày bắt đầu không được lớn hơn ngày kết thúc");
        }

        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 200);

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);

        var query = db.Orders.AsNoTracking()
            .Include(o => o.Cashier)
            .Include(o => o.Customer)
            .Include(o => o.Canceller)
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        if (fromDate.HasValue)
        {
            var fromStr = fromDate.Value.Date.ToString("yyyy-MM-dd 00:00:00");
            query = query.Where(o => string.Compare(o.CreatedAt, fromStr) >= 0);
        }

        if (toDate.HasValue)
        {
            var toStr = toDate.Value.Date.ToString("yyyy-MM-dd 23:59:59");
            query = query.Where(o => string.Compare(o.CreatedAt, toStr) <= 0);
        }

        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            var pattern = $"%{term}%";
            query = query.Where(o =>
                EF.Functions.Like(o.OrderCode, pattern) ||
                (o.Customer != null && (EF.Functions.Like(o.Customer.Name, pattern) || EF.Functions.Like(o.Customer.Phone, pattern))));
        }

        var orders = await query
            .OrderByDescending(o => o.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync()
            .ConfigureAwait(false);

        return orders.Select(ToDto).ToList();
    }

    public async Task<OrderDto> GetOrderByIdAsync(int id)
    {
        _session.RequireRead(AppFunction.ORDER_HISTORY);
        if (id <= 0)
        {
            throw AppException.BadRequest("ID hóa đơn không hợp lệ");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var order = await LoadOrderDetailAsync(db, id).ConfigureAwait(false);
        return order ?? throw AppException.NotFound("Không tìm thấy hóa đơn");
    }

    public async Task<CreateOrderResult> CreateOrderAsync(CreateOrderRequest request)
    {
        var cashier = _session.RequireExecute(AppFunction.POS_SALES);

        if (request.DiscountAmount < 0)
        {
            throw AppException.BadRequest("Giảm giá phải >= 0");
        }
        if (request.DiscountAmount != Math.Truncate(request.DiscountAmount))
        {
            throw AppException.BadRequest("Số tiền giảm giá phải là số nguyên VNĐ");
        }
        if (request.PointsToRedeem < 0)
        {
            throw AppException.BadRequest("Số điểm quy đổi phải >= 0");
        }
        if (request.AmountPaid.HasValue && request.AmountPaid.Value < 0)
        {
            throw AppException.BadRequest("Số tiền khách đưa phải >= 0");
        }
        if (request.Items is null || request.Items.Count == 0)
        {
            throw AppException.BadRequest("Đơn hàng phải có ít nhất 1 sản phẩm");
        }

        var mergedLines = new Dictionary<(int ProductId, int? UnitId), decimal>();
        var lineOrder = new List<(int ProductId, int? UnitId)>();
        foreach (var item in request.Items)
        {
            if (item.ProductId <= 0)
            {
                throw AppException.BadRequest("ID sản phẩm không hợp lệ");
            }
            var roundedQty = InventoryBatchHelper.RoundQty(item.Quantity);
            if (roundedQty <= 0m)
            {
                throw AppException.BadRequest("Số lượng bán phải > 0");
            }
            var key = (item.ProductId, item.ProductUnitId);
            if (!mergedLines.ContainsKey(key))
            {
                lineOrder.Add(key);
            }
            mergedLines[key] = InventoryBatchHelper.RoundQty(mergedLines.GetValueOrDefault(key, 0m) + roundedQty);
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        return await db.ExecuteInImmediateTransactionAsync(async () =>
        {
            Customer? customer = null;
            if (request.CustomerId.HasValue)
            {
                customer = await db.Customers
                    .FirstOrDefaultAsync(c => c.Id == request.CustomerId.Value)
                    .ConfigureAwait(false);
                if (customer is null)
                {
                    throw AppException.NotFound("Không tìm thấy khách hàng thành viên");
                }
            }

            if (request.PointsToRedeem > 0)
            {
                if (customer is null)
                {
                    throw AppException.BadRequest("Vui lòng chọn khách hàng thành viên trước khi đổi điểm tích lũy");
                }
                if (request.PointsToRedeem > customer.Points)
                {
                    throw AppException.BadRequest($"Khách hàng chỉ có {customer.Points} điểm, không đủ để đổi {request.PointsToRedeem} điểm");
                }
            }

            var productIds = lineOrder.Select(k => k.ProductId).Distinct().ToList();
            var products = await db.Products
                .Where(p => productIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id)
                .ConfigureAwait(false);

            var unitIds = lineOrder.Where(k => k.UnitId.HasValue).Select(k => k.UnitId!.Value).Distinct().ToList();
            var units = unitIds.Count > 0
                ? await db.ProductUnits.AsNoTracking()
                    .Where(u => unitIds.Contains(u.Id))
                    .ToDictionaryAsync(u => u.Id)
                    .ConfigureAwait(false)
                : new Dictionary<int, ProductUnit>();

            var resolvedItems = new List<(Product Product, decimal Quantity, string UnitName, decimal ConversionFactor, decimal BaseQty, decimal UnitPrice, decimal UnitCost, decimal LineTotal)>();
            var baseRequiredByProduct = new Dictionary<int, decimal>();
            decimal subtotal = 0m;

            foreach (var key in lineOrder)
            {
                var quantity = mergedLines[key];
                if (!products.TryGetValue(key.ProductId, out var prod) || !prod.IsActive)
                {
                    throw AppException.NotFound($"Sản phẩm ID={key.ProductId} không tồn tại hoặc đã ngừng kinh doanh");
                }

                string unitName = prod.Unit;
                decimal conversionFactor = 1m;
                decimal unitPrice = Math.Round(prod.SalePrice, 0, MidpointRounding.AwayFromZero);

                if (key.UnitId.HasValue)
                {
                    if (!units.TryGetValue(key.UnitId.Value, out var pu) || pu.ProductId != prod.Id)
                    {
                        throw AppException.NotFound($"Đơn vị quy đổi ID={key.UnitId.Value} không hợp lệ cho sản phẩm \"{prod.Name}\"");
                    }
                    unitName = pu.UnitName;
                    conversionFactor = pu.ConversionFactor;
                    unitPrice = Math.Round(pu.UnitSalePrice, 0, MidpointRounding.AwayFromZero);
                }

                var baseQty = InventoryBatchHelper.RoundQty(quantity * conversionFactor);
                baseRequiredByProduct[prod.Id] = InventoryBatchHelper.RoundQty(
                    baseRequiredByProduct.GetValueOrDefault(prod.Id, 0m) + baseQty);

                var unitCost = Math.Round(prod.CostPrice * conversionFactor, 0, MidpointRounding.AwayFromZero);
                var lineTotal = Math.Round(unitPrice * quantity, 0, MidpointRounding.AwayFromZero);
                subtotal += lineTotal;
                resolvedItems.Add((prod, quantity, unitName, conversionFactor, baseQty, unitPrice, unitCost, lineTotal));
            }

            // Check aggregated base-unit stock across all lines of the same product
            foreach (var (productId, totalBaseNeeded) in baseRequiredByProduct)
            {
                var prod = products[productId];
                if (prod.StockQty < totalBaseNeeded)
                {
                    throw AppException.Conflict(
                        $"Sản phẩm \"{prod.Name}\" không đủ tồn kho (Còn: {prod.StockQty:0.###} {prod.Unit}, Yêu cầu: {totalBaseNeeded:0.###} {prod.Unit})");
                }
            }

            var discountAmount = Math.Round(request.DiscountAmount, 0, MidpointRounding.AwayFromZero);
            var pointsDiscount = Math.Round(request.PointsToRedeem * PointRedeemValueVnd, 0, MidpointRounding.AwayFromZero);
            if (discountAmount > subtotal)
            {
                throw AppException.BadRequest("Số tiền giảm giá không được lớn hơn tạm tính");
            }
            if (discountAmount + pointsDiscount > subtotal)
            {
                throw AppException.BadRequest("Tổng giảm giá và giá trị đổi điểm không được lớn hơn tạm tính");
            }

            const decimal taxAmount = 0m;
            var totalAmount = Math.Round(subtotal - discountAmount - pointsDiscount + taxAmount, 0, MidpointRounding.AwayFromZero);
            var amountPaid = request.PaymentMethod == PaymentMethod.CASH
                ? Math.Round(request.AmountPaid ?? totalAmount, 0, MidpointRounding.AwayFromZero)
                : totalAmount;

            if (amountPaid < totalAmount)
            {
                throw AppException.BadRequest("Số tiền khách đưa chưa đủ để thanh toán hóa đơn");
            }

            var changeAmount = request.PaymentMethod == PaymentMethod.CASH
                ? Math.Round(amountPaid - totalAmount, 0, MidpointRounding.AwayFromZero)
                : 0m;
            var orderCode = await GenerateOrderCodeAsync(db).ConfigureAwait(false);

            // Auto-link to open CashShift if present
            var openShiftId = await db.CashShifts.AsNoTracking()
                .Where(s => s.Status == ShiftStatus.OPEN)
                .Select(s => (int?)s.Id)
                .FirstOrDefaultAsync()
                .ConfigureAwait(false);

            var pointsRedeemed = request.PointsToRedeem;
            var pointsEarned = 0;
            var nowText = VietnamClock.NowTimestamp;

            if (customer is not null)
            {
                if (pointsRedeemed > 0)
                {
                    customer.Points -= pointsRedeemed;
                }
                pointsEarned = (int)Math.Floor(totalAmount / PointEarnStepVnd);
                if (pointsEarned > 0)
                {
                    customer.Points += pointsEarned;
                }
            }

            var order = new Order
            {
                OrderCode = orderCode,
                CashierId = cashier.Id,
                CustomerId = request.CustomerId,
                CashShiftId = openShiftId,
                Subtotal = subtotal,
                DiscountAmount = discountAmount,
                PointsRedeemed = pointsRedeemed,
                PointsDiscountAmount = pointsDiscount,
                TaxAmount = taxAmount,
                TotalAmount = totalAmount,
                PaymentMethod = request.PaymentMethod,
                AmountPaid = amountPaid,
                ChangeAmount = changeAmount,
                Status = OrderStatus.COMPLETED,
                PointsEarned = pointsEarned,
                Note = (request.Note ?? string.Empty).Trim(),
                CreatedAt = nowText,
            };

            foreach (var (prod, quantity, unitName, conversionFactor, baseQty, unitPrice, unitCost, lineTotal) in resolvedItems)
            {
                order.Items.Add(new OrderItem
                {
                    ProductId = prod.Id,
                    ProductName = prod.Name,
                    UnitName = unitName,
                    ConversionFactor = conversionFactor,
                    Quantity = quantity,
                    UnitPrice = unitPrice,
                    UnitCost = unitCost,
                    LineTotal = lineTotal,
                });
                prod.StockQty = InventoryBatchHelper.RoundQty(prod.StockQty - baseQty);
                await InventoryBatchHelper.DeductFefoAsync(db, prod.Id, baseQty).ConfigureAwait(false);
            }

            db.Orders.Add(order);
            await db.SaveChangesAsync().ConfigureAwait(false);

            // Record point ledger transactions with OrderId
            if (customer is not null && (pointsRedeemed > 0 || pointsEarned > 0))
            {
                var balanceBeforeOrder = customer.Points - pointsEarned + pointsRedeemed;
                var runningBalance = balanceBeforeOrder;

                if (pointsRedeemed > 0)
                {
                    runningBalance -= pointsRedeemed;
                    db.PointTransactions.Add(new PointTransaction
                    {
                        CustomerId = customer.Id,
                        OrderId = order.Id,
                        PointsDelta = -pointsRedeemed,
                        BalanceAfter = runningBalance,
                        Type = PointTransactionType.REDEEM,
                        Note = $"Đổi {pointsRedeemed} điểm (-{pointsDiscount:N0} đ) cho hóa đơn {order.OrderCode}",
                        CreatedAt = nowText
                    });
                }

                if (pointsEarned > 0)
                {
                    runningBalance += pointsEarned;
                    db.PointTransactions.Add(new PointTransaction
                    {
                        CustomerId = customer.Id,
                        OrderId = order.Id,
                        PointsDelta = pointsEarned,
                        BalanceAfter = runningBalance,
                        Type = PointTransactionType.EARN,
                        Note = $"Tích điểm từ hóa đơn {order.OrderCode}",
                        CreatedAt = nowText
                    });
                }

                await db.SaveChangesAsync().ConfigureAwait(false);
            }

            var createdDto = await LoadOrderDetailAsync(db, order.Id).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Failed to reload created order");
            return new CreateOrderResult(createdDto, pointsEarned);
        }).ConfigureAwait(false);
    }

    public async Task<OrderDto> CancelOrderAsync(int id, string? cancelReason = null)
    {
        var actor = _session.RequireAccountable(AppFunction.ORDER_CANCEL);
        if (id <= 0)
        {
            throw AppException.BadRequest("ID hóa đơn không hợp lệ");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        return await db.ExecuteInImmediateTransactionAsync(async () =>
        {
            var order = await db.Orders
                .Include(o => o.Items)
                .Include(o => o.Returns)
                .FirstOrDefaultAsync(o => o.Id == id)
                .ConfigureAwait(false);

            if (order is null)
            {
                throw AppException.NotFound("Không tìm thấy hóa đơn");
            }
            if (order.Status == OrderStatus.CANCELLED)
            {
                throw AppException.Conflict("Hóa đơn này đã được hủy trước đó");
            }
            if (order.Returns.Count > 0)
            {
                throw AppException.Conflict("Hóa đơn đã có phiếu trả hàng một phần, không thể hủy toàn bộ");
            }

            var productIds = order.Items.Select(i => i.ProductId).Distinct().ToList();
            var products = await db.Products
                .Where(p => productIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id)
                .ConfigureAwait(false);

            foreach (var item in order.Items)
            {
                if (products.TryGetValue(item.ProductId, out var prod))
                {
                    var baseRestoreQty = InventoryBatchHelper.RoundQty(item.Quantity * item.ConversionFactor);
                    prod.StockQty = InventoryBatchHelper.RoundQty(prod.StockQty + baseRestoreQty);
                    await InventoryBatchHelper.RestoreBatchAsync(
                        db, prod.Id, baseRestoreQty, prod.CostPrice, "HUY").ConfigureAwait(false);
                }
            }

            var nowText = VietnamClock.NowTimestamp;
            if (order.CustomerId.HasValue && (order.PointsEarned > 0 || order.PointsRedeemed > 0))
            {
                var customer = await db.Customers
                    .FirstOrDefaultAsync(c => c.Id == order.CustomerId.Value)
                    .ConfigureAwait(false);
                if (customer is not null)
                {
                    if (order.PointsEarned > 0)
                    {
                        var actualDeduct = Math.Min(customer.Points, order.PointsEarned);
                        customer.Points -= actualDeduct;
                        db.PointTransactions.Add(new PointTransaction
                        {
                            CustomerId = customer.Id,
                            OrderId = order.Id,
                            PointsDelta = -actualDeduct,
                            BalanceAfter = customer.Points,
                            Type = PointTransactionType.REFUND_EARN,
                            Note = $"Thu hồi điểm tích lũy do hủy hóa đơn {order.OrderCode}",
                            CreatedAt = nowText
                        });
                    }

                    if (order.PointsRedeemed > 0)
                    {
                        customer.Points += order.PointsRedeemed;
                        db.PointTransactions.Add(new PointTransaction
                        {
                            CustomerId = customer.Id,
                            OrderId = order.Id,
                            PointsDelta = order.PointsRedeemed,
                            BalanceAfter = customer.Points,
                            Type = PointTransactionType.REFUND_REDEEM,
                            Note = $"Hoàn lại điểm đã đổi do hủy hóa đơn {order.OrderCode}",
                            CreatedAt = nowText
                        });
                    }
                }
            }

            order.Status = OrderStatus.CANCELLED;
            order.CancelledBy = actor.Id;
            order.CancelledAt = VietnamClock.Now;
            order.CancelReason = string.IsNullOrWhiteSpace(cancelReason) ? null : cancelReason.Trim();

            AuditLogWriter.AddEntry(
                db,
                _session,
                "ORDER_CANCEL",
                "Order",
                order.OrderCode,
                $"Hủy hóa đơn {order.OrderCode} ({order.TotalAmount:N0} đ) · Lý do: {order.CancelReason ?? "Không ghi chú"}");

            await db.SaveChangesAsync().ConfigureAwait(false);

            return await LoadOrderDetailAsync(db, order.Id).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Failed to reload cancelled order");
        }).ConfigureAwait(false);
    }

    public async Task<OrderReturnDto> CreatePartialReturnAsync(CreateOrderReturnRequest request)
    {
        var actor = _session.RequireAccountable(AppFunction.ORDER_CANCEL);
        if (request.OrderId <= 0)
        {
            throw AppException.BadRequest("ID hóa đơn không hợp lệ");
        }
        if (request.Items is null || request.Items.Count == 0)
        {
            throw AppException.BadRequest("Phiếu trả hàng phải có ít nhất 1 mặt hàng");
        }

        var mergedReturnQty = new Dictionary<int, decimal>();
        var itemOrder = new List<int>();
        foreach (var item in request.Items)
        {
            if (item.OrderItemId <= 0) throw AppException.BadRequest("ID dòng hóa đơn không hợp lệ");
            var qty = InventoryBatchHelper.RoundQty(item.ReturnQty);
            if (qty <= 0m) throw AppException.BadRequest("Số lượng trả phải > 0");
            if (!mergedReturnQty.ContainsKey(item.OrderItemId))
            {
                itemOrder.Add(item.OrderItemId);
            }
            mergedReturnQty[item.OrderItemId] = InventoryBatchHelper.RoundQty(
                mergedReturnQty.GetValueOrDefault(item.OrderItemId, 0m) + qty);
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        return await db.ExecuteInImmediateTransactionAsync(async () =>
        {
            var order = await db.Orders
                .Include(o => o.Items)
                .Include(o => o.Returns)
                .ThenInclude(r => r.Items)
                .FirstOrDefaultAsync(o => o.Id == request.OrderId)
                .ConfigureAwait(false)
                ?? throw AppException.NotFound("Không tìm thấy hóa đơn");

            if (order.Status != OrderStatus.COMPLETED)
            {
                throw AppException.Conflict("Chỉ có thể trả hàng một phần cho hóa đơn ở trạng thái COMPLETED");
            }

            var orderItemsById = order.Items.ToDictionary(i => i.Id);
            var alreadyReturnedByItemId = order.Returns
                .SelectMany(r => r.Items)
                .GroupBy(ri => ri.OrderItemId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.ReturnQty));

            var previouslyRefunded = order.Returns.Sum(r => r.RefundAmount);

            var productIds = order.Items.Select(i => i.ProductId).Distinct().ToList();
            var products = await db.Products
                .Where(p => productIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id)
                .ConfigureAwait(false);

            decimal rawRefund = 0m;
            var resolved = new List<(OrderItem OrderItem, decimal ReturnQty, decimal LineRefund)>();

            foreach (var orderItemId in itemOrder)
            {
                if (!orderItemsById.TryGetValue(orderItemId, out var oi))
                {
                    throw AppException.NotFound($"Không tìm thấy dòng hàng ID={orderItemId} thuộc hóa đơn {order.OrderCode}");
                }

                var alreadyReturned = alreadyReturnedByItemId.GetValueOrDefault(orderItemId, 0m);
                var remainingReturnable = InventoryBatchHelper.RoundQty(oi.Quantity - alreadyReturned);
                var reqQty = mergedReturnQty[orderItemId];

                if (reqQty > remainingReturnable)
                {
                    throw AppException.BadRequest(
                        $"Số lượng trả của \"{oi.ProductName}\" ({reqQty:0.###}) vượt quá số lượng còn có thể trả ({remainingReturnable:0.###})");
                }

                var lineRefund = Math.Round(reqQty * oi.UnitPrice, 0, MidpointRounding.AwayFromZero);
                rawRefund += lineRefund;
                resolved.Add((oi, reqQty, lineRefund));
            }

            var maxRefundable = Math.Max(0m, order.TotalAmount - previouslyRefunded);
            var refundAmount = Math.Min(rawRefund, maxRefundable);
            var returnCode = await GenerateReturnCodeAsync(db).ConfigureAwait(false);
            var nowText = VietnamClock.NowTimestamp;

            var orderReturn = new OrderReturn
            {
                ReturnCode = returnCode,
                OrderId = order.Id,
                ProcessedBy = actor.Id,
                RefundAmount = refundAmount,
                RefundMethod = request.RefundMethod,
                Reason = (request.Reason ?? string.Empty).Trim(),
                CreatedAt = nowText
            };

            foreach (var (oi, reqQty, lineRefund) in resolved)
            {
                orderReturn.Items.Add(new OrderReturnItem
                {
                    OrderItemId = oi.Id,
                    ProductId = oi.ProductId,
                    ProductName = oi.ProductName,
                    ReturnQty = reqQty,
                    UnitPrice = oi.UnitPrice,
                    LineRefund = lineRefund
                });

                if (products.TryGetValue(oi.ProductId, out var prod))
                {
                    var baseRestore = InventoryBatchHelper.RoundQty(reqQty * oi.ConversionFactor);
                    prod.StockQty = InventoryBatchHelper.RoundQty(prod.StockQty + baseRestore);
                    await InventoryBatchHelper.RestoreBatchAsync(
                        db, prod.Id, baseRestore, prod.CostPrice, "TH").ConfigureAwait(false);
                }
            }

            db.OrderReturns.Add(orderReturn);
            await db.SaveChangesAsync().ConfigureAwait(false);

            // Claw back proportional earned points cumulatively across sequential partial returns
            if (order.CustomerId.HasValue && order.PointsEarned > 0 && order.TotalAmount > 0m && refundAmount > 0m)
            {
                var customer = await db.Customers
                    .FirstOrDefaultAsync(c => c.Id == order.CustomerId.Value)
                    .ConfigureAwait(false);
                if (customer is not null)
                {
                    var alreadyClawedBack = await db.PointTransactions.AsNoTracking()
                        .Where(t => t.OrderId == order.Id && t.Type == PointTransactionType.REFUND_EARN)
                        .Select(t => -t.PointsDelta)
                        .ToListAsync()
                        .ConfigureAwait(false);
                    var totalAlreadyClawedBack = alreadyClawedBack.Sum();
                    var cumulativeRefund = Math.Min(order.TotalAmount, previouslyRefunded + refundAmount);
                    var targetCumulativeClawBack = Math.Min(
                        order.PointsEarned,
                        (int)Math.Floor(order.PointsEarned * (cumulativeRefund / order.TotalAmount)));
                    var clawBack = Math.Min(customer.Points, Math.Max(0, targetCumulativeClawBack - totalAlreadyClawedBack));
                    if (clawBack > 0)
                    {
                        customer.Points -= clawBack;
                        db.PointTransactions.Add(new PointTransaction
                        {
                            CustomerId = customer.Id,
                            OrderId = order.Id,
                            OrderReturnId = orderReturn.Id,
                            PointsDelta = -clawBack,
                            BalanceAfter = customer.Points,
                            Type = PointTransactionType.REFUND_EARN,
                            Note = $"Thu hồi {clawBack} điểm tương ứng phiếu trả hàng {orderReturn.ReturnCode}",
                            CreatedAt = nowText
                        });
                    }
                }
            }

            AuditLogWriter.AddEntry(
                db,
                _session,
                "ORDER_RETURN",
                "OrderReturn",
                orderReturn.ReturnCode,
                $"Trả hàng một phần đơn {order.OrderCode} -> {orderReturn.ReturnCode} · Hoàn {refundAmount:N0} đ ({request.RefundMethod}) · Lý do: {orderReturn.Reason}");

            await db.SaveChangesAsync().ConfigureAwait(false);

            var created = await db.OrderReturns.AsNoTracking()
                .Include(r => r.Order)
                .Include(r => r.Processor)
                .Include(r => r.Items)
                .FirstAsync(r => r.Id == orderReturn.Id)
                .ConfigureAwait(false);
            return ToReturnDto(created);
        }).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OrderReturnDto>> GetOrderReturnsAsync(
        int? orderId = null,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        int pageSize = 50)
    {
        _session.RequireRead(AppFunction.ORDER_HISTORY);
        if (fromDate.HasValue && toDate.HasValue && fromDate.Value.Date > toDate.Value.Date)
        {
            throw AppException.BadRequest("Ngày bắt đầu không được lớn hơn ngày kết thúc");
        }

        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 200);

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var query = db.OrderReturns.AsNoTracking()
            .Include(r => r.Order)
            .Include(r => r.Processor)
            .Include(r => r.Items)
            .AsQueryable();

        if (orderId.HasValue && orderId.Value > 0)
        {
            query = query.Where(r => r.OrderId == orderId.Value);
        }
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

        return list.Select(ToReturnDto).ToList();
    }

    private static async Task<string> GenerateOrderCodeAsync(MiniMartDbContext db)
    {
        var prefix = $"HD{VietnamClock.TodayCodePart}-";
        var existingCodes = await db.Orders.AsNoTracking()
            .Where(o => EF.Functions.Like(o.OrderCode, prefix + "%"))
            .Select(o => o.OrderCode)
            .ToListAsync()
            .ConfigureAwait(false);

        return NextSequenceCode(existingCodes, prefix);
    }

    private static async Task<string> GenerateReturnCodeAsync(MiniMartDbContext db)
    {
        var prefix = $"TH{VietnamClock.TodayCodePart}-";
        var existingCodes = await db.OrderReturns.AsNoTracking()
            .Where(r => EF.Functions.Like(r.ReturnCode, prefix + "%"))
            .Select(r => r.ReturnCode)
            .ToListAsync()
            .ConfigureAwait(false);

        return NextSequenceCode(existingCodes, prefix);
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

    private static async Task<OrderDto?> LoadOrderDetailAsync(MiniMartDbContext db, int orderId)
    {
        var order = await db.Orders.AsNoTracking()
            .Include(o => o.Cashier)
            .Include(o => o.Customer)
            .Include(o => o.Canceller)
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.Id == orderId)
            .ConfigureAwait(false);

        return order is null ? null : ToDto(order);
    }

    private static OrderDto ToDto(Order o)
    {
        var items = o.Items
            .OrderBy(i => i.Id)
            .Select(i => new OrderItemDto(
                i.Id,
                i.OrderId,
                i.ProductId,
                i.ProductName,
                i.Product?.Sku ?? string.Empty,
                string.IsNullOrWhiteSpace(i.UnitName) ? (i.Product?.Unit ?? string.Empty) : i.UnitName,
                i.Quantity,
                i.UnitPrice,
                i.LineTotal,
                i.UnitCost,
                string.IsNullOrWhiteSpace(i.UnitName) ? (i.Product?.Unit ?? string.Empty) : i.UnitName,
                i.ConversionFactor))
            .ToList();

        return new OrderDto(
            o.Id,
            o.OrderCode,
            o.CashierId,
            o.Cashier?.FullName ?? string.Empty,
            o.CustomerId,
            o.Customer?.Name,
            o.Customer?.Phone,
            o.Subtotal,
            o.DiscountAmount,
            o.TaxAmount,
            o.TotalAmount,
            o.PaymentMethod,
            o.AmountPaid,
            o.ChangeAmount,
            o.Status,
            o.Note,
            o.CreatedAt,
            items.Sum(i => i.Quantity),
            items,
            o.PointsEarned,
            o.CancelledBy,
            o.Canceller?.FullName,
            o.CancelledAt,
            o.CancelReason,
            o.CashShiftId,
            o.PointsRedeemed,
            o.PointsDiscountAmount);
    }

    private static OrderReturnDto ToReturnDto(OrderReturn r) =>
        new(
            r.Id,
            r.ReturnCode,
            r.OrderId,
            r.Order?.OrderCode ?? string.Empty,
            r.ProcessedBy,
            r.Processor?.FullName ?? string.Empty,
            r.RefundAmount,
            r.RefundMethod,
            r.Reason,
            r.CreatedAt,
            r.Items.OrderBy(i => i.Id).Select(i => new OrderReturnItemDto(
                i.Id,
                i.OrderReturnId,
                i.OrderItemId,
                i.ProductId,
                i.ProductName,
                i.ReturnQty,
                i.UnitPrice,
                i.LineRefund)).ToList());
}
