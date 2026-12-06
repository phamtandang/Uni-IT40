using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Desktop.ViewModels;

public sealed partial class EditableRaciRow : ObservableObject
{
    public AppFunction FunctionCode { get; }
    public string FunctionName { get; }

    [ObservableProperty]
    private RaciLevel _level;

    public IReadOnlyList<RaciLevel> Levels { get; } = Enum.GetValues<RaciLevel>();

    public EditableRaciRow(AppFunction functionCode, string functionName, RaciLevel level)
    {
        FunctionCode = functionCode;
        FunctionName = functionName;
        _level = level;
    }
}

public sealed partial class UsersViewModel : ObservableObject
{
    private readonly IAuthService _authService;
    private readonly SessionContext _session;

    [ObservableProperty]
    private UserDto? _selectedUser;

    [ObservableProperty]
    private string _newUsername = string.Empty;

    [ObservableProperty]
    private string _newPassword = string.Empty;

    [ObservableProperty]
    private string _newFullName = string.Empty;

    [ObservableProperty]
    private UserRole _newRole = UserRole.CASHIER;

    [ObservableProperty]
    private UserStatus _newInitialStatus = UserStatus.ACTIVE;

    [ObservableProperty]
    private string _resetPasswordText = string.Empty;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _statusMessage;

    public ObservableCollection<UserDto> Users { get; } = [];
    public ObservableCollection<EditableRaciRow> SelectedUserRaciRows { get; } = [];

    public IReadOnlyList<UserRole> Roles { get; } = Enum.GetValues<UserRole>();
    public IReadOnlyList<UserStatus> InitialStatuses { get; } = [UserStatus.ACTIVE, UserStatus.PENDING];
    public IReadOnlyList<RaciLevel> RaciLevels { get; } = Enum.GetValues<RaciLevel>();

    public bool CanManageUsers => _session.HasAccountableAccess(AppFunction.USER_RACI_ADMIN);

    public UsersViewModel(IAuthService authService, SessionContext session)
    {
        _authService = authService;
        _session = session;
    }

    public async Task LoadAsync()
    {
        ErrorMessage = null;
        try
        {
            var prevId = SelectedUser?.Id;
            var list = await _authService.GetUsersAsync();
            Users.Clear();
            foreach (var u in list) Users.Add(u);
            SelectedUser = Users.FirstOrDefault(u => u.Id == prevId) ?? Users.FirstOrDefault();
        }
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    partial void OnSelectedUserChanged(UserDto? value)
    {
        SelectedUserRaciRows.Clear();
        if (value is null) return;
        foreach (var entry in value.RaciAssignments)
        {
            SelectedUserRaciRows.Add(new EditableRaciRow(entry.FunctionCode, entry.FunctionName, entry.Level));
        }
    }

    [RelayCommand]
    private async Task CreateUserAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var created = await _authService.CreateUserAsync(
                new CreateUserRequest(NewUsername, NewPassword, NewFullName, NewRole, NewInitialStatus));

            NewUsername = string.Empty;
            NewPassword = string.Empty;
            NewFullName = string.Empty;
            NewRole = UserRole.CASHIER;
            NewInitialStatus = UserStatus.ACTIVE;

            StatusMessage = $"Đã tạo tài khoản \"{created.Username}\" ({created.Role} · {created.Status})";
            await LoadAsync();
            SelectedUser = Users.FirstOrDefault(u => u.Id == created.Id);
        }
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    private Task ActivateUserAsync(UserDto? user) => ChangeStatusAsync(user, UserStatus.ACTIVE, "kích hoạt / mở khóa");

    [RelayCommand]
    private Task LockUserAsync(UserDto? user) => ChangeStatusAsync(user, UserStatus.LOCKED, "khóa");

    [RelayCommand]
    private Task SuspendUserAsync(UserDto? user) => ChangeStatusAsync(user, UserStatus.SUSPENDED, "tạm đình chỉ");

    [RelayCommand]
    private Task ResignUserAsync(UserDto? user) => ChangeStatusAsync(user, UserStatus.RESIGNED, "chuyển trạng thái nghỉ việc");

    private async Task ChangeStatusAsync(UserDto? user, UserStatus targetStatus, string actionLabel)
    {
        var target = user ?? SelectedUser;
        if (target is null) return;
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var updated = await _authService.UpdateUserAsync(target.Id, new UpdateUserRequest(Status: targetStatus));
            StatusMessage = $"Đã {actionLabel} tài khoản \"{updated.Username}\" -> {updated.Status}";
            await LoadAsync();
        }
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    private async Task ResetPasswordAsync()
    {
        if (SelectedUser is null) return;
        ErrorMessage = null;
        StatusMessage = null;

        var newPwd = ResetPasswordText?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(newPwd) || newPwd.Length < 6)
        {
            ErrorMessage = "Vui lòng nhập mật khẩu mới (tối thiểu 6 ký tự)";
            return;
        }

        try
        {
            var updated = await _authService.UpdateUserAsync(
                SelectedUser.Id,
                new UpdateUserRequest(Password: newPwd, MustChangePassword: true));
            ResetPasswordText = string.Empty;
            StatusMessage = $"Đã đặt lại mật khẩu cho \"{updated.Username}\" (yêu cầu đổi mật khẩu lần tới)";
            await LoadAsync();
        }
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    private async Task SaveRaciAsync()
    {
        if (SelectedUser is null) return;
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var payload = SelectedUserRaciRows
                .Select(r => new UpdateRaciItem(r.FunctionCode, r.Level))
                .ToList();
            var updated = await _authService.UpdateUserRaciAsync(SelectedUser.Id, payload);
            StatusMessage = $"Đã cập nhật ma trận RACI cho \"{updated.FullName}\"";
            await LoadAsync();
        }
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    private async Task ApplyRoleDefaultsAsync()
    {
        if (SelectedUser is null) return;
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var updated = await _authService.ResetUserRaciToRoleDefaultsAsync(SelectedUser.Id);
            StatusMessage = $"Đã khôi phục ma trận RACI mặc định theo vai trò {updated.Role} cho \"{updated.Username}\"";
            await LoadAsync();
        }
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
    }
}
