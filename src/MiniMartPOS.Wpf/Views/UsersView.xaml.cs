using System.Windows;
using System.Windows.Controls;
using MiniMartPOS.Presentation.ViewModels;

namespace MiniMartPOS.Wpf.Views;

public partial class UsersView : UserControl
{
    public UsersView()
    {
        InitializeComponent();
    }

    private void NewUserPwdBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is UsersViewModel vm)
        {
            vm.NewPassword = NewUserPwdBox.Password;
        }
    }

    private void ResetPwdBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is UsersViewModel vm)
        {
            vm.ResetPasswordText = ResetPwdBox.Password;
        }
    }

    private async void CreateUserButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is UsersViewModel vm)
        {
            await vm.CreateUserCommand.ExecuteAsync(null);
            if (string.IsNullOrEmpty(vm.NewPassword))
            {
                NewUserPwdBox.Password = string.Empty;
            }
        }
    }

    private async void ResetPasswordButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is UsersViewModel vm)
        {
            await vm.ResetPasswordCommand.ExecuteAsync(null);
            if (string.IsNullOrEmpty(vm.ResetPasswordText))
            {
                ResetPwdBox.Password = string.Empty;
            }
        }
    }

    private void ResignButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not UsersViewModel vm || vm.SelectedUser is null) return;
        var confirm = MessageBox.Show(
            $"Xác nhận chuyển nhân viên \"{vm.SelectedUser.FullName}\" ({vm.SelectedUser.Username}) sang trạng thái RESIGNED (Nghỉ việc)?\nThao tác này thu hồi quyền vĩnh viễn và KHÔNG thể hoàn tác.",
            "Xác nhận trạng thái Nghỉ việc (RESIGNED)",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm == MessageBoxResult.Yes)
        {
            vm.ResignUserCommand.Execute(vm.SelectedUser);
        }
    }
}
