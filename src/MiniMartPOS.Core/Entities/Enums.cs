namespace MiniMartPOS.Core.Entities;

public enum UserRole
{
    ADMIN,
    CASHIER,
    WAREHOUSE
}

public enum UserStatus
{
    PENDING,
    ACTIVE,
    LOCKED,
    SUSPENDED,
    RESIGNED
}

public enum AppFunction
{
    POS_SALES,
    ORDER_HISTORY,
    ORDER_CANCEL,
    PRODUCT_CATALOG,
    STOCK_RECEIPT,
    STOCK_CHECK,
    STOCK_ISSUE,
    CUSTOMER_LOYALTY,
    REPORTS_ANALYTICS,
    USER_RACI_ADMIN
}

public enum RaciLevel
{
    NONE,
    I,
    C,
    R,
    A
}

public enum PaymentMethod
{
    CASH,
    TRANSFER,
    MOMO,
    CARD
}

public enum OrderStatus
{
    COMPLETED,
    CANCELLED
}

public enum StockIssueType
{
    EXPIRED,
    DAMAGED,
    RETURN_SUPPLIER,
    INTERNAL
}

public enum PurchaseOrderStatus
{
    DRAFT,
    APPROVED,
    RECEIVED,
    CANCELLED
}

public enum ShiftStatus
{
    OPEN,
    CLOSED
}

public enum PointTransactionType
{
    EARN,
    REDEEM,
    REFUND_EARN,
    REFUND_REDEEM
}
