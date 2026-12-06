using System.Windows;
using System.Windows.Controls;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Presentation.ViewModels;

namespace MiniMartPOS.Wpf.Views;

public partial class PosView : UserControl
{
    public PosView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => BarcodeSearchBox.Focus();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is PosViewModel oldVm)
        {
            oldVm.OrderCreated -= HandleOrderCreated;
        }
        if (e.NewValue is PosViewModel newVm)
        {
            newVm.OrderCreated += HandleOrderCreated;
        }
    }

    private void HandleOrderCreated(CreateOrderResult result)
    {
        var store = (DataContext as PosViewModel)?.CurrentStoreInfo;
        App.OpenReceiptDialog(result.Order, result.PointsEarned, Window.GetWindow(this), store);
    }
}
