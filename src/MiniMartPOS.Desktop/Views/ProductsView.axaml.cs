using Avalonia.Controls;
using Avalonia.Input;
using MiniMartPOS.Presentation.ViewModels;

namespace MiniMartPOS.Desktop.Views;

public partial class ProductsView : UserControl
{
    public ProductsView()
    {
        InitializeComponent();
    }

    private void SearchBox_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is ProductsViewModel vm)
        {
            vm.RefreshProductsCommand.Execute(null);
        }
    }
}
