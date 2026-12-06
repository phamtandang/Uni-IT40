using System.Data;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using MiniMartPOS.Core.Entities;

namespace MiniMartPOS.Core.Data;

public sealed class MiniMartDbContext : DbContext
{
    public MiniMartDbContext(DbContextOptions<MiniMartDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<UserFunctionRaci> UserFunctionRacis => Set<UserFunctionRaci>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductUnit> ProductUnits => Set<ProductUnit>();
    public DbSet<ProductBatch> ProductBatches => Set<ProductBatch>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<StoreSetting> StoreSettings => Set<StoreSetting>();
    public DbSet<CashShift> CashShifts => Set<CashShift>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<OrderReturn> OrderReturns => Set<OrderReturn>();
    public DbSet<OrderReturnItem> OrderReturnItems => Set<OrderReturnItem>();
    public DbSet<PointTransaction> PointTransactions => Set<PointTransaction>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderItem> PurchaseOrderItems => Set<PurchaseOrderItem>();
    public DbSet<StockReceipt> StockReceipts => Set<StockReceipt>();
    public DbSet<StockReceiptItem> StockReceiptItems => Set<StockReceiptItem>();
    public DbSet<StockCheck> StockChecks => Set<StockCheck>();
    public DbSet<StockCheckItem> StockCheckItems => Set<StockCheckItem>();
    public DbSet<StockIssue> StockIssues => Set<StockIssue>();
    public DbSet<StockIssueItem> StockIssueItems => Set<StockIssueItem>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public async Task<T> ExecuteInImmediateTransactionAsync<T>(Func<Task<T>> action)
    {
        var conn = Database.GetDbConnection();
        var shouldClose = conn.State != ConnectionState.Open;
        if (shouldClose)
        {
            await Database.OpenConnectionAsync().ConfigureAwait(false);
        }

        try
        {
            var sqliteConn = (SqliteConnection)conn;
            await using var tx = sqliteConn.BeginTransaction(deferred: false);
            await Database.UseTransactionAsync(tx).ConfigureAwait(false);
            try
            {
                var result = await action().ConfigureAwait(false);
                await tx.CommitAsync().ConfigureAwait(false);
                return result;
            }
            catch
            {
                await tx.RollbackAsync().ConfigureAwait(false);
                throw;
            }
            finally
            {
                await Database.UseTransactionAsync(null).ConfigureAwait(false);
            }
        }
        finally
        {
            if (shouldClose)
            {
                await Database.CloseConnectionAsync().ConfigureAwait(false);
            }
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var vndConverter = new ValueConverter<decimal, long>(
            v => (long)Math.Round(v, 0, MidpointRounding.AwayFromZero),
            v => v);

        var nullableVndConverter = new ValueConverter<decimal?, long?>(
            v => v.HasValue ? (long)Math.Round(v.Value, 0, MidpointRounding.AwayFromZero) : null,
            v => v.HasValue ? v.Value : null);

        var qtyConverter = new ValueConverter<decimal, double>(
            v => (double)Math.Round(v, 3, MidpointRounding.AwayFromZero),
            v => Math.Round((decimal)v, 3, MidpointRounding.AwayFromZero));

        var nullableDateTimeConverter = new ValueConverter<DateTime?, string?>(
            v => v.HasValue ? v.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : null,
            v => string.IsNullOrWhiteSpace(v)
                ? null
                : DateTime.ParseExact(v, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));

        var nullableDateOnlyConverter = new ValueConverter<DateTime?, string?>(
            v => v.HasValue ? v.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
            v => string.IsNullOrWhiteSpace(v)
                ? null
                : DateTime.ParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture));

        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("users", t =>
            {
                t.HasCheckConstraint("CK_users_role", "role IN ('ADMIN', 'CASHIER', 'WAREHOUSE')");
                t.HasCheckConstraint("CK_users_status", "status IN ('PENDING', 'ACTIVE', 'LOCKED', 'SUSPENDED', 'RESIGNED')");
                t.HasCheckConstraint("CK_users_is_active", "is_active IN (0, 1)");
                t.HasCheckConstraint("CK_users_failed_login_count", "failed_login_count >= 0");
                t.HasCheckConstraint("CK_users_must_change_password", "must_change_password IN (0, 1)");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.Username).HasColumnName("username").IsRequired();
            e.Property(x => x.PasswordHash).HasColumnName("password_hash").IsRequired();
            e.Property(x => x.FullName).HasColumnName("full_name").IsRequired();
            e.Property(x => x.Role).HasColumnName("role").HasConversion<string>().IsRequired();
            e.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasDefaultValueSql("'ACTIVE'").ValueGeneratedNever().IsRequired();
            e.Property(x => x.IsActive).HasColumnName("is_active").HasConversion<int>().HasDefaultValueSql("1").ValueGeneratedNever().IsRequired();
            e.Property(x => x.FailedLoginCount).HasColumnName("failed_login_count").HasDefaultValue(0).IsRequired();
            e.Property(x => x.MustChangePassword).HasColumnName("must_change_password").HasConversion<int>().HasDefaultValue(false).IsRequired();
            e.Property(x => x.LastLoginAt).HasColumnName("last_login_at");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("datetime('now', 'localtime')").IsRequired();
            e.HasIndex(x => x.Username).IsUnique();
        });

        modelBuilder.Entity<UserFunctionRaci>(e =>
        {
            e.ToTable("user_function_raci", t =>
            {
                t.HasCheckConstraint("CK_raci_level", "raci_level IN ('NONE', 'I', 'C', 'R', 'A')");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
            e.Property(x => x.FunctionCode).HasColumnName("function_code").HasConversion<string>().IsRequired();
            e.Property(x => x.RaciLevel).HasColumnName("raci_level").HasConversion<string>().HasDefaultValue(RaciLevel.NONE).IsRequired();
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("datetime('now', 'localtime')").IsRequired();

            e.HasOne(x => x.User)
                .WithMany(u => u.RaciAssignments)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(x => new { x.UserId, x.FunctionCode })
                .IsUnique()
                .HasDatabaseName("idx_user_function_raci_unique");
        });

        modelBuilder.Entity<Category>(e =>
        {
            e.ToTable("categories");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.Name).HasColumnName("name").IsRequired();
            e.Property(x => x.Description).HasColumnName("description").HasDefaultValue("").IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
        });

        modelBuilder.Entity<Product>(e =>
        {
            e.ToTable("products", t =>
            {
                t.HasCheckConstraint("CK_products_cost_price", "cost_price >= 0");
                t.HasCheckConstraint("CK_products_sale_price", "sale_price >= 0");
                t.HasCheckConstraint("CK_products_stock_qty", "stock_qty >= 0");
                t.HasCheckConstraint("CK_products_min_stock", "min_stock >= 0");
                t.HasCheckConstraint("CK_products_is_active", "is_active IN (0, 1)");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.CategoryId).HasColumnName("category_id").IsRequired();
            e.Property(x => x.Sku).HasColumnName("sku").IsRequired();
            e.Property(x => x.Barcode).HasColumnName("barcode");
            e.Property(x => x.Name).HasColumnName("name").IsRequired();
            e.Property(x => x.Unit).HasColumnName("unit").HasDefaultValue("Cái").IsRequired();
            e.Property(x => x.CostPrice).HasColumnName("cost_price").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.SalePrice).HasColumnName("sale_price").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.StockQty).HasColumnName("stock_qty").HasConversion(qtyConverter).HasDefaultValue(0m).IsRequired();
            e.Property(x => x.MinStock).HasColumnName("min_stock").HasConversion(qtyConverter).HasDefaultValue(5m).IsRequired();
            e.Property(x => x.IsActive).HasColumnName("is_active").HasConversion<int>().HasDefaultValueSql("1").ValueGeneratedNever().IsRequired();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("datetime('now', 'localtime')").IsRequired();

            e.HasOne(x => x.Category)
                .WithMany(c => c.Products)
                .HasForeignKey(x => x.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasIndex(x => x.Sku).IsUnique().HasDatabaseName("idx_products_sku");
            e.HasIndex(x => x.Barcode).IsUnique().HasDatabaseName("idx_products_barcode");
            e.HasIndex(x => x.CategoryId).HasDatabaseName("idx_products_category");
        });

        modelBuilder.Entity<ProductUnit>(e =>
        {
            e.ToTable("product_units", t =>
            {
                t.HasCheckConstraint("CK_product_units_factor", "conversion_factor > 0");
                t.HasCheckConstraint("CK_product_units_price", "unit_sale_price >= 0");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.ProductId).HasColumnName("product_id").IsRequired();
            e.Property(x => x.UnitName).HasColumnName("unit_name").IsRequired();
            e.Property(x => x.ConversionFactor).HasColumnName("conversion_factor").HasConversion(qtyConverter).IsRequired();
            e.Property(x => x.UnitBarcode).HasColumnName("unit_barcode");
            e.Property(x => x.UnitSalePrice).HasColumnName("unit_sale_price").HasConversion(vndConverter).IsRequired();

            e.HasOne(x => x.Product)
                .WithMany(p => p.Units)
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(x => x.ProductId).HasDatabaseName("idx_product_units_product");
            e.HasIndex(x => x.UnitBarcode).IsUnique().HasDatabaseName("idx_product_units_barcode");
        });

        modelBuilder.Entity<ProductBatch>(e =>
        {
            e.ToTable("product_batches", t =>
            {
                t.HasCheckConstraint("CK_product_batches_init", "initial_qty > 0");
                t.HasCheckConstraint("CK_product_batches_rem", "remaining_qty >= 0");
                t.HasCheckConstraint("CK_product_batches_cost", "unit_cost >= 0");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.ProductId).HasColumnName("product_id").IsRequired();
            e.Property(x => x.BatchCode).HasColumnName("batch_code").IsRequired();
            e.Property(x => x.ExpiryDate).HasColumnName("expiry_date").HasConversion(nullableDateOnlyConverter);
            e.Property(x => x.InitialQty).HasColumnName("initial_qty").HasConversion(qtyConverter).IsRequired();
            e.Property(x => x.RemainingQty).HasColumnName("remaining_qty").HasConversion(qtyConverter).IsRequired();
            e.Property(x => x.UnitCost).HasColumnName("unit_cost").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.StockReceiptId).HasColumnName("stock_receipt_id");
            e.Property(x => x.ReceivedAt).HasColumnName("received_at").HasDefaultValueSql("datetime('now', 'localtime')").IsRequired();

            e.HasOne(x => x.Product)
                .WithMany(p => p.Batches)
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(x => x.StockReceipt)
                .WithMany()
                .HasForeignKey(x => x.StockReceiptId)
                .OnDelete(DeleteBehavior.SetNull);

            e.HasIndex(x => new { x.ProductId, x.ExpiryDate }).HasDatabaseName("idx_product_batches_product_expiry");
        });

        modelBuilder.Entity<Customer>(e =>
        {
            e.ToTable("customers", t =>
            {
                t.HasCheckConstraint("CK_customers_points", "points >= 0");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.Name).HasColumnName("name").IsRequired();
            e.Property(x => x.Phone).HasColumnName("phone").IsRequired();
            e.Property(x => x.Points).HasColumnName("points").HasDefaultValue(0).IsRequired();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("datetime('now', 'localtime')").IsRequired();
            e.HasIndex(x => x.Phone).IsUnique();
        });

        modelBuilder.Entity<Supplier>(e =>
        {
            e.ToTable("suppliers", t =>
            {
                t.HasCheckConstraint("CK_suppliers_is_active", "is_active IN (0, 1)");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.Code).HasColumnName("code").IsRequired();
            e.Property(x => x.Name).HasColumnName("name").IsRequired();
            e.Property(x => x.Phone).HasColumnName("phone").IsRequired();
            e.Property(x => x.Address).HasColumnName("address").HasDefaultValue("").IsRequired();
            e.Property(x => x.TaxCode).HasColumnName("tax_code");
            e.Property(x => x.Note).HasColumnName("note").HasDefaultValue("").IsRequired();
            e.Property(x => x.IsActive).HasColumnName("is_active").HasConversion<int>().HasDefaultValueSql("1").ValueGeneratedNever().IsRequired();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("datetime('now', 'localtime')").IsRequired();

            e.HasIndex(x => x.Code).IsUnique().HasDatabaseName("idx_suppliers_code");
        });

        modelBuilder.Entity<StoreSetting>(e =>
        {
            e.ToTable("store_settings");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.StoreName).HasColumnName("store_name").IsRequired();
            e.Property(x => x.BusinessType).HasColumnName("business_type").IsRequired();
            e.Property(x => x.Address).HasColumnName("address").IsRequired();
            e.Property(x => x.Hotline).HasColumnName("hotline").IsRequired();
            e.Property(x => x.BankName).HasColumnName("bank_name").IsRequired();
            e.Property(x => x.BankCode).HasColumnName("bank_code").IsRequired();
            e.Property(x => x.BankBin).HasColumnName("bank_bin").IsRequired();
            e.Property(x => x.BankAccount).HasColumnName("bank_account").IsRequired();
            e.Property(x => x.BankAccountName).HasColumnName("bank_account_name").IsRequired();
            e.Property(x => x.MomoPhone).HasColumnName("momo_phone").IsRequired();
            e.Property(x => x.MomoName).HasColumnName("momo_name").IsRequired();
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("datetime('now', 'localtime')").IsRequired();
        });

        modelBuilder.Entity<CashShift>(e =>
        {
            e.ToTable("cash_shifts", t =>
            {
                t.HasCheckConstraint("CK_cash_shifts_opening", "opening_cash >= 0");
                t.HasCheckConstraint("CK_cash_shifts_status", "status IN ('OPEN', 'CLOSED')");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.ShiftCode).HasColumnName("shift_code").IsRequired();
            e.Property(x => x.OpenedBy).HasColumnName("opened_by").IsRequired();
            e.Property(x => x.OpenedAt).HasColumnName("opened_at").HasDefaultValueSql("datetime('now', 'localtime')").IsRequired();
            e.Property(x => x.OpeningCash).HasColumnName("opening_cash").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.ClosedBy).HasColumnName("closed_by");
            e.Property(x => x.ClosedAt).HasColumnName("closed_at").HasConversion(nullableDateTimeConverter);
            e.Property(x => x.ExpectedCash).HasColumnName("expected_cash").HasConversion(vndConverter).HasDefaultValue(0m).IsRequired();
            e.Property(x => x.ActualCash).HasColumnName("actual_cash").HasConversion(nullableVndConverter);
            e.Property(x => x.VarianceCash).HasColumnName("variance_cash").HasConversion(nullableVndConverter);
            e.Property(x => x.TotalCashSales).HasColumnName("total_cash_sales").HasConversion(vndConverter).HasDefaultValue(0m).IsRequired();
            e.Property(x => x.TotalNonCashSales).HasColumnName("total_non_cash_sales").HasConversion(vndConverter).HasDefaultValue(0m).IsRequired();
            e.Property(x => x.TotalCashRefunds).HasColumnName("total_cash_refunds").HasConversion(vndConverter).HasDefaultValue(0m).IsRequired();
            e.Property(x => x.OrderCount).HasColumnName("order_count").HasDefaultValue(0).IsRequired();
            e.Property(x => x.Note).HasColumnName("note").HasDefaultValue("").IsRequired();
            e.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasDefaultValue(ShiftStatus.OPEN).IsRequired();

            e.HasOne(x => x.Opener).WithMany().HasForeignKey(x => x.OpenedBy).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Closer).WithMany().HasForeignKey(x => x.ClosedBy).OnDelete(DeleteBehavior.Restrict);

            e.HasIndex(x => x.ShiftCode).IsUnique().HasDatabaseName("idx_cash_shifts_code");
            e.HasIndex(x => x.Status).HasDatabaseName("idx_cash_shifts_status");
        });

        modelBuilder.Entity<Order>(e =>
        {
            e.ToTable("orders", t =>
            {
                t.HasCheckConstraint("CK_orders_subtotal", "subtotal >= 0");
                t.HasCheckConstraint("CK_orders_discount", "discount_amount >= 0");
                t.HasCheckConstraint("CK_orders_points_redeemed", "points_redeemed >= 0");
                t.HasCheckConstraint("CK_orders_points_discount", "points_discount_amount >= 0");
                t.HasCheckConstraint("CK_orders_tax", "tax_amount >= 0");
                t.HasCheckConstraint("CK_orders_total", "total_amount >= 0");
                t.HasCheckConstraint("CK_orders_payment_method", "payment_method IN ('CASH', 'TRANSFER', 'MOMO', 'CARD')");
                t.HasCheckConstraint("CK_orders_amount_paid", "amount_paid >= 0");
                t.HasCheckConstraint("CK_orders_change", "change_amount >= 0");
                t.HasCheckConstraint("CK_orders_status", "status IN ('COMPLETED', 'CANCELLED')");
                t.HasCheckConstraint("CK_orders_points_earned", "points_earned >= 0");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.OrderCode).HasColumnName("order_code").IsRequired();
            e.Property(x => x.CashierId).HasColumnName("cashier_id").IsRequired();
            e.Property(x => x.CustomerId).HasColumnName("customer_id");
            e.Property(x => x.CashShiftId).HasColumnName("cash_shift_id");
            e.Property(x => x.Subtotal).HasColumnName("subtotal").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.DiscountAmount).HasColumnName("discount_amount").HasConversion(vndConverter).HasDefaultValue(0m).IsRequired();
            e.Property(x => x.PointsRedeemed).HasColumnName("points_redeemed").HasDefaultValue(0).IsRequired();
            e.Property(x => x.PointsDiscountAmount).HasColumnName("points_discount_amount").HasConversion(vndConverter).HasDefaultValue(0m).IsRequired();
            e.Property(x => x.TaxAmount).HasColumnName("tax_amount").HasConversion(vndConverter).HasDefaultValue(0m).IsRequired();
            e.Property(x => x.TotalAmount).HasColumnName("total_amount").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.PaymentMethod).HasColumnName("payment_method").HasConversion<string>().IsRequired();
            e.Property(x => x.AmountPaid).HasColumnName("amount_paid").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.ChangeAmount).HasColumnName("change_amount").HasConversion(vndConverter).HasDefaultValue(0m).IsRequired();
            e.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasDefaultValue(OrderStatus.COMPLETED).IsRequired();
            e.Property(x => x.PointsEarned).HasColumnName("points_earned").HasDefaultValue(0).IsRequired();
            e.Property(x => x.CancelledBy).HasColumnName("cancelled_by");
            e.Property(x => x.CancelledAt).HasColumnName("cancelled_at").HasConversion(nullableDateTimeConverter);
            e.Property(x => x.CancelReason).HasColumnName("cancel_reason");
            e.Property(x => x.Note).HasColumnName("note").HasDefaultValue("").IsRequired();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("datetime('now', 'localtime')").IsRequired();

            e.HasOne(x => x.Cashier).WithMany().HasForeignKey(x => x.CashierId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Canceller).WithMany().HasForeignKey(x => x.CancelledBy).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CashShift).WithMany().HasForeignKey(x => x.CashShiftId).OnDelete(DeleteBehavior.SetNull);

            e.HasIndex(x => x.OrderCode).IsUnique().HasDatabaseName("idx_orders_code");
            e.HasIndex(x => x.CreatedAt).HasDatabaseName("idx_orders_created_at");
        });

