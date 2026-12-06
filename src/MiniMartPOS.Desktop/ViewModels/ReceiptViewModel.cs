using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Desktop.Printing;

namespace MiniMartPOS.Desktop.ViewModels;

public sealed partial class ReceiptViewModel : ObservableObject
{
    public OrderDto Order { get; }
    public StoreInfo Store { get; }
    public int PointsEarned { get; }

    [ObservableProperty]
    private string _paperMode = "K80";

    [ObservableProperty]
    private QrPaymentMode _qrMode;

    [ObservableProperty]
    private Bitmap? _qrBitmap;

    [ObservableProperty]
    private string? _statusMessage;

    public bool IsK80 => PaperMode == "K80";
    public bool IsA5 => PaperMode == "A5";
    public double ReceiptWidth => IsK80 ? 360 : 580;

    public bool IsBankQr => QrMode == QrPaymentMode.Bank;
    public bool IsMomoQr => QrMode == QrPaymentMode.Momo;
    public bool IsNoQr => QrMode == QrPaymentMode.None;
    public bool HasQr => QrMode != QrPaymentMode.None && QrBitmap is not null;

    public string QrTitle => QrMode == QrPaymentMode.Momo
        ? "QUÉT MÃ QR VÍ MOMO"
        : "QUÉT MÃ VIETQR NGÂN HÀNG";

    public string QrAccountLine => QrMode == QrPaymentMode.Momo
        ? $"MoMo: {Store.PaymentAccounts.MomoPhone} · {Store.PaymentAccounts.MomoName}"
        : $"{Store.PaymentAccounts.BankName}: {Store.PaymentAccounts.BankAccount} · {Store.PaymentAccounts.BankAccountName}";

    public string TransferNoteLine => $"Nội dung CK: TT {Order.OrderCode}";
    public string CustomerDisplayName => string.IsNullOrWhiteSpace(Order.CustomerName)
        ? "Khách lẻ"
        : (string.IsNullOrWhiteSpace(Order.CustomerPhone)
            ? Order.CustomerName!
            : $"{Order.CustomerName} ({Order.CustomerPhone})");
    public bool HasDiscount => Order.DiscountAmount > 0;
    public bool HasPointsDiscount => Order.PointsDiscountAmount > 0;
    public bool HasPointsEarned => PointsEarned > 0;
    public bool IsCancelled => Order.Status == OrderStatus.CANCELLED;

    public ReceiptViewModel(OrderDto order, StoreInfo? store = null, int pointsEarned = 0)
    {
        Order = order;
        Store = store ?? StoreConfig.Default;
        PointsEarned = pointsEarned;
        _qrMode = order.PaymentMethod == PaymentMethod.MOMO ? QrPaymentMode.Momo : QrPaymentMode.Bank;
        RefreshQr();
    }

    [RelayCommand]
    private void SetPaperMode(string mode)
    {
        PaperMode = mode == "A5" ? "A5" : "K80";
        OnPropertyChanged(nameof(IsK80));
        OnPropertyChanged(nameof(IsA5));
        OnPropertyChanged(nameof(ReceiptWidth));
    }

    [RelayCommand]
    private void SetQrMode(string modeName)
    {
        QrMode = modeName switch
        {
            "Momo" => QrPaymentMode.Momo,
            "None" => QrPaymentMode.None,
            _ => QrPaymentMode.Bank
        };
        OnPropertyChanged(nameof(IsBankQr));
        OnPropertyChanged(nameof(IsMomoQr));
        OnPropertyChanged(nameof(IsNoQr));
        OnPropertyChanged(nameof(QrTitle));
        OnPropertyChanged(nameof(QrAccountLine));
        RefreshQr();
    }

    public void SetExportedPath(string filePath)
    {
        StatusMessage = $"Đã xuất phiếu BM01 khổ {PaperMode}: {filePath}";
    }

    public void SetExportError(string message)
    {
        StatusMessage = $"Lỗi xuất hóa đơn: {message}";
    }

    private void RefreshQr()
    {
        var old = QrBitmap;
        var payload = QrPayloadBuilder.BuildPayload(QrMode, Order.OrderCode, Order.TotalAmount, Store);
        QrBitmap = QrBitmapHelper.GenerateQrBitmap(payload, pixelsPerModule: 7);
        old?.Dispose();
        OnPropertyChanged(nameof(HasQr));
    }
}
