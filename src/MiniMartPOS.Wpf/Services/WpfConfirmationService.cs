using System.Windows;
using MiniMartPOS.Presentation.Abstractions;

namespace MiniMartPOS.Wpf.Services;

public sealed class WpfConfirmationService : IPlatformConfirmationService
{
    public Task<bool> ConfirmAsync(string title, string message)
    {
        var result = MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning);
        return Task.FromResult(result == MessageBoxResult.Yes);
    }
}
