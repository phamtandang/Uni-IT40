using MiniMartPOS.Core.Entities;

namespace MiniMartPOS.Core.Security;

public sealed record AppFunctionMeta(AppFunction Code, string DisplayName, string ModuleGroup);

public static class RaciPolicy
{
    public static IReadOnlyList<AppFunctionMeta> FunctionCatalog { get; } =
    [
        new(AppFunction.POS_SALES, "Bán hàng tại quầy (POS) & In BM01", "Bán hàng"),
        new(AppFunction.ORDER_HISTORY, "Tra cứu & In lại Hóa đơn (BM01)", "Bán hàng"),
        new(AppFunction.ORDER_CANCEL, "Hủy hóa đơn & Hoàn trả tồn kho", "Bán hàng"),
        new(AppFunction.PRODUCT_CATALOG, "Quản lý Danh mục & Sản phẩm", "Hàng hóa"),
        new(AppFunction.STOCK_RECEIPT, "Lập Phiếu nhập kho (BM03)", "Kho hàng"),
        new(AppFunction.STOCK_CHECK, "Lập Phiếu kiểm kho (BM04)", "Kho hàng"),
        new(AppFunction.STOCK_ISSUE, "Lập Phiếu xuất kho (BM05)", "Kho hàng"),
        new(AppFunction.CUSTOMER_LOYALTY, "Khách hàng thành viên & Tích điểm", "Bán hàng"),
        new(AppFunction.REPORTS_ANALYTICS, "Báo cáo Doanh thu & Cảnh báo BM02", "Báo cáo"),
        new(AppFunction.USER_RACI_ADMIN, "Quản trị Nhân sự & Gán quyền RACI", "Hệ thống"),
    ];

    public static string GetDisplayName(AppFunction fn) =>
        FunctionCatalog.FirstOrDefault(f => f.Code == fn)?.DisplayName ?? fn.ToString();

    public static Dictionary<AppFunction, RaciLevel> GetDefaultMatrix(UserRole role) => role switch
    {
        UserRole.ADMIN => new Dictionary<AppFunction, RaciLevel>
        {
            [AppFunction.POS_SALES] = RaciLevel.A,
            [AppFunction.ORDER_HISTORY] = RaciLevel.A,
            [AppFunction.ORDER_CANCEL] = RaciLevel.A,
            [AppFunction.PRODUCT_CATALOG] = RaciLevel.A,
            [AppFunction.STOCK_RECEIPT] = RaciLevel.A,
            [AppFunction.STOCK_CHECK] = RaciLevel.A,
            [AppFunction.STOCK_ISSUE] = RaciLevel.A,
            [AppFunction.CUSTOMER_LOYALTY] = RaciLevel.A,
            [AppFunction.REPORTS_ANALYTICS] = RaciLevel.A,
            [AppFunction.USER_RACI_ADMIN] = RaciLevel.A,
        },
        UserRole.CASHIER => new Dictionary<AppFunction, RaciLevel>
        {
            [AppFunction.POS_SALES] = RaciLevel.R,
            [AppFunction.ORDER_HISTORY] = RaciLevel.R,
            [AppFunction.ORDER_CANCEL] = RaciLevel.I,
            [AppFunction.PRODUCT_CATALOG] = RaciLevel.I,
            [AppFunction.STOCK_RECEIPT] = RaciLevel.NONE,
            [AppFunction.STOCK_CHECK] = RaciLevel.NONE,
            [AppFunction.STOCK_ISSUE] = RaciLevel.NONE,
            [AppFunction.CUSTOMER_LOYALTY] = RaciLevel.R,
            [AppFunction.REPORTS_ANALYTICS] = RaciLevel.I,
            [AppFunction.USER_RACI_ADMIN] = RaciLevel.NONE,
        },
        UserRole.WAREHOUSE => new Dictionary<AppFunction, RaciLevel>
        {
            [AppFunction.POS_SALES] = RaciLevel.NONE,
            [AppFunction.ORDER_HISTORY] = RaciLevel.NONE,
            [AppFunction.ORDER_CANCEL] = RaciLevel.NONE,
            [AppFunction.PRODUCT_CATALOG] = RaciLevel.R,
            [AppFunction.STOCK_RECEIPT] = RaciLevel.R,
            [AppFunction.STOCK_CHECK] = RaciLevel.R,
            [AppFunction.STOCK_ISSUE] = RaciLevel.R,
            [AppFunction.CUSTOMER_LOYALTY] = RaciLevel.NONE,
            [AppFunction.REPORTS_ANALYTICS] = RaciLevel.C,
            [AppFunction.USER_RACI_ADMIN] = RaciLevel.NONE,
        },
        _ => Enum.GetValues<AppFunction>().ToDictionary(f => f, _ => RaciLevel.NONE)
    };
}
