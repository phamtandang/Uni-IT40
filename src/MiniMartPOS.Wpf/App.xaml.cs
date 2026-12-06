using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;
using MiniMartPOS.Presentation.Abstractions;
using MiniMartPOS.Presentation.ViewModels;
using MiniMartPOS.Wpf.Services;
using MiniMartPOS.Wpf.ViewModels;
using MiniMartPOS.Wpf.Windows;

namespace MiniMartPOS.Wpf;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var dbPath = ResolveDatabasePath();
        var services = new ServiceCollection();

        services.AddSingleton<SqlitePragmaInterceptor>();
        services.AddDbContextFactory<MiniMartDbContext>((sp, opts) =>
        {
            opts.UseSqlite($"Data Source={dbPath}")
                .AddInterceptors(sp.GetRequiredService<SqlitePragmaInterceptor>());
        });

        services.AddSingleton<SessionContext>();
        services.AddTransient<IAuthService, AuthService>();
        services.AddTransient<ICategoryService, CategoryService>();
        services.AddTransient<IProductService, ProductService>();
        services.AddTransient<ICustomerService, CustomerService>();
        services.AddTransient<IOrderService, OrderService>();
        services.AddTransient<IInventoryService, InventoryService>();
        services.AddTransient<IReportService, ReportService>();
        services.AddTransient<IStoreSettingsService, StoreSettingsService>();
        services.AddTransient<IDatabaseBackupService, DatabaseBackupService>();
        services.AddTransient<ICashShiftService, CashShiftService>();
        services.AddTransient<ISupplierService, SupplierService>();
        services.AddTransient<IAuditLogService, AuditLogService>();

        services.AddSingleton<IPlatformConfirmationService, WpfConfirmationService>();

        services.AddTransient<LoginViewModel>();
        services.AddTransient<ChangePasswordViewModel>();
        services.AddTransient<MainViewModel>();
        services.AddTransient<PosViewModel>();
        services.AddTransient<OrdersViewModel>();
        services.AddTransient<ProductsViewModel>();
        services.AddTransient<CustomersViewModel>();
        services.AddTransient<InventoryViewModel>();
        services.AddTransient<ShiftsViewModel>();
        services.AddTransient<SuppliersAuditViewModel>();
        services.AddTransient<DashboardViewModel>();
        services.AddTransient<UsersViewModel>();

        services.AddTransient<LoginWindow>();
        services.AddTransient<ChangePasswordWindow>();
        services.AddTransient<MainWindow>();

        _serviceProvider = services.BuildServiceProvider();

        var dbFactory = _serviceProvider.GetRequiredService<IDbContextFactory<MiniMartDbContext>>();
        using (var db = dbFactory.CreateDbContext())
        {
            DatabaseInitializer.Initialize(db, dbPath);
        }

        if (e.Args.Length >= 2 && e.Args[0] == "--capture-screenshots")
        {
            _ = RunHeadlessCaptureAsync(e.Args[1]);
            return;
        }

        ShowLoginWindow();
    }

    private async Task RunHeadlessCaptureAsync(string outDir)
    {
        if (_serviceProvider is null) return;
        Directory.CreateDirectory(outDir);

        try
        {
            var loginWin = _serviceProvider.GetRequiredService<LoginWindow>();
            loginWin.Show();
            await Task.Delay(200);
            SaveWindowPng(loginWin, Path.Combine(outDir, "01-login-window.png"));
            loginWin.Close();

            var auth = _serviceProvider.GetRequiredService<IAuthService>();
            await auth.LoginAsync("admin", "admin123");

            var mainWin = _serviceProvider.GetRequiredService<MainWindow>();
            var mainVm = (MainViewModel)mainWin.DataContext;
            await mainVm.InitializeAsync();
            mainWin.Show();

            var sections = new (NavSection Sec, string File)[]
            {
                (NavSection.Dashboard, "03-dashboard-view.png"),
                (NavSection.Pos, "04-pos-view.png"),
                (NavSection.Orders, "06-orders-view.png"),
                (NavSection.Products, "07-products-view.png"),
                (NavSection.Inventory, "08-inventory-view.png"),
                (NavSection.Users, "09-users-raci-view.png"),
            };

            foreach (var (sec, file) in sections)
            {
                await mainVm.NavigateCommand.ExecuteAsync(sec);
                await Task.Delay(250);
                SaveWindowPng(mainWin, Path.Combine(outDir, file));
            }

            mainWin.Close();
        }
        finally
        {
            Shutdown();
        }
    }

    private static void SaveWindowPng(Window win, string path)
    {
        win.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(win);
        var rtb = new RenderTargetBitmap(
            (int)Math.Ceiling(win.ActualWidth * dpi.DpiScaleX),
            (int)Math.Ceiling(win.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX,
            dpi.PixelsPerInchY,
            PixelFormats.Pbgra32);
        rtb.Render(win);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }

    private void ShowLoginWindow()
    {
        if (_serviceProvider is null) return;
        var loginWin = _serviceProvider.GetRequiredService<LoginWindow>();
        var vm = (LoginViewModel)loginWin.DataContext;

        vm.LoginSucceeded += async user =>
        {
            if (user.MustChangePassword)
            {
                var changed = OpenChangePasswordDialog(loginWin, isForced: true);
                if (!changed)
                {
                    _serviceProvider.GetRequiredService<IAuthService>().Logout();
                    vm.ErrorMessage = "Bạn phải đổi mật khẩu trước khi vào hệ thống.";
                    return;
                }
            }

            await ShowMainWindowAsync();
            loginWin.Close();
        };

        loginWin.Closed += (_, _) =>
        {
            if (_mainWindow is null)
            {
                Shutdown();
            }
        };

        loginWin.Show();
    }

    private async Task ShowMainWindowAsync()
    {
        if (_serviceProvider is null) return;
        var mainWin = _serviceProvider.GetRequiredService<MainWindow>();
        var vm = (MainViewModel)mainWin.DataContext;
        _mainWindow = mainWin;

        vm.LogoutRequested += () =>
        {
            var old = _mainWindow;
            _mainWindow = null;
            ShowLoginWindow();
            old?.Close();
        };

        vm.ChangePasswordRequested += () =>
        {
            OpenChangePasswordDialog(mainWin, isForced: false);
        };

        mainWin.Closed += (_, _) =>
        {
            if (_mainWindow == mainWin)
            {
                Shutdown();
            }
        };

        Current.MainWindow = mainWin;
        await vm.InitializeAsync();
        mainWin.Show();
    }

    private bool OpenChangePasswordDialog(Window? owner, bool isForced)
    {
        if (_serviceProvider is null) return false;
        var win = _serviceProvider.GetRequiredService<ChangePasswordWindow>();
        var vm = (ChangePasswordViewModel)win.DataContext;
        vm.IsForced = isForced;
        if (owner is not null)
        {
            win.Owner = owner;
        }
        return win.ShowDialog() == true && vm.PasswordChanged;
    }

    public static void OpenReceiptDialog(OrderDto order, int pointsEarned = 0, Window? owner = null, StoreInfo? store = null)
    {
        var vm = new ReceiptViewModel(order, store: store, pointsEarned: pointsEarned);
        var win = new ReceiptWindow(vm)
        {
            Owner = owner ?? Current.MainWindow
        };
        win.ShowDialog();
    }

    private static string ResolveDatabasePath()
    {
        // Prefer repo src/data/minimart.db when running from dev build tree; otherwise local app data folder.
        var baseDir = AppContext.BaseDirectory;
        var candidateRepoData = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "data"));
        if (Directory.Exists(candidateRepoData))
        {
            return Path.Combine(candidateRepoData, "minimart.db");
        }
        return Path.Combine(baseDir, "data", "minimart.db");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _serviceProvider?.Dispose();
        base.OnExit(e);
    }
}
