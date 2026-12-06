using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Desktop.ViewModels;

public sealed partial class LoginViewModel : ObservableObject
{
    private readonly IAuthService _authService;

    [ObservableProperty]
    private string _username = string.Empty;

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private bool _isBusy;

    public event Action<UserDto>? LoginSucceeded;

    public LoginViewModel(IAuthService authService)
    {
        _authService = authService;
    }

    [RelayCommand]
    private void FillDemo(string roleKey)
    {
        ErrorMessage = null;
        switch (roleKey)
        {
            case "ADMIN":
                Username = "admin";
                Password = "admin123";
                break;
            case "CASHIER":
                Username = "thungan1";
                Password = "123456";
                break;
            case "WAREHOUSE":
                Username = "thukho1";
                Password = "123456";
                break;
        }
    }

    [RelayCommand]
    public async Task LoginAsync()
    {
        ErrorMessage = null;
        IsBusy = true;
        try
        {
            var user = await _authService.LoginAsync(Username, Password);
            LoginSucceeded?.Invoke(user);
        }
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Lỗi đăng nhập: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