        modelBuilder.Entity<OrderItem>(e =>
        {
            e.ToTable("order_items", t =>
            {
                t.HasCheckConstraint("CK_order_items_qty", "quantity > 0");
                t.HasCheckConstraint("CK_order_items_factor", "conversion_factor > 0");
                t.HasCheckConstraint("CK_order_items_price", "unit_price >= 0");
                t.HasCheckConstraint("CK_order_items_cost", "unit_cost >= 0");
                t.HasCheckConstraint("CK_order_items_line_total", "line_total >= 0");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.OrderId).HasColumnName("order_id").IsRequired();
            e.Property(x => x.ProductId).HasColumnName("product_id").IsRequired();
            e.Property(x => x.ProductName).HasColumnName("product_name").IsRequired();
            e.Property(x => x.UnitName).HasColumnName("unit_name").HasDefaultValue("").IsRequired();
            e.Property(x => x.ConversionFactor).HasColumnName("conversion_factor").HasConversion(qtyConverter).HasDefaultValue(1m).IsRequired();
            e.Property(x => x.Quantity).HasColumnName("quantity").HasConversion(qtyConverter).IsRequired();
            e.Property(x => x.UnitPrice).HasColumnName("unit_price").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.UnitCost).HasColumnName("unit_cost").HasConversion(vndConverter).HasDefaultValue(0m).IsRequired();
            e.Property(x => x.LineTotal).HasColumnName("line_total").HasConversion(vndConverter).IsRequired();

            e.HasOne(x => x.Order).WithMany(o => o.Items).HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);

            e.HasIndex(x => x.OrderId).HasDatabaseName("idx_order_items_order");
        });

        modelBuilder.Entity<OrderReturn>(e =>
        {
            e.ToTable("order_returns", t =>
            {
                t.HasCheckConstraint("CK_order_returns_refund", "refund_amount >= 0");
                t.HasCheckConstraint("CK_order_returns_method", "refund_method IN ('CASH', 'TRANSFER', 'MOMO', 'CARD')");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.ReturnCode).HasColumnName("return_code").IsRequired();
            e.Property(x => x.OrderId).HasColumnName("order_id").IsRequired();
            e.Property(x => x.ProcessedBy).HasColumnName("processed_by").IsRequired();
            e.Property(x => x.RefundAmount).HasColumnName("refund_amount").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.RefundMethod).HasColumnName("refund_method").HasConversion<string>().IsRequired();
            e.Property(x => x.Reason).HasColumnName("reason").HasDefaultValue("").IsRequired();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("datetime('now', 'localtime')").IsRequired();

            e.HasOne(x => x.Order).WithMany(o => o.Returns).HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Processor).WithMany().HasForeignKey(x => x.ProcessedBy).OnDelete(DeleteBehavior.Restrict);

            e.HasIndex(x => x.ReturnCode).IsUnique().HasDatabaseName("idx_order_returns_code");
            e.HasIndex(x => x.OrderId).HasDatabaseName("idx_order_returns_order");
        });

        modelBuilder.Entity<OrderReturnItem>(e =>
        {
            e.ToTable("order_return_items", t =>
            {
                t.HasCheckConstraint("CK_order_return_items_qty", "return_qty > 0");
                t.HasCheckConstraint("CK_order_return_items_price", "unit_price >= 0");
                t.HasCheckConstraint("CK_order_return_items_refund", "line_refund >= 0");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.OrderReturnId).HasColumnName("order_return_id").IsRequired();
            e.Property(x => x.OrderItemId).HasColumnName("order_item_id").IsRequired();
            e.Property(x => x.ProductId).HasColumnName("product_id").IsRequired();
            e.Property(x => x.ProductName).HasColumnName("product_name").IsRequired();
            e.Property(x => x.ReturnQty).HasColumnName("return_qty").HasConversion(qtyConverter).IsRequired();
            e.Property(x => x.UnitPrice).HasColumnName("unit_price").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.LineRefund).HasColumnName("line_refund").HasConversion(vndConverter).IsRequired();

            e.HasOne(x => x.OrderReturn).WithMany(r => r.Items).HasForeignKey(x => x.OrderReturnId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.OrderItem).WithMany().HasForeignKey(x => x.OrderItemId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PointTransaction>(e =>
        {
            e.ToTable("point_transactions", t =>
            {
                t.HasCheckConstraint("CK_point_tx_type", "type IN ('EARN', 'REDEEM', 'REFUND_EARN', 'REFUND_REDEEM')");
                t.HasCheckConstraint("CK_point_tx_balance", "balance_after >= 0");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.CustomerId).HasColumnName("customer_id").IsRequired();
            e.Property(x => x.OrderId).HasColumnName("order_id");
            e.Property(x => x.OrderReturnId).HasColumnName("order_return_id");
            e.Property(x => x.PointsDelta).HasColumnName("points_delta").IsRequired();
            e.Property(x => x.BalanceAfter).HasColumnName("balance_after").IsRequired();
            e.Property(x => x.Type).HasColumnName("type").HasConversion<string>().IsRequired();
            e.Property(x => x.Note).HasColumnName("note").HasDefaultValue("").IsRequired();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("datetime('now', 'localtime')").IsRequired();

            e.HasOne(x => x.Customer).WithMany(c => c.PointTransactions).HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.OrderReturn).WithMany().HasForeignKey(x => x.OrderReturnId).OnDelete(DeleteBehavior.SetNull);

            e.HasIndex(x => x.CustomerId).HasDatabaseName("idx_point_transactions_customer");
        });

        modelBuilder.Entity<PurchaseOrder>(e =>
        {
            e.ToTable("purchase_orders", t =>
            {
                t.HasCheckConstraint("CK_purchase_orders_status", "status IN ('DRAFT', 'APPROVED', 'RECEIVED', 'CANCELLED')");
                t.HasCheckConstraint("CK_purchase_orders_total", "total_estimated_amount >= 0");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.OrderCode).HasColumnName("order_code").IsRequired();
            e.Property(x => x.SupplierId).HasColumnName("supplier_id");
            e.Property(x => x.SupplierName).HasColumnName("supplier_name").IsRequired();
            e.Property(x => x.ExpectedDeliveryDate).HasColumnName("expected_delivery_date");
            e.Property(x => x.Note).HasColumnName("note").HasDefaultValue("").IsRequired();
            e.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasDefaultValue(PurchaseOrderStatus.DRAFT).IsRequired();
            e.Property(x => x.TotalEstimatedAmount).HasColumnName("total_estimated_amount").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("datetime('now', 'localtime')").IsRequired();

            e.HasOne(x => x.Creator).WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.OrderCode).IsUnique().HasDatabaseName("idx_purchase_orders_code");
        });

        modelBuilder.Entity<PurchaseOrderItem>(e =>
        {
            e.ToTable("purchase_order_items", t =>
            {
                t.HasCheckConstraint("CK_po_items_qty", "ordered_qty > 0");
                t.HasCheckConstraint("CK_po_items_cost", "estimated_unit_cost >= 0");
                t.HasCheckConstraint("CK_po_items_total", "line_total >= 0");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.PurchaseOrderId).HasColumnName("purchase_order_id").IsRequired();
            e.Property(x => x.ProductId).HasColumnName("product_id").IsRequired();
            e.Property(x => x.ProductName).HasColumnName("product_name").IsRequired();
            e.Property(x => x.Sku).HasColumnName("sku").IsRequired();
            e.Property(x => x.Unit).HasColumnName("unit").IsRequired();
            e.Property(x => x.OrderedQty).HasColumnName("ordered_qty").HasConversion(qtyConverter).IsRequired();
            e.Property(x => x.EstimatedUnitCost).HasColumnName("estimated_unit_cost").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.LineTotal).HasColumnName("line_total").HasConversion(vndConverter).IsRequired();

            e.HasOne(x => x.PurchaseOrder).WithMany(po => po.Items).HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);

            e.HasIndex(x => x.PurchaseOrderId).HasDatabaseName("idx_purchase_order_items_po");
        });

        modelBuilder.Entity<StockReceipt>(e =>
        {
            e.ToTable("stock_receipts", t =>
            {
                t.HasCheckConstraint("CK_stock_receipts_total_cost", "total_cost >= 0");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.ReceiptCode).HasColumnName("receipt_code").IsRequired();
            e.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired();
            e.Property(x => x.PurchaseOrderId).HasColumnName("purchase_order_id");
            e.Property(x => x.PurchaseOrderCode).HasColumnName("purchase_order_code");
            e.Property(x => x.SupplierId).HasColumnName("supplier_id");
            e.Property(x => x.SupplierName).HasColumnName("supplier_name").IsRequired();
            e.Property(x => x.TotalCost).HasColumnName("total_cost").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.Note).HasColumnName("note").HasDefaultValue("").IsRequired();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("datetime('now', 'localtime')").IsRequired();

            e.HasOne(x => x.Creator).WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.PurchaseOrder).WithMany().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.ReceiptCode).IsUnique();
        });

        modelBuilder.Entity<StockReceiptItem>(e =>
        {
            e.ToTable("stock_receipt_items", t =>
            {
                t.HasCheckConstraint("CK_stock_receipt_items_qty", "quantity > 0");
                t.HasCheckConstraint("CK_stock_receipt_items_cost", "unit_cost >= 0");
                t.HasCheckConstraint("CK_stock_receipt_items_total", "line_total >= 0");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.ReceiptId).HasColumnName("receipt_id").IsRequired();
            e.Property(x => x.ProductId).HasColumnName("product_id").IsRequired();
            e.Property(x => x.Quantity).HasColumnName("quantity").HasConversion(qtyConverter).IsRequired();
            e.Property(x => x.UnitCost).HasColumnName("unit_cost").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.LineTotal).HasColumnName("line_total").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.BatchCode).HasColumnName("batch_code");
            e.Property(x => x.ExpiryDate).HasColumnName("expiry_date").HasConversion(nullableDateOnlyConverter);

            e.HasOne(x => x.Receipt).WithMany(r => r.Items).HasForeignKey(x => x.ReceiptId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);

            e.HasIndex(x => x.ReceiptId).HasDatabaseName("idx_receipt_items_receipt");
        });

        modelBuilder.Entity<StockCheck>(e =>
        {
            e.ToTable("stock_checks");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.CheckCode).HasColumnName("check_code").IsRequired();
            e.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired();
            e.Property(x => x.Note).HasColumnName("note").HasDefaultValue("").IsRequired();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("datetime('now', 'localtime')").IsRequired();

            e.HasOne(x => x.Creator).WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.CheckCode).IsUnique();
        });

        modelBuilder.Entity<StockCheckItem>(e =>
        {
            e.ToTable("stock_check_items", t =>
            {
                t.HasCheckConstraint("CK_stock_check_items_sys", "system_qty >= 0");
                t.HasCheckConstraint("CK_stock_check_items_act", "actual_qty >= 0");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.CheckId).HasColumnName("check_id").IsRequired();
            e.Property(x => x.ProductId).HasColumnName("product_id").IsRequired();
            e.Property(x => x.SystemQty).HasColumnName("system_qty").HasConversion(qtyConverter).IsRequired();
            e.Property(x => x.ActualQty).HasColumnName("actual_qty").HasConversion(qtyConverter).IsRequired();
            e.Property(x => x.DiffQty).HasColumnName("diff_qty").HasConversion(qtyConverter).IsRequired();
            e.Property(x => x.Reason).HasColumnName("reason").HasDefaultValue("").IsRequired();

            e.HasOne(x => x.Check).WithMany(c => c.Items).HasForeignKey(x => x.CheckId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);

            e.HasIndex(x => x.CheckId).HasDatabaseName("idx_check_items_check");
        });

        modelBuilder.Entity<StockIssue>(e =>
        {
            e.ToTable("stock_issues", t =>
            {
                t.HasCheckConstraint("CK_stock_issues_type", "issue_type IN ('EXPIRED', 'DAMAGED', 'RETURN_SUPPLIER', 'INTERNAL')");
                t.HasCheckConstraint("CK_stock_issues_total_cost", "total_cost >= 0");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.IssueCode).HasColumnName("issue_code").IsRequired();
            e.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired();
            e.Property(x => x.IssueType).HasColumnName("issue_type").HasConversion<string>().IsRequired();
            e.Property(x => x.SupplierId).HasColumnName("supplier_id");
            e.Property(x => x.SupplierName).HasColumnName("supplier_name");
            e.Property(x => x.TotalCost).HasColumnName("total_cost").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.Note).HasColumnName("note").HasDefaultValue("").IsRequired();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("datetime('now', 'localtime')").IsRequired();

            e.HasOne(x => x.Creator).WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.IssueCode).IsUnique();
        });

        modelBuilder.Entity<StockIssueItem>(e =>
        {
            e.ToTable("stock_issue_items", t =>
            {
                t.HasCheckConstraint("CK_stock_issue_items_qty", "quantity > 0");
                t.HasCheckConstraint("CK_stock_issue_items_cost", "unit_cost >= 0");
                t.HasCheckConstraint("CK_stock_issue_items_total", "line_total >= 0");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.IssueId).HasColumnName("issue_id").IsRequired();
            e.Property(x => x.ProductId).HasColumnName("product_id").IsRequired();
            e.Property(x => x.Quantity).HasColumnName("quantity").HasConversion(qtyConverter).IsRequired();
            e.Property(x => x.UnitCost).HasColumnName("unit_cost").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.LineTotal).HasColumnName("line_total").HasConversion(vndConverter).IsRequired();
            e.Property(x => x.Reason).HasColumnName("reason");

            e.HasOne(x => x.Issue).WithMany(i => i.Items).HasForeignKey(x => x.IssueId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);

            e.HasIndex(x => x.IssueId).HasDatabaseName("idx_issue_items_issue");
        });

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.ToTable("audit_logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.Username).HasColumnName("username").IsRequired();
            e.Property(x => x.Action).HasColumnName("action").IsRequired();
            e.Property(x => x.EntityType).HasColumnName("entity_type").IsRequired();
            e.Property(x => x.EntityId).HasColumnName("entity_id").IsRequired();
            e.Property(x => x.Details).HasColumnName("details").HasDefaultValue("").IsRequired();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("datetime('now', 'localtime')").IsRequired();

            e.HasIndex(x => new { x.CreatedAt, x.Action }).HasDatabaseName("idx_audit_logs_created_action");
        });
    }
}
