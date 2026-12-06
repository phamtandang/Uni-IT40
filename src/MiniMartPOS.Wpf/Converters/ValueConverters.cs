using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using MiniMartPOS.Core.Entities;

namespace MiniMartPOS.Wpf.Converters;

public sealed class CurrencyVndConverter : IValueConverter
{
    private static readonly CultureInfo ViCulture = new("vi-VN");

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null) return "0 đ";
        var amount = value switch
        {
            decimal d => d,
            double db => (decimal)db,
            int i => i,
            long l => l,
            _ => 0m
        };
        return string.Format(ViCulture, "{0:N0} đ", Math.Round(amount, MidpointRounding.AwayFromZero));
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class PaymentMethodViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is PaymentMethod pm)
        {
            return pm switch
            {
                PaymentMethod.CASH => "Tiền mặt",
                PaymentMethod.TRANSFER => "VietQR Ngân hàng",
                PaymentMethod.MOMO => "Ví MoMo",
                PaymentMethod.CARD => "Thẻ ATM / POS",
                _ => pm.ToString()
            };
        }
        return string.Empty;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class RoleViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is UserRole role)
        {
            return role switch
            {
                UserRole.ADMIN => "Quản lý (ADMIN)",
                UserRole.CASHIER => "Thu ngân (CASHIER)",
                UserRole.WAREHOUSE => "Thủ kho (WAREHOUSE)",
                _ => role.ToString()
            };
        }
        return string.Empty;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class OrderStatusViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is OrderStatus st)
        {
            return st == OrderStatus.COMPLETED ? "Hoàn tất" : "Đã hủy";
        }
        return string.Empty;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class IssueTypeViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is StockIssueType t)
        {
            return t switch
            {
                StockIssueType.EXPIRED => "Xuất hủy cận date",
                StockIssueType.DAMAGED => "Xuất hỏng vỡ",
                StockIssueType.RETURN_SUPPLIER => "Trả nhà cung cấp",
                StockIssueType.INTERNAL => "Xuất nội bộ",
                _ => t.ToString()
            };
        }
        return string.Empty;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is Visibility.Visible;
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool b ? !b : true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool b ? !b : false;
}

public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is Visibility.Collapsed;
}

public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var hasValue = value is string s ? !string.IsNullOrWhiteSpace(s) : value is not null;
        return hasValue ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class UserStatusViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is UserStatus st)
        {
            return st switch
            {
                UserStatus.PENDING => "Chờ kích hoạt (PENDING)",
                UserStatus.ACTIVE => "Hoạt động (ACTIVE)",
                UserStatus.LOCKED => "Đã khóa (LOCKED)",
                UserStatus.SUSPENDED => "Tạm đình chỉ (SUSPENDED)",
                UserStatus.RESIGNED => "Đã nghỉ việc (RESIGNED)",
                _ => st.ToString()
            };
        }
        return string.Empty;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class UserStatusBrushConverter : IValueConverter
{
    private static readonly Brush PendingBrush = Freeze("#D97706");
    private static readonly Brush ActiveBrush = Freeze("#059669");
    private static readonly Brush LockedBrush = Freeze("#DC2626");
    private static readonly Brush SuspendedBrush = Freeze("#7C3AED");
    private static readonly Brush ResignedBrush = Freeze("#64748B");

    private static Brush Freeze(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is UserStatus st)
        {
            return st switch
            {
                UserStatus.PENDING => PendingBrush,
                UserStatus.ACTIVE => ActiveBrush,
                UserStatus.LOCKED => LockedBrush,
                UserStatus.SUSPENDED => SuspendedBrush,
                UserStatus.RESIGNED => ResignedBrush,
                _ => ResignedBrush
            };
        }
        return ResignedBrush;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class RaciLevelViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is RaciLevel lvl)
        {
            return lvl switch
            {
                RaciLevel.A => "A — Chịu trách nhiệm (Accountable)",
                RaciLevel.R => "R — Thực thi (Responsible)",
                RaciLevel.C => "C — Tham vấn (Consulted)",
                RaciLevel.I => "I — Được thông báo (Informed)",
                _ => "— Không cấp quyền (NONE)"
            };
        }
        return string.Empty;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class NavActiveBrushConverter : IValueConverter
{
    private static readonly Brush ActiveBrush = CreateFrozen("#059669");
    private static readonly Brush InactiveBrush = Brushes.Transparent;

    private static Brush CreateFrozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var current = value?.ToString();
        var target = parameter?.ToString();
        return string.Equals(current, target, StringComparison.Ordinal) ? ActiveBrush : InactiveBrush;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class ShiftStatusViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is ShiftStatus st
        ? (st == ShiftStatus.OPEN ? "Đang mở ca" : "Đã chốt ca")
        : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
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

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class PurchaseOrderStatusViConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is PurchaseOrderStatus st)
        {
            return st switch
            {
                PurchaseOrderStatus.DRAFT => "Nháp (DRAFT)",
                PurchaseOrderStatus.APPROVED => "Đã duyệt (APPROVED)",
                PurchaseOrderStatus.RECEIVED => "Đã nhập kho (RECEIVED)",
                PurchaseOrderStatus.CANCELLED => "Đã hủy (CANCELLED)",
                _ => st.ToString()
            };
        }
        return string.Empty;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
