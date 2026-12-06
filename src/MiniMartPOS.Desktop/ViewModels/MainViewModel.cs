using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Desktop.ViewModels;

public enum NavSection
{
    Pos,
    Orders,
    Products,
    Customers,
    Inventory,
    Dashboard,
    Users
}

public sealed partial class MainViewModel : ObservableObject
{
    private readonly IServiceProvider _services;
    private readonly IAuthService _authService;
    private readonly SessionContext _session;

    [ObservableProperty]
    private UserDto? _currentUser;

    [ObservableProperty]
    private NavSection _activeSection;

    [ObservableProperty]
    private ObservableObject? _currentViewModel;

    [ObservableProperty]
    private string _pageTitle = "Bán hàng POS";

    public bool CanAccessPos => _session.HasExecuteAccess(AppFunction.POS_SALES);
    public bool CanAccessOrders => _session.HasReadAccess(AppFunction.ORDER_HISTORY);
    public bool CanAccessProducts => _session.HasReadAccess(AppFunction.PRODUCT_CATALOG);
    public bool CanAccessCustomers => _session.HasReadAccess(AppFunction.CUSTOMER_LOYALTY);
    public bool CanAccessInventory =>
        _session.HasReadAccess(AppFunction.STOCK_RECEIPT) ||
        _session.HasReadAccess(AppFunction.STOCK_CHECK) ||
        _session.HasReadAccess(AppFunction.STOCK_ISSUE);
    public bool CanAccessDashboard => _session.HasReadAccess(AppFunction.REPORTS_ANALYTICS);
    public bool CanAccessUsers => _session.HasReadAccess(AppFunction.USER_RACI_ADMIN);

    public bool IsDashboardActive => ActiveSection == NavSection.Dashboard;
    public bool IsPosActive => ActiveSection == NavSection.Pos;
    public bool IsOrdersActive => ActiveSection == NavSection.Orders;
    public bool IsProductsActive => ActiveSection == NavSection.Products;
    public bool IsCustomersActive => ActiveSection == NavSection.Customers;
    public bool IsInventoryActive => ActiveSection == NavSection.Inventory;
    public bool IsUsersActive => ActiveSection == NavSection.Users;

    public event Action? LogoutRequested;
    public event Action? ChangePasswordRequested;

    public MainViewModel(IServiceProvider services, IAuthService authService, SessionContext session)
    {
        _services = services;
        _authService = authService;
        _session = session;
    }

    partial void OnActiveSectionChanged(NavSection value)
    {
        OnPropertyChanged(nameof(IsDashboardActive));
        OnPropertyChanged(nameof(IsPosActive));
        OnPropertyChanged(nameof(IsOrdersActive));
        OnPropertyChanged(nameof(IsProductsActive));
        OnPropertyChanged(nameof(IsCustomersActive));
        OnPropertyChanged(nameof(IsInventoryActive));
        OnPropertyChanged(nameof(IsUsersActive));
    }

    public async Task InitializeAsync()
    {
        CurrentUser = _session.CurrentUser;
        OnPropertyChanged(nameof(CanAccessPos));
        OnPropertyChanged(nameof(CanAccessOrders));
        OnPropertyChanged(nameof(CanAccessProducts));
        OnPropertyChanged(nameof(CanAccessCustomers));
        OnPropertyChanged(nameof(CanAccessInventory));
        OnPropertyChanged(nameof(CanAccessDashboard));
        OnPropertyChanged(nameof(CanAccessUsers));

        var initial = ResolveInitialSection();
        if (initial.HasValue)
        {
            await NavigateAsync(initial.Value);
        }
    }

    private NavSection? ResolveInitialSection()
    {
        if (CanAccessPos && CurrentUser?.Role == UserRole.CASHIER) return NavSection.Pos;
        if (CanAccessInventory && CurrentUser?.Role == UserRole.WAREHOUSE) return NavSection.Inventory;
        if (CanAccessDashboard) return NavSection.Dashboard;
        if (CanAccessPos) return NavSection.Pos;
        if (CanAccessOrders) return NavSection.Orders;
        if (CanAccessProducts) return NavSection.Products;
        if (CanAccessCustomers) return NavSection.Customers;
        if (CanAccessInventory) return NavSection.Inventory;
        if (CanAccessUsers) return NavSection.Users;
        return null;
    }

    [RelayCommand]
    public async Task NavigateAsync(NavSection section)
    {
        switch (section)
        {
            case NavSection.Pos when CanAccessPos:
                ActiveSection = section;
                PageTitle = "Bán hàng tại quầy (POS) — Quét mã vạch & In BM01";
                var posVm = _services.GetRequiredService<PosViewModel>();
                CurrentViewModel = posVm;
                await posVm.LoadAsync();
                break;

            case NavSection.Orders when CanAccessOrders:
                ActiveSection = section;
                PageTitle = "Quản lý Hóa đơn bán hàng (BM01) & Hoàn kho";
                var ordersVm = _services.GetRequiredService<OrdersViewModel>();
                CurrentViewModel = ordersVm;
                await ordersVm.LoadAsync();
                break;

            case NavSection.Products when CanAccessProducts:
                ActiveSection = section;
                PageTitle = "Quản lý Danh mục & Hàng hóa (Cảnh báo BM02)";
                var prodVm = _services.GetRequiredService<ProductsViewModel>();
                CurrentViewModel = prodVm;
                await prodVm.LoadAsync();
                break;

            case NavSection.Customers when CanAccessCustomers:
                ActiveSection = section;
                PageTitle = "Quản lý Khách hàng thành viên & Điểm tích lũy";
                var custVm = _services.GetRequiredService<CustomersViewModel>();
                CurrentViewModel = custVm;
                await custVm.LoadAsync();
                break;

            case NavSection.Inventory when CanAccessInventory:
                ActiveSection = section;
                PageTitle = "Nghiệp vụ Kho (Đặt BM02 · Nhập BM03 · Kiểm BM04 · Xuất BM05)";
                var invVm = _services.GetRequiredService<InventoryViewModel>();
                CurrentViewModel = invVm;
                await invVm.LoadAsync();
                break;

            case NavSection.Dashboard when CanAccessDashboard:
                ActiveSection = section;
                PageTitle = "Tổng quan & Báo cáo Thống kê Doanh thu";
                var dashVm = _services.GetRequiredService<DashboardViewModel>();
                CurrentViewModel = dashVm;
                await dashVm.LoadAsync();
                break;

            case NavSection.Users when CanAccessUsers:
                ActiveSection = section;
                PageTitle = "Quản lý Nhân sự, 5 Trạng thái User & Phân quyền RACI";
                var usersVm = _services.GetRequiredService<UsersViewModel>();
                CurrentViewModel = usersVm;
                await usersVm.LoadAsync();
                break;
        }
    }

    [RelayCommand]
    private void ChangePassword()
    {
        ChangePasswordRequested?.Invoke();
    }

    [RelayCommand]
    private void Logout()
    {
        _authService.Logout();
        CurrentUser = null;
        CurrentViewModel = null;
        LogoutRequested?.Invoke();
    }
}
