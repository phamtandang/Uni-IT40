using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using MiniMartPOS.Presentation.Abstractions;

namespace MiniMartPOS.Desktop.Services;

public sealed class AvaloniaConfirmationService : IPlatformConfirmationService
{
    public async Task<bool> ConfirmAsync(string title, string message)
    {
        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner is null) return false;

        var dialog = new Window
        {
            Title = title,
            Width = 440,
            Height = 200,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brushes.White
        };

        var yesBtn = new Button
        {
            Content = "Xác nhận",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        yesBtn.Classes.Add("danger");
        yesBtn.Click += (_, _) => dialog.Close(true);

        var noBtn = new Button
        {
            Content = "Hủy bỏ",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        noBtn.Classes.Add("secondary");
        noBtn.Click += (_, _) => dialog.Close(false);

        var buttons = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            ColumnSpacing = 10,
            Margin = new Thickness(0, 12, 0, 0)
        };
        Grid.SetColumn(noBtn, 0);
        Grid.SetColumn(yesBtn, 1);
        buttons.Children.Add(noBtn);
        buttons.Children.Add(yesBtn);

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = SolidColorBrush.Parse("#B91C1C") },
                new TextBlock { Text = message, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = SolidColorBrush.Parse("#334155") },
                buttons
            }
        };

        var result = await dialog.ShowDialog<bool?>(owner);
        return result == true;
    }
}
