using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;

namespace MiniMartPOS.Core.Security;

public sealed class SessionContext
{
    private Dictionary<AppFunction, RaciLevel> _raciPermissions = new();

    public UserDto? CurrentUser { get; private set; }

    public IReadOnlyDictionary<AppFunction, RaciLevel> RaciPermissions => _raciPermissions;

    public bool IsAuthenticated => CurrentUser is not null;

    public void SetSession(UserDto user, IDictionary<AppFunction, RaciLevel>? permissions = null)
    {
        CurrentUser = user;
        if (permissions is not null && permissions.Count > 0)
        {
            _raciPermissions = new Dictionary<AppFunction, RaciLevel>(permissions);
        }
        else if (user.RaciAssignments.Count > 0)
        {
            _raciPermissions = user.RaciAssignments.ToDictionary(x => x.FunctionCode, x => x.Level);
        }
        else
        {
            _raciPermissions = RaciPolicy.GetDefaultMatrix(user.Role);
        }
    }

    public void SetUser(UserDto user) => SetSession(user);

    public void Clear()
    {
        CurrentUser = null;
        _raciPermissions = new();
    }

    public UserDto RequireAuthenticated()
    {
        var user = CurrentUser ?? throw AppException.Unauthorized("Vui lòng đăng nhập để tiếp tục");
        if (user.Status != UserStatus.ACTIVE || !user.IsActive)
        {
            throw AppException.Forbidden("Phiên đăng nhập không hợp lệ hoặc tài khoản không ở trạng thái ACTIVE");
        }
        return user;
    }

    public UserDto RequireRole(params UserRole[] allowedRoles)
    {
        var user = RequireAuthenticated();
        if (!allowedRoles.Contains(user.Role))
        {
            throw AppException.Forbidden("Bạn không có quyền thực hiện chức năng này");
        }
        return user;
    }

    public RaciLevel GetRaci(AppFunction function) =>
        _raciPermissions.TryGetValue(function, out var level) ? level : RaciLevel.NONE;

    public bool HasReadAccess(AppFunction function) => IsAuthenticated && GetRaci(function) != RaciLevel.NONE;

    public bool HasExecuteAccess(AppFunction function) => IsAuthenticated && GetRaci(function) is RaciLevel.R or RaciLevel.A;

    public bool HasAccountableAccess(AppFunction function) => IsAuthenticated && GetRaci(function) == RaciLevel.A;

    public UserDto RequireRead(AppFunction function)
    {
        var user = RequireAuthenticated();
        if (!HasReadAccess(function))
        {
            throw AppException.Forbidden($"Tài khoản chưa được cấp quyền xem/tra cứu chức năng {RaciPolicy.GetDisplayName(function)} (RACI != NONE)");
        }
        return user;
    }

    public UserDto RequireExecute(AppFunction function)
    {
        var user = RequireAuthenticated();
        if (!HasExecuteAccess(function))
        {
            throw AppException.Forbidden($"Chức năng \"{RaciPolicy.GetDisplayName(function)}\" yêu cầu quyền thực thi R hoặc A trong ma trận RACI");
        }
        return user;
    }

    public UserDto RequireAccountable(AppFunction function)
    {
        var user = RequireAuthenticated();
        if (!HasAccountableAccess(function))
        {
            throw AppException.Forbidden($"Chức năng \"{RaciPolicy.GetDisplayName(function)}\" yêu cầu quyền chịu trách nhiệm cao nhất (A) trong ma trận RACI");
        }
        return user;
    }
}
