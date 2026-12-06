using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using MiniMartPOS.Core.Entities;

namespace MiniMartPOS.Desktop.Converters;

public sealed class VndConverter : IValueConverter
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        decimal amount = value switch
        {
            decimal d => d,
            int i => i,
            long l => l,
            double db => (decimal)db,
            _ => 0m
        };
        return $"{amount.ToString("#,0", ViCulture)} đ";
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => decimal.TryParse(value?.ToString()?.Replace(".", "").Replace(",", "").Replace("đ", "").Trim(), out var v) ? v : 0m;
}

public sealed class PaymentMethodViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        PaymentMethod.CASH => "Tiền mặt",
        PaymentMethod.TRANSFER => "VietQR Ngân hàng",
        PaymentMethod.MOMO => "Ví MoMo",
        PaymentMethod.CARD => "Thẻ ngân hàng",
        _ => value?.ToString() ?? string.Empty
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => BindingOperations.DoNothing;
}

public sealed class OrderStatusViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        OrderStatus.COMPLETED => "Hoàn tất",
        OrderStatus.CANCELLED => "Đã hủy",
        _ => value?.ToString() ?? string.Empty
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => BindingOperations.DoNothing;
}

public sealed class OrderStatusBrushConverter : IValueConverter
{
    private static readonly IBrush CompletedBrush = SolidColorBrush.Parse("#059669");
    private static readonly IBrush CancelledBrush = SolidColorBrush.Parse("#DC2626");

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        OrderStatus.COMPLETED => CompletedBrush,
        OrderStatus.CANCELLED => CancelledBrush,
        _ => SolidColorBrush.Parse("#475569")
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Avalonia.Data.BindingOperations.DoNothing;
}

public sealed class UserRoleViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        UserRole.ADMIN => "Quản lý (ADMIN)",
        UserRole.CASHIER => "Thu ngân (CASHIER)",
        UserRole.WAREHOUSE => "Thủ kho (WAREHOUSE)",
        _ => value?.ToString() ?? string.Empty
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Avalonia.Data.BindingOperations.DoNothing;
}

public sealed class UserStatusViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        UserStatus.PENDING => "PENDING (Chờ duyệt)",
        UserStatus.ACTIVE => "ACTIVE (Hoạt động)",
        UserStatus.LOCKED => "LOCKED (Khóa)",
        UserStatus.SUSPENDED => "SUSPENDED (Đình chỉ)",
        UserStatus.RESIGNED => "RESIGNED (Nghỉ việc)",
        _ => value?.ToString() ?? string.Empty
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Avalonia.Data.BindingOperations.DoNothing;
}

public sealed class UserStatusShortConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        UserStatus.PENDING => "PENDING",
        UserStatus.ACTIVE => "ACTIVE",
        UserStatus.LOCKED => "LOCKED",
        UserStatus.SUSPENDED => "SUSPENDED",
        UserStatus.RESIGNED => "RESIGNED",
        _ => value?.ToString() ?? string.Empty
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Avalonia.Data.BindingOperations.DoNothing;
}

public sealed class UserStatusBrushConverter : IValueConverter
{
    private static readonly IBrush ActiveBrush = SolidColorBrush.Parse("#059669");
    private static readonly IBrush PendingBrush = SolidColorBrush.Parse("#D97706");
    private static readonly IBrush LockedBrush = SolidColorBrush.Parse("#DC2626");
    private static readonly IBrush SuspendedBrush = SolidColorBrush.Parse("#7C3AED");
    private static readonly IBrush ResignedBrush = SolidColorBrush.Parse("#64748B");

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        UserStatus.ACTIVE => ActiveBrush,
        UserStatus.PENDING => PendingBrush,
        UserStatus.LOCKED => LockedBrush,
        UserStatus.SUSPENDED => SuspendedBrush,
        UserStatus.RESIGNED => ResignedBrush,
        _ => ResignedBrush
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Avalonia.Data.BindingOperations.DoNothing;
}

public sealed class RaciLevelViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        RaciLevel.A => "A — Phê duyệt & Toàn quyền",
        RaciLevel.R => "R — Thực thi (Responsible)",
        RaciLevel.C => "C — Tham vấn (Consulted)",
        RaciLevel.I => "I — Được thông báo (Chỉ xem)",
        RaciLevel.NONE => "— Không cấp quyền (NONE)",
        _ => value?.ToString() ?? string.Empty
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Avalonia.Data.BindingOperations.DoNothing;
}

public sealed class StockIssueTypeViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        StockIssueType.EXPIRED => "Xuất hủy cận date",
        StockIssueType.DAMAGED => "Xuất hàng hỏng vỡ",
        StockIssueType.RETURN_SUPPLIER => "Trả nhà cung cấp",
        StockIssueType.INTERNAL => "Xuất dùng nội bộ",
        _ => value?.ToString() ?? string.Empty
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Avalonia.Data.BindingOperations.DoNothing;
}

public sealed class BoolToActiveTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Đang bán" : "Ngừng bán";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Avalonia.Data.BindingOperations.DoNothing;
}

public sealed class LowStockBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is MiniMartPOS.Core.DTOs.ProductDto p && p.StockQty <= p.MinStock)
        {
            return SolidColorBrush.Parse("#DC2626");
        }
        return SolidColorBrush.Parse("#059669");
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Avalonia.Data.BindingOperations.DoNothing;
}

public sealed class PurchaseOrderStatusViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        PurchaseOrderStatus.DRAFT => "Nháp",
        PurchaseOrderStatus.APPROVED => "Đã duyệt",
        PurchaseOrderStatus.RECEIVED => "Đã nhập kho",
        PurchaseOrderStatus.CANCELLED => "Đã hủy",
        _ => value?.ToString() ?? string.Empty
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Avalonia.Data.BindingOperations.DoNothing;
}

public sealed class ShiftStatusViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is ShiftStatus st
        ? (st == ShiftStatus.OPEN ? "Đang mở ca" : "Đã chốt ca")
        : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Avalonia.Data.BindingOperations.DoNothing;
}

public sealed class PointTxTypeViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is PointTransactionType t
        ? t switch
        {
            PointTransactionType.EARN => "Tích điểm",
            PointTransactionType.REDEEM => "Đổi điểm",
            PointTransactionType.REFUND_EARN => "Hoàn trừ điểm tích",
            PointTransactionType.REFUND_REDEEM => "Hoàn lại điểm đổi",
            _ => t.ToString()
        }
        : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Avalonia.Data.BindingOperations.DoNothing;
}

internal static class BindingOperations
{
    public static readonly object DoNothing = Avalonia.Data.BindingOperations.DoNothing;
}
