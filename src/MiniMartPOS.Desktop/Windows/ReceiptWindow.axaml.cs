using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using MiniMartPOS.Desktop.ViewModels;

namespace MiniMartPOS.Desktop.Windows;

public partial class ReceiptWindow : Window
{
    public ReceiptWindow()
    {
        InitializeComponent();
    }

    public ReceiptWindow(ReceiptViewModel vm) : this()
    {
        DataContext = vm;
    }

    private void PrintExport_OnClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ReceiptViewModel vm) return;

        try
        {
            var receiptsDir = Path.Combine(AppContext.BaseDirectory, "receipts");
            Directory.CreateDirectory(receiptsDir);
            var outPath = Path.Combine(receiptsDir, $"BM01_{vm.Order.OrderCode}.png");

            var target = ReceiptPaperBorder;
            var width = target.Bounds.Width > 0 ? target.Bounds.Width : vm.ReceiptWidth;
            var height = target.Bounds.Height > 0 ? target.Bounds.Height : 640;
            target.Measure(new Size(width, double.PositiveInfinity));
            var desiredHeight = Math.Max(height, target.DesiredSize.Height);
            target.Arrange(new Rect(0, 0, width, desiredHeight));
            target.UpdateLayout();

            const double scale = 2.0;
            var pixelSize = new PixelSize(
                Math.Max(1, (int)Math.Ceiling(width * scale)),
                Math.Max(1, (int)Math.Ceiling(desiredHeight * scale)));
            using var rtb = new RenderTargetBitmap(pixelSize, new Vector(96 * scale, 96 * scale));
            rtb.Render(target);
            rtb.Save(outPath);

            vm.SetExportedPath(outPath);
        }
        catch (Exception ex)
        {
            vm.SetExportError(ex.Message);
        }
    }

    private void Close_OnClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
