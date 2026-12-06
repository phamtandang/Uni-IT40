using System.Windows.Documents;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Wpf.Printing;

namespace MiniMartPOS.Wpf.ViewModels;

public sealed partial class ReceiptViewModel : ObservableObject
{
    public OrderDto Order { get; }
    public StoreInfo Store { get; }
    public int PointsEarned { get; }

    [ObservableProperty]
    private ReceiptPaperSize _paperSize = ReceiptPaperSize.K80;

    [ObservableProperty]
    private QrPaymentMode _qrMode;

    [ObservableProperty]
    private FlowDocument _document;

    public bool IsK80 => PaperSize == ReceiptPaperSize.K80;
    public bool IsA5 => PaperSize == ReceiptPaperSize.A5;
    public bool IsBankQr => QrMode == QrPaymentMode.Bank;
    public bool IsMomoQr => QrMode == QrPaymentMode.Momo;
    public bool IsNoQr => QrMode == QrPaymentMode.None;

    public ReceiptViewModel(OrderDto order, StoreInfo? store = null, int pointsEarned = 0)
    {
        Order = order;
        Store = store ?? StoreConfig.Default;
        PointsEarned = pointsEarned;
        _qrMode = order.PaymentMethod == PaymentMethod.MOMO ? QrPaymentMode.Momo : QrPaymentMode.Bank;
        _document = ReceiptDocumentBuilder.Build(Order, Store, _paperSize, _qrMode, PointsEarned);
    }

    [RelayCommand]
    private void SetPaperSize(ReceiptPaperSize size)
    {
        PaperSize = size;
        OnPropertyChanged(nameof(IsK80));
        OnPropertyChanged(nameof(IsA5));
        RebuildDocument();
    }

    [RelayCommand]
    private void SetQrMode(QrPaymentMode mode)
    {
        QrMode = mode;
        OnPropertyChanged(nameof(IsBankQr));
        OnPropertyChanged(nameof(IsMomoQr));
        OnPropertyChanged(nameof(IsNoQr));
        RebuildDocument();
    }

    private void RebuildDocument()
    {
        Document = ReceiptDocumentBuilder.Build(Order, Store, PaperSize, QrMode, PointsEarned);
    }
}
