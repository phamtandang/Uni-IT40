using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Core.Services;

public interface IOrderService
{
    Task<IReadOnlyList<OrderDto>> GetOrdersAsync(OrderStatus? status = null, string? search = null);
    Task<OrderDto> GetOrderByIdAsync(int id);
    Task<CreateOrderResult> CreateOrderAsync(CreateOrderRequest request);
    Task<OrderDto> CancelOrderAsync(int id);
}

public sealed class OrderService : IOrderService
{
    private readonly IDbContextFactory<MiniMartDbContext> _dbFactory;
    private readonly SessionContext _session;

    public OrderService(IDbContextFactory<MiniMartDbContext> dbFactory, SessionContext session)
    {
        _dbFactory = dbFactory;
        _session = session;
    }

    public async Task<IReadOnlyList<OrderDto>> GetOrdersAsync(OrderStatus? status = null, string? search = null)
    {
        _session.RequireRead(AppFunction.ORDER_HISTORY);
        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);

        var query = db.Orders.AsNoTracking()
            .Include(o => o.Cashier)
            .Include(o => o.Customer)
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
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
            .Take(100)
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
        if (request.AmountPaid.HasValue && request.AmountPaid.Value < 0)
        {
            throw AppException.BadRequest("Số tiền khách đưa phải >= 0");
        }
        if (request.Items is null || request.Items.Count == 0)
        {
            throw AppException.BadRequest("Đơn hàng phải có ít nhất 1 sản phẩm");
        }

        var mergedQty = new Dictionary<int, int>();
        var productOrder = new List<int>();
        foreach (var item in request.Items)
        {
            if (item.ProductId <= 0)
            {
                throw AppException.BadRequest("ID sản phẩm không hợp lệ");
            }
            if (item.Quantity <= 0)
            {
                throw AppException.BadRequest("Số lượng bán phải > 0");
            }
            if (!mergedQty.ContainsKey(item.ProductId))
            {
                productOrder.Add(item.ProductId);
            }
            mergedQty[item.ProductId] = mergedQty.GetValueOrDefault(item.ProductId, 0) + item.Quantity;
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

            var products = await db.Products
                .Where(p => productOrder.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id)
                .ConfigureAwait(false);

            var resolvedItems = new List<(Product Product, int Quantity, decimal UnitPrice, decimal LineTotal)>();
            decimal subtotal = 0m;

            foreach (var productId in productOrder)
            {
                var quantity = mergedQty[productId];
                if (!products.TryGetValue(productId, out var prod) || !prod.IsActive)
                {
                    throw AppException.NotFound($"Sản phẩm ID={productId} không tồn tại hoặc đã ngừng kinh doanh");
                }

                if (prod.StockQty < quantity)
                {
                    throw AppException.Conflict(
                        $"Sản phẩm \"{prod.Name}\" không đủ tồn kho (Còn: {prod.StockQty}, Yêu cầu: {quantity})");
                }

                var unitPrice = Math.Round(prod.SalePrice, 0, MidpointRounding.AwayFromZero);
                var lineTotal = Math.Round(unitPrice * quantity, 0, MidpointRounding.AwayFromZero);
                subtotal += lineTotal;
                resolvedItems.Add((prod, quantity, unitPrice, lineTotal));
            }

            var discountAmount = Math.Round(request.DiscountAmount, 0, MidpointRounding.AwayFromZero);
            if (discountAmount > subtotal)
            {
                throw AppException.BadRequest("Số tiền giảm giá không được lớn hơn tạm tính");
            }

            const decimal taxAmount = 0m;
            var totalAmount = Math.Round(subtotal - discountAmount + taxAmount, 0, MidpointRounding.AwayFromZero);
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

            var order = new Order
            {
                OrderCode = orderCode,
                CashierId = cashier.Id,
                CustomerId = request.CustomerId,
                Subtotal = subtotal,
                DiscountAmount = discountAmount,
                TaxAmount = taxAmount,
                TotalAmount = totalAmount,
                PaymentMethod = request.PaymentMethod,
                AmountPaid = amountPaid,
                ChangeAmount = changeAmount,
                Status = OrderStatus.COMPLETED,
                Note = (request.Note ?? string.Empty).Trim(),
                CreatedAt = VietnamClock.NowTimestamp,
            };

            foreach (var (prod, quantity, unitPrice, lineTotal) in resolvedItems)
            {
                order.Items.Add(new OrderItem
                {
                    ProductId = prod.Id,
                    ProductName = prod.Name,
                    Quantity = quantity,
                    UnitPrice = unitPrice,
                    LineTotal = lineTotal,
                });
                prod.StockQty -= quantity;
            }

            var pointsEarned = 0;
            if (customer is not null)
            {
                pointsEarned = (int)Math.Floor(totalAmount / 10_000m);
                if (pointsEarned > 0)
                {
                    customer.Points += pointsEarned;
                }
            }

            db.Orders.Add(order);
            await db.SaveChangesAsync().ConfigureAwait(false);

            var createdDto = await LoadOrderDetailAsync(db, order.Id).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Failed to reload created order");
            return new CreateOrderResult(createdDto, pointsEarned);
        }).ConfigureAwait(false);
    }

    public async Task<OrderDto> CancelOrderAsync(int id)
    {
        _session.RequireAccountable(AppFunction.ORDER_CANCEL);
        if (id <= 0)
        {
            throw AppException.BadRequest("ID hóa đơn không hợp lệ");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        return await db.ExecuteInImmediateTransactionAsync(async () =>
        {
            var order = await db.Orders
                .Include(o => o.Items)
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

            var productIds = order.Items.Select(i => i.ProductId).Distinct().ToList();
            var products = await db.Products
                .Where(p => productIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id)
                .ConfigureAwait(false);

            foreach (var item in order.Items)
            {
                if (products.TryGetValue(item.ProductId, out var prod))
                {
                    prod.StockQty += item.Quantity;
                }
            }

            if (order.CustomerId.HasValue)
            {
                var customer = await db.Customers
                    .FirstOrDefaultAsync(c => c.Id == order.CustomerId.Value)
                    .ConfigureAwait(false);
                if (customer is not null)
                {
                    var pointsToDeduct = (int)Math.Floor(order.TotalAmount / 10_000m);
                    if (pointsToDeduct > 0)
                    {
                        customer.Points = Math.Max(0, customer.Points - pointsToDeduct);
                    }
                }
            }

            order.Status = OrderStatus.CANCELLED;
            await db.SaveChangesAsync().ConfigureAwait(false);

            return await LoadOrderDetailAsync(db, order.Id).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Failed to reload cancelled order");
        }).ConfigureAwait(false);
    }

    private static async Task<string> GenerateOrderCodeAsync(MiniMartDbContext db)
    {
        var prefix = $"HD{VietnamClock.TodayCodePart}-";
        var existingCodes = await db.Orders.AsNoTracking()
            .Where(o => EF.Functions.Like(o.OrderCode, prefix + "%"))
            .Select(o => o.OrderCode)
            .ToListAsync()
            .ConfigureAwait(false);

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
                i.Product?.Unit ?? string.Empty,
                i.Quantity,
                i.UnitPrice,
                i.LineTotal))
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
            items);
    }
}
