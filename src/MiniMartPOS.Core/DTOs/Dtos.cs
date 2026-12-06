using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Entities;

namespace MiniMartPOS.Core.DTOs;

public sealed record UserRaciEntryDto(
    AppFunction FunctionCode,
    string FunctionName,
    RaciLevel Level);

public sealed record UserDto(
    int Id,
    string Username,
    string FullName,
    UserRole Role,
    UserStatus Status,
    bool IsActive,
    int FailedLoginCount,
    bool MustChangePassword,
    string? LastLoginAt,
    string CreatedAt,
    IReadOnlyList<UserRaciEntryDto> RaciAssignments);

public sealed record CreateUserRequest(
    string Username,
    string Password,
    string FullName,
    UserRole Role,
    UserStatus InitialStatus = UserStatus.ACTIVE,
    bool MustChangePassword = false);

public sealed record UpdateUserRequest(
    string? FullName = null,
    UserRole? Role = null,
    UserStatus? Status = null,
    bool? IsActive = null,
    bool? MustChangePassword = null,
    string? Password = null);

public sealed record UpdateRaciItem(AppFunction FunctionCode, RaciLevel Level);

public sealed record CategoryDto(
    int Id,
    string Name,
    string Description,
    int ProductCount);

public sealed record SaveCategoryRequest(
    string Name,
    string Description = "");

public sealed record ProductUnitDto(
    int Id,
    int ProductId,
    string UnitName,
    decimal ConversionFactor,
    string? UnitBarcode,
    decimal UnitSalePrice);

public sealed record SaveProductUnitRequest(
    string UnitName,
    decimal ConversionFactor,
    string? UnitBarcode,
    decimal UnitSalePrice);

public sealed record ProductDto(
    int Id,
    int CategoryId,
    string CategoryName,
    string Sku,
    string? Barcode,
    string Name,
    string Unit,
    decimal CostPrice,
    decimal SalePrice,
    decimal StockQty,
    decimal MinStock,
    bool IsActive,
    string CreatedAt,
    IReadOnlyList<ProductUnitDto>? Units = null);

public sealed record ProductScanResultDto(
    ProductDto Product,
    ProductUnitDto? MatchedUnit = null);

public sealed record CreateProductRequest(
    int CategoryId,
    string Sku,
    string? Barcode,
    string Name,
    string Unit,
    decimal CostPrice,
    decimal SalePrice,
    decimal StockQty = 0m,
    decimal MinStock = 5m,
    bool IsActive = true);

public sealed record UpdateProductRequest(
    int? CategoryId = null,
    string? Sku = null,
    string? Barcode = null,
    bool ClearBarcode = false,
    string? Name = null,
    string? Unit = null,
    decimal? CostPrice = null,
    decimal? SalePrice = null,
    decimal? StockQty = null,
    decimal? MinStock = null,
    bool? IsActive = null);

public sealed record ProductBatchDto(
    int Id,
    int ProductId,
    string Sku,
    string ProductName,
    string Unit,
    string BatchCode,
    DateTime? ExpiryDate,
    decimal InitialQty,
    decimal RemainingQty,
    decimal UnitCost,
    int? StockReceiptId,
    string ReceivedAt,
    int? DaysUntilExpiry,
    bool IsExpired);

public sealed record CustomerDto(
    int Id,
    string Name,
    string Phone,
    int Points,
    string CreatedAt);

public sealed record SaveCustomerRequest(
    string Name,
    string Phone);

public sealed record PointTransactionDto(
    int Id,
    int CustomerId,
    int? OrderId,
    string? OrderCode,
    int? OrderReturnId,
    string? ReturnCode,
    int PointsDelta,
    int BalanceAfter,
    PointTransactionType Type,
    string Note,
    string CreatedAt);

public sealed record SupplierDto(
    int Id,
    string Code,
    string Name,
    string Phone,
    string Address,
    string? TaxCode,
    string Note,
    bool IsActive,
    string CreatedAt);

public sealed record SaveSupplierRequest(
    string Code,
    string Name,
    string Phone,
    string Address,
    string? TaxCode = null,
    string Note = "");

public sealed record StoreSettingsDto(
    int Id,
    string StoreName,
    string BusinessType,
    string Address,
    string Hotline,
    string BankName,
    string BankCode,
    string BankBin,
    string BankAccount,
    string BankAccountName,
    string MomoPhone,
    string MomoName,
    string UpdatedAt)
{
    public StoreInfo ToStoreInfo() => new(
        Name: StoreName,
        Address: Address,
        Hotline: Hotline,
        PaymentAccounts: new PaymentAccountInfo(
            BankName: string.IsNullOrWhiteSpace(BankName) ? BankCode : BankName,
            BankCode: BankCode,
            BankBin: BankBin,
            BankAccount: BankAccount,
            BankAccountName: BankAccountName,
            MomoPhone: MomoPhone,
            MomoName: MomoName),
        BusinessType: BusinessType);
}

