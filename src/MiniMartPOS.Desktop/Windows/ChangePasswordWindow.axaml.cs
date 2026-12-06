using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using MiniMartPOS.Presentation.ViewModels;

namespace MiniMartPOS.Desktop.Windows;

public partial class ChangePasswordWindow : Window
{
    public ChangePasswordWindow()
    {
        InitializeComponent();
    }

    public ChangePasswordWindow(ChangePasswordViewModel vm) : this()
    {
        DataContext = vm;
        vm.Succeeded += () => Close(true);
    }

    private void ConfirmPwdBox_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is ChangePasswordViewModel vm && vm.SubmitCommand.CanExecute(null))
        {
            vm.SubmitCommand.Execute(null);
        }
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }
}
