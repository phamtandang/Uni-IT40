using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using MiniMartPOS.Presentation.ViewModels;

namespace MiniMartPOS.Desktop.Views;

public partial class PosView : UserControl
{
    private PosViewModel? _attachedVm;

    public PosView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        AttachedToVisualTree += (_, _) => SearchBox.Focus();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_attachedVm is not null)
        {
            _attachedVm.OrderCreated -= OnOrderCreated;
            _attachedVm = null;
        }

        if (DataContext is PosViewModel vm)
        {
            _attachedVm = vm;
            _attachedVm.OrderCreated += OnOrderCreated;
        }
    }

    private async void OnOrderCreated(MiniMartPOS.Core.DTOs.CreateOrderResult result)
    {
        try
        {
            var owner = TopLevel.GetTopLevel(this) as Window;
            if (owner is null) return;
            await App.OpenReceiptDialogAsync(result.Order, result.PointsEarned, owner, _attachedVm?.CurrentStoreInfo);
        }
        catch (Exception ex)
        {
            if (_attachedVm is not null)
            {
                _attachedVm.ErrorMessage = $"Không thể mở cửa sổ hóa đơn: {ex.Message}";
            }
        }
    }

    private void SearchBox_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is PosViewModel vm)
        {
            vm.ScanBarcodeOrSearchCommand.Execute(null);
        }
    }
}
