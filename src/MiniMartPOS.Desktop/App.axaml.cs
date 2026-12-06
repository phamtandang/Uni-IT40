using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;
using MiniMartPOS.Desktop.Services;
using MiniMartPOS.Desktop.ViewModels;
using MiniMartPOS.Desktop.Windows;
using MiniMartPOS.Presentation.Abstractions;
using MiniMartPOS.Presentation.ViewModels;

namespace MiniMartPOS.Desktop;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private MainWindow? _mainWindow;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var args = desktop.Args ?? [];
            bool isCaptureMode = args.Length >= 2 && args[0] == "--capture-screenshots";
            string dbPath = isCaptureMode
                ? Path.Combine(Path.GetTempPath(), $"minimart_capture_{Guid.NewGuid():N}.db")
                : ResolveDatabasePath();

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

            services.AddSingleton<IPlatformConfirmationService, AvaloniaConfirmationService>();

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

            desktop.Exit += (_, _) =>
            {
                _serviceProvider?.Dispose();
                if (isCaptureMode && File.Exists(dbPath))
                {
                    try { File.Delete(dbPath); } catch { /* ignore cleanup */ }
                }
            };

            if (isCaptureMode)
            {
                _ = RunScreenshotCaptureAsync(args[1]);
            }
            else
            {
                ShowLoginWindow();
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private async Task RunScreenshotCaptureAsync(string outDir)
    {
        if (_serviceProvider is null || _desktop is null) return;
        Directory.CreateDirectory(outDir);

        try
        {
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                // 1 & 2: LoginWindow (Clean + Lockout Error via real AuthService)
                var loginWin = _serviceProvider.GetRequiredService<LoginWindow>();
                var loginVm = (LoginViewModel)loginWin.DataContext!;
                loginWin.Show();
                await FlushUiAsync(350);
                SaveWindowPng(loginWin, Path.Combine(outDir, "01-login-window.png"));

                // Trigger real 403 lockout failure on seeded locked user thungan2
                loginVm.Username = "thungan2";
                loginVm.Password = "123456";
                await loginVm.LoginAsync();
                await FlushUiAsync(250);
                SaveWindowPng(loginWin, Path.Combine(outDir, "02-login-lockout-auth.png"));
                loginWin.Close();

                // Login as ADMIN into real seeded temp SQLite DB
                var auth = _serviceProvider.GetRequiredService<IAuthService>();
                await auth.LoginAsync("admin", "admin123");

                // Seed 2 extra realistic records in temp DB so BM04, BM05, and all 5 UserStatuses appear live
                var invSvc = _serviceProvider.GetRequiredService<IInventoryService>();
                var prodSvc = _serviceProvider.GetRequiredService<IProductService>();
                var prods = await prodSvc.GetProductsAsync(activeOnly: true);
                if (prods.Count >= 2)
                {
                    await invSvc.CreateStockCheckAsync(new CreateStockCheckRequest(
                        Note: "Kiểm kê định kỳ cuối ca sáng",
                        Items:
                        [
                            new CreateStockCheckItemInput(prods[0].Id, prods[0].StockQty, "Khớp sổ sách"),
                            new CreateStockCheckItemInput(prods[1].Id, Math.Max(0, prods[1].StockQty - 1), "Hao hụt 1 đơn vị trưng bày")
                        ]));

                    await invSvc.CreateStockIssueAsync(new CreateStockIssueRequest(
                        IssueType: StockIssueType.EXPIRED,
                        Note: "Xuất hủy hàng cận hạn sử dụng kệ B2",
                        Items:
                        [
                            new CreateStockIssueItemInput(prods[1].Id, 1)
                        ]));
                }

                // Add 2 sample staff members for SUSPENDED and RESIGNED statuses so all 5 statuses render live
                var susp = await auth.CreateUserAsync(new CreateUserRequest("thungan3", "123456", "Hoàng Lan Anh (Tạm đình chỉ)", UserRole.CASHIER, UserStatus.ACTIVE));
                await auth.UpdateUserAsync(susp.Id, new UpdateUserRequest(Status: UserStatus.SUSPENDED));

                var resg = await auth.CreateUserAsync(new CreateUserRequest("thungan0", "123456", "Vũ Thị Lan (Cựu thu ngân)", UserRole.CASHIER, UserStatus.ACTIVE));
                await auth.UpdateUserAsync(resg.Id, new UpdateUserRequest(Status: UserStatus.RESIGNED));

                // Show MainWindow
                var mainWin = _serviceProvider.GetRequiredService<MainWindow>();
                var mainVm = (MainViewModel)mainWin.DataContext!;
                await mainVm.InitializeAsync();
                mainWin.Show();

                // 3: DashboardView
                await mainVm.NavigateAsync(NavSection.Dashboard);
                await FlushUiAsync(350);
                SaveWindowPng(mainWin, Path.Combine(outDir, "03-dashboard-view.png"));

                // 4: PosView (populate realistic active cart + customer + cash)
                await mainVm.NavigateAsync(NavSection.Pos);
                if (mainVm.CurrentViewModel is PosViewModel posVm)
                {
                    if (posVm.Customers.Count > 0) posVm.SelectedCustomer = posVm.Customers[0];
                    if (posVm.FilteredProducts.Count > 0) posVm.AddToCart(posVm.FilteredProducts[0]);
                    if (posVm.FilteredProducts.Count > 0) posVm.AddToCart(posVm.FilteredProducts[0]);
                    if (posVm.FilteredProducts.Count > 2) posVm.AddToCart(posVm.FilteredProducts[2]);
                    if (posVm.FilteredProducts.Count > 4) posVm.AddToCart(posVm.FilteredProducts[4]);
                    posVm.AmountPaid = 200000m;
                }
                await FlushUiAsync(350);
                SaveWindowPng(mainWin, Path.Combine(outDir, "04-pos-view.png"));

                // 5: OrdersView + ReceiptWindow (BM01 with QRCoder bitmap)
                await mainVm.NavigateAsync(NavSection.Orders);
                await FlushUiAsync(350);
                SaveWindowPng(mainWin, Path.Combine(outDir, "06-orders-view.png"));

                if (mainVm.CurrentViewModel is OrdersViewModel ordersVm && ordersVm.SelectedOrder is not null)
                {
                    var receiptVm = new ReceiptViewModel(ordersVm.SelectedOrder, pointsEarned: 12);
                    var receiptWin = new ReceiptWindow(receiptVm);
                    receiptWin.Show();
                    await FlushUiAsync(350);
                    SaveWindowPng(receiptWin, Path.Combine(outDir, "05-receipt-window-bm01.png"));
                    receiptWin.Close();
                }

                // 6: ProductsView
                await mainVm.NavigateAsync(NavSection.Products);
                await FlushUiAsync(350);
                SaveWindowPng(mainWin, Path.Combine(outDir, "07-products-view.png"));

                // 7, 8a, 8, 8b, 8c: InventoryView across 4 Tabs (BM02, BM03, BM04, BM05)
                await mainVm.NavigateAsync(NavSection.Inventory);
                if (mainVm.CurrentViewModel is InventoryViewModel invVm)
                {
                    invVm.SelectedTabIndex = 0; // BM02 Purchase Order
                    invVm.PoSupplierName = "Công ty TNHH Phân phối Minh Tâm";
                    invVm.PoExpectedDate = DateTime.Now.AddDays(2).ToString("yyyy-MM-dd");
                    invVm.PoNote = "Đặt bổ sung nhóm hàng dưới định mức tồn";
                    invVm.LoadLowStockIntoPo();
                    await FlushUiAsync(350);
                    SaveWindowPng(mainWin, Path.Combine(outDir, "08a-inventory-po-bm02.png"));

                    invVm.SelectedTabIndex = 1; // BM03 Stock Receipt
                    invVm.SupplierName = "Công ty TNHH Phân phối Minh Tâm";
                    invVm.ReceiptNote = "Nhập bổ sung ca sáng";
                    invVm.AddReceiptLine();
                    await FlushUiAsync(350);
                    SaveWindowPng(mainWin, Path.Combine(outDir, "08-inventory-view.png"));

                    invVm.SelectedTabIndex = 2; // BM04 Stock Check
                    invVm.CheckNote = "Kiểm kê kệ đồ uống cuối ca";
                    if (invVm.Products.Count > 2)
                    {
                        invVm.CheckSelectedProduct = invVm.Products[2];
                        invVm.CheckActualQty = Math.Max(0, invVm.Products[2].StockQty - 1);
                        invVm.CheckReason = "Chênh lệch kiểm đếm quầy A1";
                        invVm.AddCheckLine();
                    }
                    await FlushUiAsync(350);
                    SaveWindowPng(mainWin, Path.Combine(outDir, "08b-inventory-check-bm04.png"));

                    invVm.SelectedTabIndex = 3; // BM05 Stock Issue
                    invVm.IssueNote = "Xuất hủy sản phẩm cận hạn kệ B";
                    if (invVm.Products.Count > 0)
                    {
                        invVm.IssueSelectedProduct = invVm.Products[0];
                        invVm.IssueQty = 2;
                        invVm.IssueLineReason = "Cận hạn sử dụng dưới 7 ngày";
                        invVm.AddIssueLine();
                    }
                    await FlushUiAsync(350);
                    SaveWindowPng(mainWin, Path.Combine(outDir, "08c-inventory-issue-bm05.png"));
                }

                // 9: UsersView (All 5 UserStatuses + thungan1 selected for 10-row RACI Matrix)
                await mainVm.NavigateAsync(NavSection.Users);
                if (mainVm.CurrentViewModel is UsersViewModel usersVm)
                {
                    usersVm.SelectedUser = usersVm.Users.FirstOrDefault(u => u.Username == "thungan1")
                                           ?? usersVm.Users.FirstOrDefault();
                }
                await FlushUiAsync(350);
                SaveWindowPng(mainWin, Path.Combine(outDir, "09-users-raci-view.png"));

                // 10: CustomersView (Full CRUD & Loyalty Point Ledger)
                await mainVm.NavigateAsync(NavSection.Customers);
                await FlushUiAsync(350);
                SaveWindowPng(mainWin, Path.Combine(outDir, "10-customers-view.png"));

                // 11: ShiftsView (Cash Shift Open/Close & Drawer Reconciliation)
                await mainVm.NavigateAsync(NavSection.Shifts);
                if (mainVm.CurrentViewModel is ShiftsViewModel shiftVm && shiftVm.NoOpenShift)
                {
                    shiftVm.OpeningCash = 1_500_000m;
                    shiftVm.OpenNote = "Ca sáng 2K-MiniShop and Food";
                    await shiftVm.OpenShiftAsync();
                }
                await FlushUiAsync(350);
                SaveWindowPng(mainWin, Path.Combine(outDir, "11-shifts-view.png"));

                // 12: SuppliersAuditView (Supplier CRUD & Audit Log)
                await mainVm.NavigateAsync(NavSection.SuppliersAudit);
                await FlushUiAsync(350);
                SaveWindowPng(mainWin, Path.Combine(outDir, "12-suppliers-audit-view.png"));

                mainWin.Close();
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Capture Error] {ex}");
            Environment.ExitCode = 1;
        }
        finally
        {
            _desktop.Shutdown(Environment.ExitCode);
        }
    }

    private static async Task FlushUiAsync(int delayMs)
    {
        await Task.Delay(delayMs);
        Dispatcher.UIThread.RunJobs();
        await Task.Delay(120);
        Dispatcher.UIThread.RunJobs();
    }

    private static void SaveWindowPng(Window win, string path)
    {
        var width = win.Bounds.Width > 0 ? win.Bounds.Width : win.Width;
        var height = win.Bounds.Height > 0 ? win.Bounds.Height : win.Height;
        win.Measure(new Size(width, height));
        win.Arrange(new Rect(0, 0, width, height));
        win.UpdateLayout();

        const double scale = 2.0; // Retina 192 DPI crisp capture
        var pixelSize = new PixelSize((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale));
        using var rtb = new RenderTargetBitmap(pixelSize, new Vector(96 * scale, 96 * scale));
        rtb.Render(win);
        rtb.Save(path);
        Console.WriteLine($"Captured {path} ({pixelSize.Width}x{pixelSize.Height}px)");
    }

    private void ShowLoginWindow()
    {
        if (_serviceProvider is null || _desktop is null) return;
        var loginWin = _serviceProvider.GetRequiredService<LoginWindow>();
        var vm = (LoginViewModel)loginWin.DataContext!;

        vm.LoginSucceeded += async user =>
        {
            if (user.MustChangePassword)
            {
                var changed = await OpenChangePasswordDialogAsync(loginWin, isForced: true);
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
                _desktop.Shutdown();
            }
        };

        _desktop.MainWindow = loginWin;
        loginWin.Show();
    }

    private async Task ShowMainWindowAsync()
    {
        if (_serviceProvider is null || _desktop is null) return;
        var mainWin = _serviceProvider.GetRequiredService<MainWindow>();
        var vm = (MainViewModel)mainWin.DataContext!;
        _mainWindow = mainWin;

        vm.LogoutRequested += () =>
        {
            var old = _mainWindow;
            _mainWindow = null;
            ShowLoginWindow();
            old?.Close();
        };

        vm.ChangePasswordRequested += async () =>
        {
            await OpenChangePasswordDialogAsync(mainWin, isForced: false);
        };

        mainWin.Closed += (_, _) =>
        {
            if (_mainWindow == mainWin)
            {
                _desktop.Shutdown();
            }
        };

        _desktop.MainWindow = mainWin;
        await vm.InitializeAsync();
        mainWin.Show();
    }

    private async Task<bool> OpenChangePasswordDialogAsync(Window owner, bool isForced)
    {
        if (_serviceProvider is null) return false;
        var win = _serviceProvider.GetRequiredService<ChangePasswordWindow>();
        var vm = (ChangePasswordViewModel)win.DataContext!;
        vm.IsForced = isForced;
        var result = await win.ShowDialog<bool?>(owner);
        return result == true && vm.PasswordChanged;
    }

    public static async Task OpenReceiptDialogAsync(OrderDto order, int pointsEarned = 0, Window? owner = null, StoreInfo? store = null)
    {
        var vm = new ReceiptViewModel(order, store: store, pointsEarned: pointsEarned);
        var win = new ReceiptWindow(vm);
        if (owner is not null)
        {
            await win.ShowDialog(owner);
        }
        else
        {
            win.Show();
        }
    }

    private static string ResolveDatabasePath()
    {
        var baseDir = AppContext.BaseDirectory;
        var candidateRepoData = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "data"));
        if (Directory.Exists(candidateRepoData))
        {
            return Path.Combine(candidateRepoData, "minimart.db");
        }
        return Path.Combine(baseDir, "data", "minimart.db");
    }
}
