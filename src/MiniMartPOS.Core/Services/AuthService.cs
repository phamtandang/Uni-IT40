using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Core.Services;

public interface IAuthService
{
    Task<UserDto> LoginAsync(string username, string password);
    void Logout();
    Task<UserDto> GetCurrentUserAsync();
    Task ChangePasswordAsync(string currentPassword, string newPassword);
    Task<IReadOnlyList<UserDto>> GetUsersAsync();
    Task<UserDto> CreateUserAsync(CreateUserRequest request);
    Task<UserDto> UpdateUserAsync(int id, UpdateUserRequest request);
    Task<UserDto> UpdateUserRaciAsync(int userId, IReadOnlyList<UpdateRaciItem> items);
    Task<UserDto> ResetUserRaciToRoleDefaultsAsync(int userId);
}

public sealed partial class AuthService : IAuthService
{
    public const int MaxFailedLoginAttempts = 5;

    private readonly IDbContextFactory<MiniMartDbContext> _dbFactory;
    private readonly SessionContext _session;

    [GeneratedRegex("^[a-zA-Z0-9_]+$")]
    private static partial Regex UsernameRegex();

    public AuthService(IDbContextFactory<MiniMartDbContext> dbFactory, SessionContext session)
    {
        _dbFactory = dbFactory;
        _session = session;
    }