public sealed record UpdateStoreSettingsRequest(
    string StoreName,
    string BusinessType,
    string Address,
    string Hotline,
    string BankName,
    string BankCode,
    string BankBin,
    string BankAccount,
    string BankAccountName,
    string MomoPhone,
    string MomoName);

public sealed record DatabaseBackupResult(
    string FilePath,
    long SizeBytes,
    bool IntegrityOk,
    string CreatedAt);

public sealed record CashShiftDto(
    int Id,
    string ShiftCode,
    int OpenedBy,
    string OpenedByName,
    string OpenedAt,
    decimal OpeningCash,
    int? ClosedBy,
    string? ClosedByName,
    DateTime? ClosedAt,
    decimal ExpectedCash,
    decimal? ActualCash,
    decimal? VarianceCash,
    decimal TotalCashSales,
    decimal TotalNonCashSales,
    decimal TotalCashRefunds,
    int OrderCount,
    string Note,
    ShiftStatus Status);

public sealed record OpenShiftRequest(
    decimal OpeningCash,
    string Note = "");

public sealed record CloseShiftRequest(
    decimal ActualCash,
    string Note = "",
    int? ShiftId = null);

public sealed record OrderItemDto(
    int Id,
    int OrderId,
    int ProductId,
    string ProductName,
    string Sku,
    string Unit,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    decimal UnitCost = 0m,
    string UnitName = "",
    decimal ConversionFactor = 1m);

public sealed record OrderDto(
    int Id,
    string OrderCode,
    int CashierId,
    string CashierName,
    int? CustomerId,
    string? CustomerName,
    string? CustomerPhone,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal TaxAmount,
    decimal TotalAmount,
    PaymentMethod PaymentMethod,
    decimal AmountPaid,
    decimal ChangeAmount,
    OrderStatus Status,
    string Note,
    string CreatedAt,
    decimal TotalItems,
    IReadOnlyList<OrderItemDto> Items,
    int PointsEarned = 0,
    int? CancelledBy = null,
    string? CancelledByName = null,
    DateTime? CancelledAt = null,
    string? CancelReason = null,
    int? CashShiftId = null,
    int PointsRedeemed = 0,
    decimal PointsDiscountAmount = 0m);

public sealed record CreateOrderItemInput(
    int ProductId,
    decimal Quantity,
    int? ProductUnitId = null);

public sealed record CreateOrderRequest(
    int? CustomerId,
    decimal DiscountAmount,
    PaymentMethod PaymentMethod,
    decimal? AmountPaid,
    string Note,
    IReadOnlyList<CreateOrderItemInput> Items,
    int PointsToRedeem = 0);

public sealed record CreateOrderResult(OrderDto Order, int PointsEarned);

public sealed record OrderReturnItemDto(
    int Id,
    int OrderReturnId,
    int OrderItemId,
    int ProductId,
    string ProductName,
    decimal ReturnQty,
    decimal UnitPrice,
    decimal LineRefund);

public sealed record OrderReturnDto(
    int Id,
    string ReturnCode,
    int OrderId,
    string OrderCode,
    int ProcessedBy,
    string ProcessedByName,
    decimal RefundAmount,
    PaymentMethod RefundMethod,
    string Reason,
    string CreatedAt,
    IReadOnlyList<OrderReturnItemDto> Items);

public sealed record CreateOrderReturnItemInput(
    int OrderItemId,
    decimal ReturnQty);

public sealed record CreateOrderReturnRequest(
    int OrderId,
    PaymentMethod RefundMethod,
    string Reason,
    IReadOnlyList<CreateOrderReturnItemInput> Items);

public sealed record PurchaseOrderItemDto(
    int Id,
    int PurchaseOrderId,
    int ProductId,
    string ProductName,
    string Sku,
    string Unit,
    decimal OrderedQty,
    decimal EstimatedUnitCost,
    decimal LineTotal);

public sealed record PurchaseOrderDto(
    int Id,
    string OrderCode,
    string SupplierName,
    string? ExpectedDeliveryDate,
    string Note,
    PurchaseOrderStatus Status,
    decimal TotalEstimatedAmount,
    int CreatedBy,
    string CreatedByName,
    string CreatedAt,
    IReadOnlyList<PurchaseOrderItemDto> Items,
    int? SupplierId = null);

public sealed record CreatePurchaseOrderItemInput(int ProductId, decimal OrderedQty, decimal EstimatedUnitCost);

public sealed record CreatePurchaseOrderRequest(
    string SupplierName,
    string? ExpectedDeliveryDate,
    string Note,
    IReadOnlyList<CreatePurchaseOrderItemInput> Items,
    int? SupplierId = null);

public sealed record StockReceiptItemDto(
    int Id,
    int ReceiptId,
    int ProductId,
    string ProductName,
    string Sku,
    string Unit,
    decimal Quantity,
    decimal UnitCost,
    decimal LineTotal,
    string? BatchCode = null,
    DateTime? ExpiryDate = null);

