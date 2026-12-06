using System.Windows;
using System.Windows.Input;
using MiniMartPOS.Presentation.ViewModels;

namespace MiniMartPOS.Wpf.Windows;

public partial class LoginWindow : Window
{
    private readonly LoginViewModel _vm;

    public LoginWindow(LoginViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        Loaded += (_, _) => UsernameBox.Focus();
    }

    private void PwdBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_vm.Password != PwdBox.Password)
        {
            _vm.Password = PwdBox.Password;
        }
    }

    private void PwdBox_OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _vm.LoginCommand.CanExecute(null))
        {
            _vm.LoginCommand.Execute(null);
        }
    }

    private void DemoButton_Click(object sender, RoutedEventArgs e)
    {
        PwdBox.Password = _vm.Password;
    }
}
