using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;
using Xunit;

namespace MiniMartPOS.Tests;

public sealed class AuthTests
{
    [Fact]
    public async Task TC01_Login_ValidAdmin_ReturnsUserAndSetsSession()
    {
        await using var ctx = new TestContext();

        var user = await ctx.Auth.LoginAsync("admin", "admin123");

        Assert.Equal("admin", user.Username);
        Assert.Equal(UserRole.ADMIN, user.Role);
        Assert.Equal(UserStatus.ACTIVE, user.Status);
        Assert.True(ctx.Session.IsAuthenticated);
        Assert.Equal(10, user.RaciAssignments.Count);

        var me = await ctx.Auth.GetCurrentUserAsync();
        Assert.Equal(user.Id, me.Id);
    }

    [Fact]
    public async Task TC02_Login_InvalidPassword_ThrowsUnauthorized()
    {
        await using var ctx = new TestContext();

        var ex = await Assert.ThrowsAsync<AppException>(() => ctx.Auth.LoginAsync("admin", "wrongpass"));
        Assert.Equal(401, ex.StatusCode);
    }

    [Fact]
    public async Task TC03_GetCurrentUser_WhenNotLoggedIn_ThrowsUnauthorized()
    {
        await using var ctx = new TestContext();

        var ex = await Assert.ThrowsAsync<AppException>(() => ctx.Auth.GetCurrentUserAsync());
        Assert.Equal(401, ex.StatusCode);
    }

    [Fact]
    public async Task TC04_Rbac_EnforcesRolePermissionsAcrossCashierAndWarehouse()
    {
        await using var ctx = new TestContext();

        await ctx.Auth.LoginAsync("thungan1", "123456");
        var exUsers = await Assert.ThrowsAsync<AppException>(() => ctx.Auth.GetUsersAsync());
        Assert.Equal(403, exUsers.StatusCode);

        var exProd = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Products.CreateAsync(new CreateProductRequest(1, "TEST1", null, "Test", "Cái", 1000, 2000)));
        Assert.Equal(403, exProd.StatusCode);

