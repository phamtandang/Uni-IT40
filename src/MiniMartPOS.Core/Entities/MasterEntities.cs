using MiniMartPOS.Core.Config;

namespace MiniMartPOS.Core.Entities;

public sealed class User
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.CASHIER;
    public UserStatus Status { get; set; } = UserStatus.ACTIVE;
    public bool IsActive { get; set; } = true;
    public int FailedLoginCount { get; set; }
    public bool MustChangePassword { get; set; }
    public string? LastLoginAt { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
    public List<UserFunctionRaci> RaciAssignments { get; set; } = [];
}

public sealed class UserFunctionRaci
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public AppFunction FunctionCode { get; set; }
    public RaciLevel RaciLevel { get; set; } = RaciLevel.NONE;
    public string UpdatedAt { get; set; } = string.Empty;
}

public sealed class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<Product> Products { get; set; } = [];
}

public sealed class Product
{
    public int Id { get; set; }
    public int CategoryId { get; set; }
    public Category? Category { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string? Barcode { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Unit { get; set; } = "Cái";
    public decimal CostPrice { get; set; }
    public decimal SalePrice { get; set; }
    public int StockQty { get; set; }
    public int MinStock { get; set; } = 5;
    public bool IsActive { get; set; } = true;
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public int Points { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class StoreSetting
{
    public int Id { get; set; } = 1;
    public string StoreName { get; set; } = string.Empty;
    public string BusinessType { get; set; } = "Hộ Kinh Doanh (HKD)";
    public string Address { get; set; } = string.Empty;
    public string Hotline { get; set; } = string.Empty;
    public string BankName { get; set; } = "MB Bank";
    public string BankCode { get; set; } = string.Empty;
    public string BankBin { get; set; } = string.Empty;
    public string BankAccount { get; set; } = string.Empty;
    public string BankAccountName { get; set; } = string.Empty;
    public string MomoPhone { get; set; } = string.Empty;
    public string MomoName { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;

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