public sealed record StockReceiptDto(
    int Id,
    string ReceiptCode,
    int CreatedBy,
    string CreatedByName,
    string SupplierName,
    decimal TotalCost,
    string Note,
    string CreatedAt,
    IReadOnlyList<StockReceiptItemDto> Items,
    int? PurchaseOrderId = null,
    string? PurchaseOrderCode = null,
    int? SupplierId = null);

public sealed record CreateStockReceiptItemInput(
    int ProductId,
    decimal Quantity,
    decimal UnitCost,
    string? BatchCode = null,
    DateTime? ExpiryDate = null);

public sealed record CreateStockReceiptRequest(
    string SupplierName,
    string Note,
    IReadOnlyList<CreateStockReceiptItemInput> Items,
    int? PurchaseOrderId = null,
    int? SupplierId = null);

public sealed record StockCheckItemDto(
    int Id,
    int CheckId,
    int ProductId,
    string ProductName,
    string Sku,
    string Unit,
    decimal SystemQty,
    decimal ActualQty,
    decimal DiffQty,
    string Reason);

public sealed record StockCheckDto(
    int Id,
    string CheckCode,
    int CreatedBy,
    string CreatedByName,
    string Note,
    string CreatedAt,
    IReadOnlyList<StockCheckItemDto> Items);

public sealed record CreateStockCheckItemInput(int ProductId, decimal ActualQty, string Reason);
public sealed record CreateStockCheckRequest(string Note, IReadOnlyList<CreateStockCheckItemInput> Items);

public sealed record StockIssueItemDto(
    int Id,
    int IssueId,
    int ProductId,
    string ProductName,
    string Sku,
    string Unit,
    decimal Quantity,
    decimal UnitCost,
    decimal LineTotal,
    string? Reason = null);

public sealed record StockIssueDto(
    int Id,
    string IssueCode,
    int CreatedBy,
    string CreatedByName,
    StockIssueType IssueType,
    decimal TotalCost,
    string Note,
    string CreatedAt,
    IReadOnlyList<StockIssueItemDto> Items,
    string? SupplierName = null,
    int? SupplierId = null);

public sealed record CreateStockIssueItemInput(int ProductId, decimal Quantity, string? Reason = null);

public sealed record CreateStockIssueRequest(
    StockIssueType IssueType,
    string Note,
    IReadOnlyList<CreateStockIssueItemInput> Items,
    string? SupplierName = null,
    int? SupplierId = null);

public sealed record AuditLogDto(
    int Id,
    int? UserId,
    string Username,
    string Action,
    string EntityType,
    string EntityId,
    string Details,
    string CreatedAt);

public sealed record PeriodSummaryDto(
    int OrdersCount,
    decimal Revenue,
    decimal Cogs = 0m,
    decimal GrossProfit = 0m,
    decimal Refunds = 0m);

public sealed record OverallSummaryDto(
    int OrdersCount,
    decimal Revenue,
    decimal AvgOrderValue,
    decimal Cogs = 0m,
    decimal GrossProfit = 0m,
    decimal GrossMarginPercent = 0m,
    decimal Refunds = 0m);

public sealed record InventoryCountDto(int TotalActiveProducts, int LowStockCount);
public sealed record PaymentBreakdownDto(PaymentMethod PaymentMethod, int OrdersCount, decimal TotalAmount);
public sealed record TopProductDto(int ProductId, string ProductName, string Sku, string Unit, decimal TotalQty, decimal TotalRevenue);
public sealed record LowStockProductDto(int Id, string Sku, string Name, string Unit, decimal StockQty, decimal MinStock, string CategoryName);

public sealed record ReportSummaryDto(
    PeriodSummaryDto Today,
    OverallSummaryDto Overall,
    InventoryCountDto Inventory,
    IReadOnlyList<PaymentBreakdownDto> PaymentBreakdown,
    IReadOnlyList<TopProductDto> TopProducts,
    IReadOnlyList<LowStockProductDto> LowStockProducts,
    DateTime? FromDate = null,
    DateTime? ToDate = null)
{
    public decimal TotalRevenue => Overall.Revenue;
    public decimal TotalCogs => Overall.Cogs;
    public decimal GrossProfit => Overall.GrossProfit;
    public decimal GrossMarginPercent => Overall.GrossMarginPercent;
    public decimal TotalRefunds => Overall.Refunds;
    public decimal TodayRevenue => Today.Revenue;
    public decimal TodayCogs => Today.Cogs;
    public decimal TodayGrossProfit => Today.GrossProfit;
    public int TotalOrders => Overall.OrdersCount;
    public int TodayOrders => Today.OrdersCount;
    public decimal AverageOrderValue => Overall.AvgOrderValue;
    public IReadOnlyList<PaymentBreakdownDto> RevenueByPayment => PaymentBreakdown;
}
