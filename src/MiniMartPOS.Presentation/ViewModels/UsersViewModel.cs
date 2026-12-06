using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Presentation.ViewModels;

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
    private readonly IStoreSettingsService _storeSettingsService;
    private readonly IDatabaseBackupService _backupService;
    private readonly SessionContext _session;

    [ObservableProperty]
    private int _selectedTabIndex;

    [ObservableProperty]
    private UserDto? _selectedUser;

    [ObservableProperty]
    private string _editFullName = string.Empty;

    [ObservableProperty]
    private UserRole _editRole = UserRole.CASHIER;

    [ObservableProperty]
    private bool _isResignConfirmVisible;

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

    // --- Store Settings (HKD) ---
    [ObservableProperty]
    private string _storeName = string.Empty;

    [ObservableProperty]
    private string _storeBusinessType = string.Empty;

    [ObservableProperty]
    private string _storeAddress = string.Empty;

    [ObservableProperty]
    private string _storeHotline = string.Empty;

    [ObservableProperty]
    private string _storeBankName = string.Empty;

    [ObservableProperty]
    private string _storeBankCode = string.Empty;

    [ObservableProperty]
    private string _storeBankBin = string.Empty;

    [ObservableProperty]
    private string _storeBankAccount = string.Empty;

    [ObservableProperty]
    private string _storeBankAccountName = string.Empty;

    [ObservableProperty]
    private string _storeMomoPhone = string.Empty;

    [ObservableProperty]
    private string _storeMomoName = string.Empty;

    [ObservableProperty]
    private string? _backupStatusText;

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

    public UsersViewModel(
        IAuthService authService,
        IStoreSettingsService storeSettingsService,
        IDatabaseBackupService backupService,
        SessionContext session)
    {
        _authService = authService;
        _storeSettingsService = storeSettingsService;
        _backupService = backupService;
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

            var settings = await _storeSettingsService.GetAsync();
            StoreName = settings.StoreName;
            StoreBusinessType = settings.BusinessType;
            StoreAddress = settings.Address;
            StoreHotline = settings.Hotline;
            StoreBankName = settings.BankName;
            StoreBankCode = settings.BankCode;
            StoreBankBin = settings.BankBin;
            StoreBankAccount = settings.BankAccount;
            StoreBankAccountName = settings.BankAccountName;
            StoreMomoPhone = settings.MomoPhone;
            StoreMomoName = settings.MomoName;
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi tải dữ liệu quản trị");
        }
    }

    partial void OnSelectedUserChanged(UserDto? value)
    {
        IsResignConfirmVisible = false;
        SelectedUserRaciRows.Clear();
        if (value is null) return;
        EditFullName = value.FullName;
        EditRole = value.Role;
        foreach (var entry in value.RaciAssignments)
        {
            SelectedUserRaciRows.Add(new EditableRaciRow(entry.FunctionCode, entry.FunctionName, entry.Level));
        }
    }

    [RelayCommand]
    private async Task SaveUserInfoAsync()
    {
        if (SelectedUser is null) return;
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var updated = await _authService.UpdateUserAsync(
                SelectedUser.Id,
                new UpdateUserRequest(FullName: EditFullName, Role: EditRole));
            StatusMessage = $"Đã cập nhật thông tin nhân viên \"{updated.Username}\" ({updated.FullName} · {updated.Role})";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi cập nhật nhân viên");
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
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi tạo tài khoản");
        }
    }

    [RelayCommand]
    private Task ActivateUserAsync(UserDto? user) => ChangeStatusAsync(user, UserStatus.ACTIVE, "kích hoạt / mở khóa");

    [RelayCommand]
    private Task LockUserAsync(UserDto? user) => ChangeStatusAsync(user, UserStatus.LOCKED, "khóa");

    [RelayCommand]
    private Task SuspendUserAsync(UserDto? user) => ChangeStatusAsync(user, UserStatus.SUSPENDED, "tạm đình chỉ");

    [RelayCommand]
    private void RequestResignUser()
    {
        if (SelectedUser is null || !CanManageUsers) return;
        ErrorMessage = null;
        StatusMessage = null;
        IsResignConfirmVisible = true;
    }

    [RelayCommand]
    private void DismissResignConfirm()
    {
        IsResignConfirmVisible = false;
    }

    [RelayCommand]
    private async Task ResignUserAsync(UserDto? user)
    {
        IsResignConfirmVisible = false;
        await ChangeStatusAsync(user, UserStatus.RESIGNED, "chuyển trạng thái nghỉ việc");
    }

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
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi chuyển trạng thái tài khoản");
        }
    }

    [RelayCommand]
    public async Task ResetPasswordAsync()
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
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi đặt lại mật khẩu");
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
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi lưu ma trận RACI");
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
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi khôi phục RACI mặc định");
        }
    }

    [RelayCommand]
    private async Task SaveStoreSettingsAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var updated = await _storeSettingsService.UpdateAsync(new UpdateStoreSettingsRequest(
                StoreName,
                StoreBusinessType,
                StoreAddress,
                StoreHotline,
                StoreBankName,
                StoreBankCode,
                StoreBankBin,
                StoreBankAccount,
                StoreBankAccountName,
                StoreMomoPhone,
                StoreMomoName));
            StatusMessage = $"Đã lưu cấu hình cửa hàng \"{updated.StoreName}\" ({updated.Hotline} · {updated.UpdatedAt})";
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi lưu cấu hình cửa hàng");
        }
    }

    [RelayCommand]
    private async Task BackupDatabaseAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var backupDir = Path.Combine(AppContext.BaseDirectory, "backups");
            var fileName = $"minimart_backup_{VietnamClock.Now:yyyyMMdd_HHmmss}.db";
            var targetPath = Path.Combine(backupDir, fileName);

            var res = await _backupService.CreateBackupAsync(targetPath);
            var sizeKb = Math.Round(res.SizeBytes / 1024.0, 1);
            var integrity = res.IntegrityOk ? "PRAGMA integrity_check = OK" : "FAILED";
            BackupStatusText = $"Sao lưu thành công lúc {res.CreatedAt} · {sizeKb:N1} KB · {integrity}\nTệp: {res.FilePath}";
            StatusMessage = $"Đã sao lưu CSDL SQLite (WAL VACUUM INTO): {res.FilePath} ({sizeKb:N1} KB, {integrity})";
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi sao lưu CSDL");
        }
    }
}