    public async Task<UserDto> LoginAsync(string username, string password)
    {
        var cleanUser = (username ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(cleanUser))
        {
            throw AppException.BadRequest("Tên đăng nhập không được để trống");
        }
        if (string.IsNullOrEmpty(password))
        {
            throw AppException.BadRequest("Mật khẩu không được để trống");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var user = await db.Users
            .Include(u => u.RaciAssignments)
            .FirstOrDefaultAsync(u => u.Username == cleanUser)
            .ConfigureAwait(false);

        if (user is null)
        {
            throw AppException.Unauthorized("Tên đăng nhập hoặc mật khẩu không đúng");
        }

        if (user.Status != UserStatus.ACTIVE || !user.IsActive)
        {
            throw user.Status switch
            {
                UserStatus.PENDING => AppException.Forbidden("Tài khoản đang ở trạng thái PENDING (chờ Quản lý kích hoạt)"),
                UserStatus.LOCKED => AppException.Forbidden("Tài khoản đã bị khóa (LOCKED), vui lòng liên hệ Quản lý để mở khóa"),
                UserStatus.SUSPENDED => AppException.Forbidden("Tài khoản đang bị tạm đình chỉ (SUSPENDED)"),
                UserStatus.RESIGNED => AppException.Forbidden("Tài khoản đã nghỉ việc (RESIGNED) và bị thu hồi quyền vĩnh viễn"),
                _ => AppException.Forbidden("Tài khoản đã bị khóa, vui lòng liên hệ Quản lý")
            };
        }

        if (!PasswordHasher.VerifyPassword(password, user.PasswordHash))
        {
            user.FailedLoginCount += 1;
            if (user.FailedLoginCount >= MaxFailedLoginAttempts)
            {
                user.Status = UserStatus.LOCKED;
                user.IsActive = false;
                await db.SaveChangesAsync().ConfigureAwait(false);
                throw AppException.Forbidden(
                    $"Tài khoản \"{user.Username}\" đã bị tự động khóa (LOCKED) do nhập sai mật khẩu {MaxFailedLoginAttempts} lần liên tiếp");
            }

            await db.SaveChangesAsync().ConfigureAwait(false);
            var remaining = MaxFailedLoginAttempts - user.FailedLoginCount;
            throw AppException.Unauthorized($"Tên đăng nhập hoặc mật khẩu không đúng (Còn {remaining} lần thử trước khi bị khóa)");
        }

        user.FailedLoginCount = 0;
        user.LastLoginAt = VietnamClock.NowTimestamp;
        EnsureRaciSeededForUser(user);
        await db.SaveChangesAsync().ConfigureAwait(false);

        var dto = ToDto(user);
        _session.SetSession(dto);
        return dto;
    }

    public void Logout()
    {
        _session.Clear();
    }

    public async Task<UserDto> GetCurrentUserAsync()
    {
        var current = _session.RequireAuthenticated();
        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var fresh = await db.Users.AsNoTracking()
            .Include(u => u.RaciAssignments)
            .FirstOrDefaultAsync(u => u.Id == current.Id)
            .ConfigureAwait(false);

        if (fresh is null || fresh.Status != UserStatus.ACTIVE || !fresh.IsActive)
        {
            _session.Clear();
            throw AppException.Unauthorized("Phiên đăng nhập không hợp lệ hoặc tài khoản đã bị khóa");
        }

        var dto = ToDto(fresh);
        _session.SetSession(dto);
        return dto;
    }

    public async Task ChangePasswordAsync(string currentPassword, string newPassword)
    {
        var current = _session.RequireAuthenticated();
        if (string.IsNullOrEmpty(currentPassword))
        {
            throw AppException.BadRequest("Vui lòng nhập mật khẩu hiện tại");
        }
        if (string.IsNullOrEmpty(newPassword) || newPassword.Length < 6)
        {
            throw AppException.BadRequest("Mật khẩu mới phải có ít nhất 6 ký tự");
        }
        if (string.Equals(currentPassword, newPassword, StringComparison.Ordinal))
        {
            throw AppException.BadRequest("Mật khẩu mới không được trùng mật khẩu hiện tại");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var user = await db.Users
            .Include(u => u.RaciAssignments)
            .FirstOrDefaultAsync(u => u.Id == current.Id)
            .ConfigureAwait(false)
            ?? throw AppException.NotFound("Không tìm thấy tài khoản");

        if (!PasswordHasher.VerifyPassword(currentPassword, user.PasswordHash))
        {
            throw AppException.Unauthorized("Mật khẩu hiện tại không đúng");
        }

        user.PasswordHash = PasswordHasher.HashPassword(newPassword);
        user.MustChangePassword = false;
        await db.SaveChangesAsync().ConfigureAwait(false);

        _session.SetSession(ToDto(user));
    }

    public async Task<IReadOnlyList<UserDto>> GetUsersAsync()
    {
        _session.RequireRead(AppFunction.USER_RACI_ADMIN);
        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var users = await db.Users.AsNoTracking()
            .Include(u => u.RaciAssignments)
            .OrderBy(u => u.Id)
            .ToListAsync()
            .ConfigureAwait(false);
        return users.Select(ToDto).ToList();
    }

    public async Task<UserDto> CreateUserAsync(CreateUserRequest request)
    {
        _session.RequireAccountable(AppFunction.USER_RACI_ADMIN);

        var username = (request.Username ?? string.Empty).Trim();
        var fullName = (request.FullName ?? string.Empty).Trim();

        if (username.Length < 3 || !UsernameRegex().IsMatch(username))
        {
            throw AppException.BadRequest("Tên đăng nhập phải có ít nhất 3 ký tự (chỉ gồm chữ, số và dấu gạch dưới)");
        }
        if (string.IsNullOrEmpty(request.Password) || request.Password.Length < 6)
        {
            throw AppException.BadRequest("Mật khẩu phải có ít nhất 6 ký tự");
        }
        if (fullName.Length < 2)
        {
            throw AppException.BadRequest("Họ tên không được để trống");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var exists = await db.Users.AnyAsync(u => u.Username == username).ConfigureAwait(false);
        if (exists)
        {
            throw AppException.Conflict("Tên đăng nhập đã tồn tại");
        }

        var initialStatus = request.InitialStatus is UserStatus.PENDING or UserStatus.ACTIVE
            ? request.InitialStatus
            : throw AppException.BadRequest("Trạng thái khởi tạo chỉ hỗ trợ ACTIVE hoặc PENDING");

        var nowText = VietnamClock.NowTimestamp;
        var user = new User
        {
            Username = username,
            PasswordHash = PasswordHasher.HashPassword(request.Password),
            FullName = fullName,
            Role = request.Role,
            Status = initialStatus,
            IsActive = initialStatus == UserStatus.ACTIVE,
            FailedLoginCount = 0,
            MustChangePassword = request.MustChangePassword,
            CreatedAt = nowText
        };

        var defaults = RaciPolicy.GetDefaultMatrix(request.Role);
        foreach (var (fn, level) in defaults)
        {
            user.RaciAssignments.Add(new UserFunctionRaci
            {
                FunctionCode = fn,
                RaciLevel = level,
                UpdatedAt = nowText
            });
        }

        db.Users.Add(user);
        await db.SaveChangesAsync().ConfigureAwait(false);
        return ToDto(user);
    }

    public async Task<UserDto> UpdateUserAsync(int id, UpdateUserRequest request)
    {
        var actor = _session.RequireAccountable(AppFunction.USER_RACI_ADMIN);
        if (id <= 0)
        {
            throw AppException.BadRequest("ID người dùng không hợp lệ");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        return await db.ExecuteInImmediateTransactionAsync(async () =>
        {
            var user = await db.Users
                .Include(u => u.RaciAssignments)
                .FirstOrDefaultAsync(u => u.Id == id)
                .ConfigureAwait(false);
            if (user is null)
            {
                throw AppException.NotFound("Không tìm thấy nhân viên");
            }

            if (user.Status == UserStatus.RESIGNED)
            {
                throw AppException.Conflict("Tài khoản đã ở trạng thái RESIGNED (nghỉ việc), không thể chỉnh sửa hoặc kích hoạt lại");
            }

            UserStatus? targetStatus = request.Status;
            if (!targetStatus.HasValue && request.IsActive.HasValue)
            {
                targetStatus = request.IsActive.Value ? UserStatus.ACTIVE : UserStatus.LOCKED;
            }

            if (actor.Id == id && targetStatus.HasValue && targetStatus.Value != UserStatus.ACTIVE)
            {
                throw AppException.BadRequest("Không thể tự khóa, tạm đình chỉ hoặc cho nghỉ việc tài khoản đang đăng nhập");
            }

            if (actor.Id == id && request.Role.HasValue && request.Role.Value != user.Role)
            {
                var nextDefaults = RaciPolicy.GetDefaultMatrix(request.Role.Value);
                if (!nextDefaults.TryGetValue(AppFunction.USER_RACI_ADMIN, out var adminLvl) || adminLvl != RaciLevel.A)
                {
                    throw AppException.BadRequest("Không thể tự đổi sang vai trò không có quyền Accountable (A) trên Quản trị Nhân sự & RACI");
                }
            }

            if (request.FullName is not null)
            {
                var trimmed = request.FullName.Trim();
                if (trimmed.Length < 2)
                {
                    throw AppException.BadRequest("Họ tên phải có ít nhất 2 ký tự");
                }
                user.FullName = trimmed;
            }

            var oldRole = user.Role;
            var oldStatus = user.Status;
            var roleChanged = request.Role.HasValue && request.Role.Value != user.Role;
            if (roleChanged)
            {
                user.Role = request.Role!.Value;
                ApplyRoleDefaultRaci(user, user.Role);
            }

            if (targetStatus.HasValue)
            {
                user.Status = targetStatus.Value;
                user.IsActive = targetStatus.Value == UserStatus.ACTIVE;
                if (targetStatus.Value == UserStatus.ACTIVE)
                {
                    user.FailedLoginCount = 0;
                }
            }

            if (roleChanged || (targetStatus.HasValue && targetStatus.Value != oldStatus))
            {
                AuditLogWriter.AddEntry(
                    db,
                    _session,
                    "USER_STATUS_CHANGE",
                    "User",
                    user.Username,
                    $"Cập nhật tài khoản {user.Username}: Vai trò {oldRole} -> {user.Role} · Trạng thái {oldStatus} -> {user.Status}");
            }

            if (request.MustChangePassword.HasValue)
            {
                user.MustChangePassword = request.MustChangePassword.Value;
            }

            if (!string.IsNullOrEmpty(request.Password))
            {
                if (request.Password.Length < 6)
                {
                    throw AppException.BadRequest("Mật khẩu mới phải có ít nhất 6 ký tự");
                }
                user.PasswordHash = PasswordHasher.HashPassword(request.Password);
            }

            await db.SaveChangesAsync().ConfigureAwait(false);

            var dto = ToDto(user);
            if (actor.Id == user.Id)
            {
                _session.SetSession(dto);
            }
            return dto;
        }).ConfigureAwait(false);
    }

    public async Task<UserDto> UpdateUserRaciAsync(int userId, IReadOnlyList<UpdateRaciItem> items)
    {
        var actor = _session.RequireAccountable(AppFunction.USER_RACI_ADMIN);
        if (userId <= 0)
        {
            throw AppException.BadRequest("ID người dùng không hợp lệ");
        }
        if (items is null || items.Count == 0)
        {
            throw AppException.BadRequest("Danh sách quyền RACI không được để trống");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var user = await db.Users
            .Include(u => u.RaciAssignments)
            .FirstOrDefaultAsync(u => u.Id == userId)
            .ConfigureAwait(false)
            ?? throw AppException.NotFound("Không tìm thấy nhân viên");

        if (user.Status == UserStatus.RESIGNED)
        {
            throw AppException.Conflict("Tài khoản đã ở trạng thái RESIGNED (nghỉ việc), không thể cập nhật phân quyền RACI");
        }

        if (actor.Id == user.Id && items.Any(i => i.FunctionCode == AppFunction.USER_RACI_ADMIN && i.Level != RaciLevel.A))
        {
            throw AppException.BadRequest("Không thể tự gỡ quyền Accountable (A) trên chức năng Quản trị Nhân sự & RACI của chính mình");
        }

        EnsureRaciSeededForUser(user);
        var nowText = VietnamClock.NowTimestamp;
        var byFunc = user.RaciAssignments.ToDictionary(x => x.FunctionCode);

        foreach (var item in items)
        {
            if (byFunc.TryGetValue(item.FunctionCode, out var existing))
            {
                existing.RaciLevel = item.Level;
                existing.UpdatedAt = nowText;
            }
            else
            {
                user.RaciAssignments.Add(new UserFunctionRaci
                {
                    UserId = user.Id,
                    FunctionCode = item.FunctionCode,
                    RaciLevel = item.Level,
                    UpdatedAt = nowText
                });
            }
        }

        AuditLogWriter.AddEntry(
            db,
            _session,
            "RACI_UPDATE",
            "User",
            user.Username,
            $"Cập nhật {items.Count} quyền RACI cho tài khoản {user.Username}");

        await db.SaveChangesAsync().ConfigureAwait(false);
        var dto = ToDto(user);
        if (actor.Id == user.Id)
        {
            _session.SetSession(dto);
        }
        return dto;
    }

    public async Task<UserDto> ResetUserRaciToRoleDefaultsAsync(int userId)
    {
        _session.RequireAccountable(AppFunction.USER_RACI_ADMIN);
        if (userId <= 0)
        {
            throw AppException.BadRequest("ID người dùng không hợp lệ");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var user = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId)
            .ConfigureAwait(false)
            ?? throw AppException.NotFound("Không tìm thấy nhân viên");

        var defaults = RaciPolicy.GetDefaultMatrix(user.Role)
            .Select(kv => new UpdateRaciItem(kv.Key, kv.Value))
            .ToList();

        return await UpdateUserRaciAsync(userId, defaults).ConfigureAwait(false);
    }

    private static void ApplyRoleDefaultRaci(User user, UserRole role)
    {
        var defaults = RaciPolicy.GetDefaultMatrix(role);
        var nowText = VietnamClock.NowTimestamp;
        var byFunc = user.RaciAssignments.ToDictionary(x => x.FunctionCode);

        foreach (var (fn, level) in defaults)
        {
            if (byFunc.TryGetValue(fn, out var existing))
            {
                existing.RaciLevel = level;
                existing.UpdatedAt = nowText;
            }
            else
            {
                user.RaciAssignments.Add(new UserFunctionRaci
                {
                    UserId = user.Id,
                    FunctionCode = fn,
                    RaciLevel = level,
                    UpdatedAt = nowText
                });
            }
        }
    }

    private static void EnsureRaciSeededForUser(User user)
    {
        if (user.RaciAssignments.Count >= RaciPolicy.FunctionCatalog.Count)
        {
            return;
        }

        var existingSet = user.RaciAssignments.Select(r => r.FunctionCode).ToHashSet();
        var defaults = RaciPolicy.GetDefaultMatrix(user.Role);
        var nowText = VietnamClock.NowTimestamp;
        foreach (var (fn, level) in defaults)
        {
            if (!existingSet.Contains(fn))
            {
                user.RaciAssignments.Add(new UserFunctionRaci
                {
                    UserId = user.Id,
                    FunctionCode = fn,
                    RaciLevel = level,
                    UpdatedAt = nowText
                });
            }
        }
    }

    private static UserDto ToDto(User u)
    {
        var map = u.RaciAssignments.Count > 0
            ? u.RaciAssignments.ToDictionary(x => x.FunctionCode, x => x.RaciLevel)
            : RaciPolicy.GetDefaultMatrix(u.Role);

        var raciEntries = RaciPolicy.FunctionCatalog
            .Select(meta => new UserRaciEntryDto(
                meta.Code,
                meta.DisplayName,
                map.TryGetValue(meta.Code, out var lvl) ? lvl : RaciLevel.NONE))
            .ToList();

        return new UserDto(
            u.Id,
            u.Username,
            u.FullName,
            u.Role,
            u.Status,
            u.IsActive,
            u.FailedLoginCount,
            u.MustChangePassword,
            u.LastLoginAt,
            u.CreatedAt,
            raciEntries);
    }
}
