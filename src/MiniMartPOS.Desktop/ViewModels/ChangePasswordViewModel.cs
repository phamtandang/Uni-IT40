using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Desktop.ViewModels;

public sealed partial class ChangePasswordViewModel : ObservableObject
{
    private readonly IAuthService _authService;

    [ObservableProperty]
    private string _currentPassword = string.Empty;

    [ObservableProperty]
    private string _newPassword = string.Empty;

    [ObservableProperty]
    private string _confirmPassword = string.Empty;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isForced;

    public string HeaderText => IsForced
        ? "Bắt buộc đổi mật khẩu lần đầu / sau khi đặt lại"
        : "Đổi mật khẩu tài khoản";

    public string SubtitleText => IsForced
        ? "Tài khoản của bạn đang bật cờ MustChangePassword. Vui lòng thiết lập mật khẩu mới để tiếp tục."
        : "Nhập mật khẩu hiện tại và mật khẩu mới (tối thiểu 6 ký tự).";

    public string CancelButtonText => IsForced ? "Hủy & Đăng xuất" : "Đóng";

    public bool PasswordChanged { get; private set; }

    public event Action? Succeeded;

    public ChangePasswordViewModel(IAuthService authService)
    {
        _authService = authService;
    }

    partial void OnIsForcedChanged(bool value)
    {
        OnPropertyChanged(nameof(HeaderText));
        OnPropertyChanged(nameof(SubtitleText));
        OnPropertyChanged(nameof(CancelButtonText));
    }

    [RelayCommand]
    private async Task SubmitAsync()
    {
        ErrorMessage = null;
        if (string.IsNullOrEmpty(CurrentPassword))
        {
            ErrorMessage = "Vui lòng nhập mật khẩu hiện tại";
            return;
        }
        if (string.IsNullOrEmpty(NewPassword) || NewPassword.Length < 6)
        {
            ErrorMessage = "Mật khẩu mới phải có ít nhất 6 ký tự";
            return;
        }
        if (NewPassword != ConfirmPassword)
        {
            ErrorMessage = "Xác nhận mật khẩu mới không khớp";
            return;
        }
        if (NewPassword == CurrentPassword)
        {
            ErrorMessage = "Mật khẩu mới không được trùng mật khẩu hiện tại";
            return;
        }

        IsBusy = true;
        try
        {
            await _authService.ChangePasswordAsync(CurrentPassword, NewPassword);
            PasswordChanged = true;
            Succeeded?.Invoke();
        }
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Lỗi đổi mật khẩu: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