        await ctx.Auth.LoginAsync("thukho1", "123456");
        var exOrder = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Orders.CreateOrderAsync(new CreateOrderRequest(null, 0, PaymentMethod.CASH, 5000, "", [new(1, 1)])));
        Assert.Equal(403, exOrder.StatusCode);
    }

    [Fact]
    public async Task TC05_Admin_CreateAndLockUser_BlocksLockedLoginAndPreventsSelfLock()
    {
        await using var ctx = new TestContext();

        var admin = await ctx.Auth.LoginAsync("admin", "admin123");
        var created = await ctx.Auth.CreateUserAsync(
            new CreateUserRequest("thungan3", "secret123", "Nhân viên Mới", UserRole.CASHIER));
        Assert.Equal(UserRole.CASHIER, created.Role);
        Assert.Equal(UserStatus.ACTIVE, created.Status);

        var selfLock = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Auth.UpdateUserAsync(admin.Id, new UpdateUserRequest(Status: UserStatus.LOCKED)));
        Assert.Equal(400, selfLock.StatusCode);

        var locked = await ctx.Auth.UpdateUserAsync(created.Id, new UpdateUserRequest(Status: UserStatus.LOCKED));
        Assert.False(locked.IsActive);
        Assert.Equal(UserStatus.LOCKED, locked.Status);

        ctx.Auth.Logout();
        var ex = await Assert.ThrowsAsync<AppException>(() => ctx.Auth.LoginAsync("thungan3", "secret123"));
        Assert.Equal(403, ex.StatusCode);
    }

    [Fact]
    public async Task TC24_Login_FiveWrongPasswords_AutoLocksAccount()
    {
        await using var ctx = new TestContext();

        for (int attempt = 1; attempt < AuthService.MaxFailedLoginAttempts; attempt++)
        {
            var err = await Assert.ThrowsAsync<AppException>(() => ctx.Auth.LoginAsync("thungan1", "sai-mk"));
            Assert.Equal(401, err.StatusCode);
        }

        // 5th wrong attempt triggers automatic LOCKED transition -> 403
        var lockEx = await Assert.ThrowsAsync<AppException>(() => ctx.Auth.LoginAsync("thungan1", "sai-mk"));
        Assert.Equal(403, lockEx.StatusCode);

        // Even with the right password afterwards, account stays LOCKED until ADMIN unlocks
        var stillLocked = await Assert.ThrowsAsync<AppException>(() => ctx.Auth.LoginAsync("thungan1", "123456"));
        Assert.Equal(403, stillLocked.StatusCode);

        // ADMIN activates -> FailedLoginCount resets to 0 and login succeeds
        await ctx.Auth.LoginAsync("admin", "admin123");
        var users = await ctx.Auth.GetUsersAsync();
        var thungan = users.First(u => u.Username == "thungan1");
        Assert.Equal(UserStatus.LOCKED, thungan.Status);
        Assert.Equal(5, thungan.FailedLoginCount);

        var unlocked = await ctx.Auth.UpdateUserAsync(thungan.Id, new UpdateUserRequest(Status: UserStatus.ACTIVE));
        Assert.Equal(UserStatus.ACTIVE, unlocked.Status);
        Assert.Equal(0, unlocked.FailedLoginCount);
    }

    [Fact]
    public async Task TC25_UserLifecycle_PendingSuspendedResignedTransitions()
    {
        await using var ctx = new TestContext();

        // Seeded PENDING user cannot login
        var pendingEx = await Assert.ThrowsAsync<AppException>(() => ctx.Auth.LoginAsync("thukho2", "123456"));
        Assert.Equal(403, pendingEx.StatusCode);

        await ctx.Auth.LoginAsync("admin", "admin123");
        var users = await ctx.Auth.GetUsersAsync();
        var thukho2 = users.First(u => u.Username == "thukho2");

        // PENDING -> ACTIVE
        var activated = await ctx.Auth.UpdateUserAsync(thukho2.Id, new UpdateUserRequest(Status: UserStatus.ACTIVE));
        Assert.Equal(UserStatus.ACTIVE, activated.Status);

        // ACTIVE -> SUSPENDED blocks login
        var suspended = await ctx.Auth.UpdateUserAsync(thukho2.Id, new UpdateUserRequest(Status: UserStatus.SUSPENDED));
        Assert.Equal(UserStatus.SUSPENDED, suspended.Status);
        ctx.Auth.Logout();
        var suspEx = await Assert.ThrowsAsync<AppException>(() => ctx.Auth.LoginAsync("thukho2", "123456"));
        Assert.Equal(403, suspEx.StatusCode);

        // SUSPENDED -> RESIGNED (terminal state, cannot be reactivated)
        await ctx.Auth.LoginAsync("admin", "admin123");
        var resigned = await ctx.Auth.UpdateUserAsync(thukho2.Id, new UpdateUserRequest(Status: UserStatus.RESIGNED));
        Assert.Equal(UserStatus.RESIGNED, resigned.Status);

        var reactivateEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Auth.UpdateUserAsync(thukho2.Id, new UpdateUserRequest(Status: UserStatus.ACTIVE)));
        Assert.Equal(409, reactivateEx.StatusCode);
    }

    [Fact]
    public async Task TC26_ChangePassword_UpdatesHashAndClearsMustChangeFlag()
    {
        await using var ctx = new TestContext();

        await ctx.Auth.LoginAsync("admin", "admin123");
        var created = await ctx.Auth.CreateUserAsync(
            new CreateUserRequest("nhanvien_moi", "123456", "Nhân viên Đổi MK", UserRole.CASHIER, UserStatus.ACTIVE, MustChangePassword: true));
        Assert.True(created.MustChangePassword);

        await ctx.Auth.LoginAsync("nhanvien_moi", "123456");
        await ctx.Auth.ChangePasswordAsync("123456", "newpass99");
        var me = await ctx.Auth.GetCurrentUserAsync();
        Assert.False(me.MustChangePassword);

        ctx.Auth.Logout();
        var oldEx = await Assert.ThrowsAsync<AppException>(() => ctx.Auth.LoginAsync("nhanvien_moi", "123456"));
        Assert.Equal(401, oldEx.StatusCode);

        var ok = await ctx.Auth.LoginAsync("nhanvien_moi", "newpass99");
        Assert.Equal("nhanvien_moi", ok.Username);
    }

    [Fact]
    public async Task TC27_RaciMatrix_AdminAssignsCustomRaciAndEnforcesAccess()
    {
        await using var ctx = new TestContext();

        var admin = await ctx.Auth.LoginAsync("admin", "admin123");
        var users = await ctx.Auth.GetUsersAsync();
        var cashier = users.First(u => u.Username == "thungan1");

        // Admin cannot remove own A on USER_RACI_ADMIN
        var selfRaciEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Auth.UpdateUserRaciAsync(admin.Id, [new UpdateRaciItem(AppFunction.USER_RACI_ADMIN, RaciLevel.R)]));
        Assert.Equal(400, selfRaciEx.StatusCode);

        // Grant CASHIER 'R' on PRODUCT_CATALOG and revoke POS_SALES to NONE
        var updated = await ctx.Auth.UpdateUserRaciAsync(cashier.Id,
        [
            new UpdateRaciItem(AppFunction.PRODUCT_CATALOG, RaciLevel.R),
            new UpdateRaciItem(AppFunction.POS_SALES, RaciLevel.NONE)
        ]);
        Assert.Equal(RaciLevel.R, updated.RaciAssignments.First(x => x.FunctionCode == AppFunction.PRODUCT_CATALOG).Level);
        Assert.Equal(RaciLevel.NONE, updated.RaciAssignments.First(x => x.FunctionCode == AppFunction.POS_SALES).Level);

        // Login as cashier and verify new RACI permissions are enforced dynamically
        await ctx.Auth.LoginAsync("thungan1", "123456");
        var newProd = await ctx.Products.CreateAsync(
            new CreateProductRequest(1, "RACI01", null, "Nước cam ép", "Chai", 10000, 15000));
        Assert.Equal("RACI01", newProd.Sku);

        var posDenied = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Orders.CreateOrderAsync(new CreateOrderRequest(null, 0, PaymentMethod.CASH, 15000, "", [new(newProd.Id, 1)])));
        Assert.Equal(403, posDenied.StatusCode);

        // Admin resets cashier back to default CASHIER RACI
        await ctx.Auth.LoginAsync("admin", "admin123");
        var reset = await ctx.Auth.ResetUserRaciToRoleDefaultsAsync(cashier.Id);
        Assert.Equal(RaciLevel.I, reset.RaciAssignments.First(x => x.FunctionCode == AppFunction.PRODUCT_CATALOG).Level);
        Assert.Equal(RaciLevel.R, reset.RaciAssignments.First(x => x.FunctionCode == AppFunction.POS_SALES).Level);
    }

    [Fact]
    public async Task TC28_UpdateUser_RoleChangeResetsRaciAndResignedIsImmutable()
    {
        await using var ctx = new TestContext();

        await ctx.Auth.LoginAsync("admin", "admin123");
        var secondAdmin = await ctx.Auth.CreateUserAsync(
            new CreateUserRequest("admin2", "secret123", "Phó quản lý", UserRole.ADMIN));
        Assert.Equal(RaciLevel.A, secondAdmin.RaciAssignments.First(x => x.FunctionCode == AppFunction.USER_RACI_ADMIN).Level);

        // Demoting ADMIN -> CASHIER must automatically reset RACI matrix to CASHIER defaults
        var demoted = await ctx.Auth.UpdateUserAsync(secondAdmin.Id, new UpdateUserRequest(Role: UserRole.CASHIER));
        Assert.Equal(UserRole.CASHIER, demoted.Role);
        Assert.Equal(RaciLevel.NONE, demoted.RaciAssignments.First(x => x.FunctionCode == AppFunction.USER_RACI_ADMIN).Level);
        Assert.Equal(RaciLevel.I, demoted.RaciAssignments.First(x => x.FunctionCode == AppFunction.ORDER_CANCEL).Level);
        Assert.Equal(RaciLevel.R, demoted.RaciAssignments.First(x => x.FunctionCode == AppFunction.POS_SALES).Level);

        // Resign the user -> modifying metadata or RACI must both be blocked with 409
        var resigned = await ctx.Auth.UpdateUserAsync(secondAdmin.Id, new UpdateUserRequest(Status: UserStatus.RESIGNED));
        Assert.Equal(UserStatus.RESIGNED, resigned.Status);

        var metaEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Auth.UpdateUserAsync(secondAdmin.Id, new UpdateUserRequest(FullName: "Tên mới")));
        Assert.Equal(409, metaEx.StatusCode);

        var raciEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Auth.UpdateUserRaciAsync(secondAdmin.Id, [new UpdateRaciItem(AppFunction.POS_SALES, RaciLevel.R)]));
        Assert.Equal(409, raciEx.StatusCode);
    }

    [Fact]
    public async Task TC29_ResetUserRaci_ChecksAuthorizationBeforeDatabaseLookup()
    {
        await using var ctx = new TestContext();

        // Unauthenticated call with non-existent ID must return 401 (not 404 user enumeration)
        var unauthEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Auth.ResetUserRaciToRoleDefaultsAsync(999999));
        Assert.Equal(401, unauthEx.StatusCode);

        // Non-Admin call with non-existent ID must return 403 (not 404 user enumeration)
        await ctx.Auth.LoginAsync("thungan1", "123456");
        var forbidEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Auth.ResetUserRaciToRoleDefaultsAsync(999999));
        Assert.Equal(403, forbidEx.StatusCode);
    }

    [Fact]
    public async Task TC47_Auth_ResignedLoginReturns403_AndValidLoginResetsFailedCount()
    {
        await using var ctx = new TestContext();

        // 2 wrong attempts -> FailedLoginCount = 2, then valid login resets to 0
        for (int i = 0; i < 2; i++)
        {
            var err = await Assert.ThrowsAsync<AppException>(() => ctx.Auth.LoginAsync("thungan1", "wrong"));
            Assert.Equal(401, err.StatusCode);
        }

        var loggedIn = await ctx.Auth.LoginAsync("thungan1", "123456");
        Assert.Equal(0, loggedIn.FailedLoginCount);

        // Admin marks thungan1 as RESIGNED -> subsequent login must throw 403
        await ctx.Auth.LoginAsync("admin", "admin123");
        await ctx.Auth.UpdateUserAsync(loggedIn.Id, new UpdateUserRequest(Status: UserStatus.RESIGNED));
        ctx.Auth.Logout();

        var resignedLoginEx = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Auth.LoginAsync("thungan1", "123456"));
        Assert.Equal(403, resignedLoginEx.StatusCode);
    }

    [Fact]
    public async Task TC48_Auth_ChangePasswordEdgeCases_AndPasswordHasherMalformedHashes()
    {
        await using var ctx = new TestContext();
        await ctx.Auth.LoginAsync("thungan1", "123456");

        // Wrong current password -> 401
        var wrongOld = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Auth.ChangePasswordAsync("sai_mk", "newpass123"));
        Assert.Equal(401, wrongOld.StatusCode);

        // Short new password -> 400
        var shortNew = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Auth.ChangePasswordAsync("123456", "123"));
        Assert.Equal(400, shortNew.StatusCode);

        // Same password as current -> 400
        var samePw = await Assert.ThrowsAsync<AppException>(() =>
            ctx.Auth.ChangePasswordAsync("123456", "123456"));
        Assert.Equal(400, samePw.StatusCode);

        // PasswordHasher safely returns false on empty/malformed hashes
        Assert.False(PasswordHasher.VerifyPassword("123456", ""));
        Assert.False(PasswordHasher.VerifyPassword("123456", "not-a-valid-hash"));
        Assert.False(PasswordHasher.VerifyPassword("123456", "pbkdf2$100000$badbase64$badbase64"));
    }
}
