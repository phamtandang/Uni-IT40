using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.DTOs;

namespace MiniMartPOS.Presentation.Abstractions;

public interface IPlatformConfirmationService
{
    Task<bool> ConfirmAsync(string title, string message);
}

public interface IReceiptPrintAdapter
{
    Task<string> PrintOrExportAsync(
        OrderDto order,
        StoreInfo store,
        string paperSize,
        string qrMode,
        int pointsEarned);
}
