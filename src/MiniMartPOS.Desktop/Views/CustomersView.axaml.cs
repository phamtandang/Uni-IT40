using Avalonia.Controls;
using Avalonia.Input;
using MiniMartPOS.Presentation.ViewModels;

namespace MiniMartPOS.Desktop.Views;

public partial class CustomersView : UserControl
{
    public CustomersView()
    {
        InitializeComponent();
    }

    private void SearchBox_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is CustomersViewModel vm)
        {
            vm.SearchCommand.Execute(null);
        }
    }
}
