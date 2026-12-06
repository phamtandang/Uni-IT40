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
    int StockQty,
    int MinStock,
    bool IsActive,
    string CreatedAt);

public sealed record CreateProductRequest(
    int CategoryId,
    string Sku,
    string? Barcode,
    string Name,
    string Unit,
    decimal CostPrice,
    decimal SalePrice,
    int StockQty = 0,
    int MinStock = 5,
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
    int? StockQty = null,
    int? MinStock = null,
    bool? IsActive = null);

public sealed record CustomerDto(
    int Id,
    string Name,
    string Phone,
    int Points,
    string CreatedAt);

public sealed record SaveCustomerRequest(
    string Name,
    string Phone);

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

public sealed record OrderItemDto(
    int Id,
    int OrderId,
    int ProductId,
    string ProductName,
    string Sku,
    string Unit,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    decimal UnitCost = 0m);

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
    int TotalItems,
    IReadOnlyList<OrderItemDto> Items,
    int PointsEarned = 0,
    int? CancelledBy = null,
    string? CancelledByName = null,
    DateTime? CancelledAt = null,
    string? CancelReason = null);

public sealed record CreateOrderItemInput(int ProductId, int Quantity);

public sealed record CreateOrderRequest(
    int? CustomerId,
    decimal DiscountAmount,
    PaymentMethod PaymentMethod,
    decimal? AmountPaid,
    string Note,
    IReadOnlyList<CreateOrderItemInput> Items);

public sealed record CreateOrderResult(OrderDto Order, int PointsEarned);

public sealed record PurchaseOrderItemDto(
    int Id,
    int PurchaseOrderId,
    int ProductId,
    string ProductName,
    string Sku,
    string Unit,
    int OrderedQty,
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
    IReadOnlyList<PurchaseOrderItemDto> Items);

public sealed record CreatePurchaseOrderItemInput(int ProductId, int OrderedQty, decimal EstimatedUnitCost);

public sealed record CreatePurchaseOrderRequest(
    string SupplierName,
    string? ExpectedDeliveryDate,
    string Note,
    IReadOnlyList<CreatePurchaseOrderItemInput> Items);

public sealed record StockReceiptItemDto(
    int Id,
    int ReceiptId,
    int ProductId,
    string ProductName,
    string Sku,
    string Unit,
    int Quantity,
    decimal UnitCost,
    decimal LineTotal);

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
    string? PurchaseOrderCode = null);

public sealed record CreateStockReceiptItemInput(int ProductId, int Quantity, decimal UnitCost);

public sealed record CreateStockReceiptRequest(
    string SupplierName,
    string Note,
    IReadOnlyList<CreateStockReceiptItemInput> Items,
    int? PurchaseOrderId = null);

public sealed record StockCheckItemDto(
    int Id,
    int CheckId,
    int ProductId,
    string ProductName,
    string Sku,
    string Unit,
    int SystemQty,
    int ActualQty,
    int DiffQty,
    string Reason);

public sealed record StockCheckDto(
    int Id,
    string CheckCode,
    int CreatedBy,
    string CreatedByName,
    string Note,
    string CreatedAt,
    IReadOnlyList<StockCheckItemDto> Items);

public sealed record CreateStockCheckItemInput(int ProductId, int ActualQty, string Reason);
public sealed record CreateStockCheckRequest(string Note, IReadOnlyList<CreateStockCheckItemInput> Items);

public sealed record StockIssueItemDto(
    int Id,
    int IssueId,
    int ProductId,
    string ProductName,
    string Sku,
    string Unit,
    int Quantity,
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
    string? SupplierName = null);

public sealed record CreateStockIssueItemInput(int ProductId, int Quantity, string? Reason = null);

public sealed record CreateStockIssueRequest(
    StockIssueType IssueType,
    string Note,
    IReadOnlyList<CreateStockIssueItemInput> Items,
    string? SupplierName = null);

public sealed record PeriodSummaryDto(
    int OrdersCount,
    decimal Revenue,
    decimal Cogs = 0m,
    decimal GrossProfit = 0m);

public sealed record OverallSummaryDto(
    int OrdersCount,
    decimal Revenue,
    decimal AvgOrderValue,
    decimal Cogs = 0m,
    decimal GrossProfit = 0m,
    decimal GrossMarginPercent = 0m);

public sealed record InventoryCountDto(int TotalActiveProducts, int LowStockCount);
public sealed record PaymentBreakdownDto(PaymentMethod PaymentMethod, int OrdersCount, decimal TotalAmount);
public sealed record TopProductDto(int ProductId, string ProductName, string Sku, string Unit, int TotalQty, decimal TotalRevenue);
public sealed record LowStockProductDto(int Id, string Sku, string Name, string Unit, int StockQty, int MinStock, string CategoryName);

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
    public decimal TodayRevenue => Today.Revenue;
    public decimal TodayCogs => Today.Cogs;
    public decimal TodayGrossProfit => Today.GrossProfit;
    public int TotalOrders => Overall.OrdersCount;
    public int TodayOrders => Today.OrdersCount;
    public decimal AverageOrderValue => Overall.AvgOrderValue;
    public IReadOnlyList<PaymentBreakdownDto> RevenueByPayment => PaymentBreakdown;
}
