namespace MiniMartPOS.Core.Entities;

public sealed class Order
{
    public int Id { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public int CashierId { get; set; }
    public User? Cashier { get; set; }
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.CASH;
    public decimal AmountPaid { get; set; }
    public decimal ChangeAmount { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.COMPLETED;
    public int PointsEarned { get; set; }
    public int? CancelledBy { get; set; }
    public User? Canceller { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancelReason { get; set; }
    public string Note { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public List<OrderItem> Items { get; set; } = [];
}

public sealed class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal UnitCost { get; set; }
    public decimal LineTotal { get; set; }
}

public sealed class PurchaseOrder
{
    public int Id { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public string SupplierName { get; set; } = string.Empty;
    public string? ExpectedDeliveryDate { get; set; }
    public string Note { get; set; } = string.Empty;
    public PurchaseOrderStatus Status { get; set; } = PurchaseOrderStatus.DRAFT;
    public decimal TotalEstimatedAmount { get; set; }
    public int CreatedBy { get; set; }
    public User? Creator { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
    public List<PurchaseOrderItem> Items { get; set; } = [];
}

public sealed class PurchaseOrderItem
{
    public int Id { get; set; }
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public int OrderedQty { get; set; }
    public decimal EstimatedUnitCost { get; set; }
    public decimal LineTotal { get; set; }
}

public sealed class StockReceipt
{
    public int Id { get; set; }
    public string ReceiptCode { get; set; } = string.Empty;
    public int CreatedBy { get; set; }
    public User? Creator { get; set; }
    public int? PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    public string? PurchaseOrderCode { get; set; }
    public string SupplierName { get; set; } = string.Empty;
    public decimal TotalCost { get; set; }
    public string Note { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public List<StockReceiptItem> Items { get; set; } = [];
}

public sealed class StockReceiptItem
{
    public int Id { get; set; }
    public int ReceiptId { get; set; }
    public StockReceipt? Receipt { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal LineTotal { get; set; }
}

public sealed class StockCheck
{
    public int Id { get; set; }
    public string CheckCode { get; set; } = string.Empty;
    public int CreatedBy { get; set; }
    public User? Creator { get; set; }
    public string Note { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public List<StockCheckItem> Items { get; set; } = [];
}

public sealed class StockCheckItem
{
    public int Id { get; set; }
    public int CheckId { get; set; }
    public StockCheck? Check { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int SystemQty { get; set; }
    public int ActualQty { get; set; }
    public int DiffQty { get; set; }
    public string Reason { get; set; } = string.Empty;
}

public sealed class StockIssue
{
    public int Id { get; set; }
    public string IssueCode { get; set; } = string.Empty;
    public int CreatedBy { get; set; }
    public User? Creator { get; set; }
    public StockIssueType IssueType { get; set; } = StockIssueType.EXPIRED;
    public string? SupplierName { get; set; }
    public decimal TotalCost { get; set; }
    public string Note { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public List<StockIssueItem> Items { get; set; } = [];
}

public sealed class StockIssueItem
{
    public int Id { get; set; }
    public int IssueId { get; set; }
    public StockIssue? Issue { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal LineTotal { get; set; }
    public string? Reason { get; set; }
}
