using System.Windows;
using System.Windows.Input;
using MiniMartPOS.Presentation.ViewModels;

namespace MiniMartPOS.Wpf.Windows;

public partial class ChangePasswordWindow : Window
{
    private readonly ChangePasswordViewModel _vm;

    public ChangePasswordWindow(ChangePasswordViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        _vm.Succeeded += OnSucceeded;
        Loaded += (_, _) => CurrentPwdBox.Focus();
    }

    private void OnSucceeded()
    {
        DialogResult = true;
        Close();
    }

    private void CurrentPwdBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        _vm.CurrentPassword = CurrentPwdBox.Password;
    }

    private void NewPwdBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        _vm.NewPassword = NewPwdBox.Password;
    }

    private void ConfirmPwdBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        _vm.ConfirmPassword = ConfirmPwdBox.Password;
    }

    private void ConfirmPwdBox_OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _vm.SubmitCommand.CanExecute(null))
        {
            _vm.SubmitCommand.Execute(null);
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
