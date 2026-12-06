using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Tests;

public sealed class TestContext : IAsyncDisposable
{
    static TestContext()
    {
        // Keep test suite fast while production defaults to OWASP 600,000 iterations
        PasswordHasher.Iterations = 10_000;
    }

    private readonly SqliteConnection _connection;
    public IDbContextFactory<MiniMartDbContext> DbFactory { get; }
    public SessionContext Session { get; } = new();

    public IAuthService Auth { get; }
    public ICategoryService Categories { get; }
    public IProductService Products { get; }
    public ICustomerService Customers { get; }
    public IOrderService Orders { get; }
    public IInventoryService Inventory { get; }
    public IReportService Reports { get; }
    public IStoreSettingsService StoreSettings { get; }
    public IDatabaseBackupService Backup { get; }
    public ICashShiftService Shifts { get; }
    public ISupplierService Suppliers { get; }
    public IAuditLogService AuditLogs { get; }

    public TestContext()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var interceptor = new SqlitePragmaInterceptor();
        var options = new DbContextOptionsBuilder<MiniMartDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(interceptor)
            .Options;

        DbFactory = new SharedConnectionDbContextFactory(options);
        using (var initDb = DbFactory.CreateDbContext())
        {
            DatabaseInitializer.Initialize(initDb);
        }

        Auth = new AuthService(DbFactory, Session);
        Categories = new CategoryService(DbFactory, Session);
        Products = new ProductService(DbFactory, Session);
        Customers = new CustomerService(DbFactory, Session);
        Orders = new OrderService(DbFactory, Session);
        Inventory = new InventoryService(DbFactory, Session);
        Reports = new ReportService(DbFactory, Session);
        StoreSettings = new StoreSettingsService(DbFactory, Session);
        Backup = new DatabaseBackupService(DbFactory, Session);
        Shifts = new CashShiftService(DbFactory, Session);
        Suppliers = new SupplierService(DbFactory, Session);
        AuditLogs = new AuditLogService(DbFactory, Session);
    }

    public MiniMartDbContext CreateDbContext() => DbFactory.CreateDbContext();

    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync();
    }

    private sealed class SharedConnectionDbContextFactory : IDbContextFactory<MiniMartDbContext>
    {
        private readonly DbContextOptions<MiniMartDbContext> _options;

        public SharedConnectionDbContextFactory(DbContextOptions<MiniMartDbContext> options)
        {
            _options = options;
        }

        public MiniMartDbContext CreateDbContext() => new(_options);

        public Task<MiniMartDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new MiniMartDbContext(_options));
    }
}
