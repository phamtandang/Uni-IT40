using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Core.Data;

public sealed record SeedStats(
    bool Seeded,
    int Users,
    int Categories,
    int Products,
    int Customers,
    int Orders,
    int Receipts);

public static class DatabaseSeeder
{
    public static SeedStats Seed(MiniMartDbContext db)
    {
        EnsureDefaultStoreSetting(db);

        if (db.Users.Any())
        {
            return new SeedStats(
                Seeded: false,
                Users: db.Users.Count(),
                Categories: db.Categories.Count(),
                Products: db.Products.Count(),
                Customers: db.Customers.Count(),
                Orders: db.Orders.Count(),
                Receipts: db.StockReceipts.Count());
        }

        var now = VietnamClock.Now;
        var nowText = VietnamClock.NowTimestamp;
        var todayCode = VietnamClock.TodayCodePart;

        var admin = new User
        {
            Username = "admin",
            PasswordHash = PasswordHasher.HashPassword("admin123"),
            FullName = "Nguyễn Minh Khang (Chủ hộ KD)",
            Role = UserRole.ADMIN,
            Status = UserStatus.ACTIVE,
            IsActive = true,
            FailedLoginCount = 0,
            MustChangePassword = false,
            LastLoginAt = nowText,
            CreatedAt = nowText
        };
        var cashier = new User
        {
            Username = "thungan1",
            PasswordHash = PasswordHasher.HashPassword("123456"),
            FullName = "Trần Thu Hà (Thu ngân)",
            Role = UserRole.CASHIER,
            Status = UserStatus.ACTIVE,
            IsActive = true,
            FailedLoginCount = 0,
            MustChangePassword = false,
            LastLoginAt = nowText,
            CreatedAt = nowText
        };
        var warehouse = new User
        {
            Username = "thukho1",
            PasswordHash = PasswordHasher.HashPassword("123456"),
            FullName = "Lê Hoàng Nam (Thủ kho)",
            Role = UserRole.WAREHOUSE,
            Status = UserStatus.ACTIVE,
            IsActive = true,
            FailedLoginCount = 0,
            MustChangePassword = false,
            LastLoginAt = nowText,
            CreatedAt = nowText
        };
        var lockedCashier = new User
        {
            Username = "thungan2",
            PasswordHash = PasswordHasher.HashPassword("123456"),
            FullName = "Phạm Thị Mai (Thu ngân ca chiều)",
            Role = UserRole.CASHIER,
            Status = UserStatus.LOCKED,
            IsActive = false,
            FailedLoginCount = 5,
            MustChangePassword = false,
            CreatedAt = nowText
        };
        var pendingWarehouse = new User
        {
            Username = "thukho2",
            PasswordHash = PasswordHasher.HashPassword("123456"),
            FullName = "Đỗ Văn Hùng (Thủ kho thử việc)",
            Role = UserRole.WAREHOUSE,
            Status = UserStatus.PENDING,
            IsActive = false,
            FailedLoginCount = 0,
            MustChangePassword = true,
            CreatedAt = nowText
        };
        User[] users = [admin, cashier, warehouse, lockedCashier, pendingWarehouse];
        db.Users.AddRange(users);
        db.SaveChanges();

        foreach (var u in users)
        {
            var defaults = RaciPolicy.GetDefaultMatrix(u.Role);
            foreach (var (fn, level) in defaults)
            {
                db.UserFunctionRacis.Add(new UserFunctionRaci
                {
                    UserId = u.Id,
                    FunctionCode = fn,
                    RaciLevel = level,
                    UpdatedAt = nowText
                });
            }
        }
        db.SaveChanges();

        // 3 Nhà cung cấp mẫu
        var suppliers = new[]
        {
            new Supplier
            {
                Code = "NCC001",
                Name = "Công ty Phân phối FMCG Đà Nẵng",
                Phone = "0905111222",
                Address = "128 Nguyễn Hữu Thọ, Hải Châu, Đà Nẵng",
                TaxCode = "0401234567",
                Note = "Nhà phân phối chính đồ uống, mì gói, gia vị",
                IsActive = true,
                CreatedAt = nowText
            },
            new Supplier
            {
                Code = "NCC002",
                Name = "Đại lý Sữa & Thực phẩm Miền Trung",
                Phone = "0905333444",
                Address = "56 Cách Mạng Tháng 8, Cẩm Lệ, Đà Nẵng",
                TaxCode = "0407654321",
                Note = "Chuyên sữa tươi TH, Vinamilk, sữa chua giao hàng lạnh mỗi ngày",
                IsActive = true,
                CreatedAt = nowText
            },
            new Supplier
            {
                Code = "NCC003",
                Name = "NPP Bánh kẹo & Hóa mỹ phẩm Hòa Cường",
                Phone = "0905666777",
                Address = "210 Xô Viết Nghệ Tĩnh, Hải Châu, Đà Nẵng",
                TaxCode = "0409876543",
                Note = "Phân phối Oreo, ChocoPie, OMO, P/S, khăn giấy",
                IsActive = true,
                CreatedAt = nowText
            }
        };
        db.Suppliers.AddRange(suppliers);
        db.SaveChanges();

        var catList = new[]
        {
            new Category { Name = "Đồ uống", Description = "Nước giải khát, nước suối, trà đóng chai, cà phê lon" },
            new Category { Name = "Sữa & Chế phẩm sữa", Description = "Sữa tươi tiệt trùng, sữa chua, sữa đặc" },
            new Category { Name = "Thực phẩm khô", Description = "Mì ăn liền, gạo đóng túi, gia vị, dầu ăn" },
            new Category { Name = "Bánh kẹo", Description = "Bánh quy, snack, kẹo các loại" },
            new Category { Name = "Hóa mỹ phẩm", Description = "Dầu gội, sữa tắm, nước giặt, kem đánh răng" },
            new Category { Name = "Gia dụng thiết yếu", Description = "Giấy ăn, túi rác, màng bọc thực phẩm" },
        };
        db.Categories.AddRange(catList);
        db.SaveChanges();

        var catByName = catList.ToDictionary(c => c.Name, c => c.Id);

        Product P(string cat, string sku, string barcode, string name, string unit, decimal cost, decimal sale, decimal stock, decimal minStock) =>
            new()
            {
                CategoryId = catByName[cat],
                Sku = sku,
                Barcode = barcode,
                Name = name,
                Unit = unit,
                CostPrice = cost,
                SalePrice = sale,
                StockQty = stock,
                MinStock = minStock,
                IsActive = true,
                CreatedAt = nowText
            };

        var products = new[]
        {
            P("Đồ uống", "DU001", "8935049500112", "Nước khoáng Lavie 500ml", "Chai", 3500, 5000, 120, 20),
            P("Đồ uống", "DU002", "8935049500228", "Trà xanh Không Độ 455ml", "Chai", 7500, 10000, 65, 15),
            P("Đồ uống", "DU003", "8934588012119", "Coca-Cola Lon 320ml", "Lon", 8000, 11000, 80, 15),
            P("Đồ uống", "DU004", "8935001711223", "Cà phê sữa Highlands Lon 235ml", "Lon", 10500, 14000, 8, 10),
            P("Sữa & Chế phẩm sữa", "SU001", "8935217400115", "Sữa tươi TH True Milk ít đường 1L", "Hộp", 28000, 35000, 42, 10),
            P("Sữa & Chế phẩm sữa", "SU002", "8934673101122", "Lốc 4 hộp Sữa Vinamilk 180ml", "Lốc", 24000, 30000, 30, 8),
            P("Sữa & Chế phẩm sữa", "SU003", "8934673500441", "Sữa chua có đường Vinamilk (4 hộp)", "Lốc", 20000, 26000, 4, 8),
            P("Thực phẩm khô", "TP001", "8934563138165", "Mì Hảo Hảo Tôm chua cay 75g", "Gói", 3500, 4500, 200, 30),
            P("Thực phẩm khô", "TP002", "8936010530117", "Gạo ST25 túi 5kg", "Túi", 145000, 175000, 18, 5),
            P("Thực phẩm khô", "TP003", "8934988010123", "Dầu ăn Neptune Light 1L", "Chai", 46000, 56000, 25, 6),
            P("Thực phẩm khô", "TP004", "8934822101114", "Nước mắm Nam Ngư 750ml", "Chai", 32000, 41000, 22, 6),
            P("Bánh kẹo", "BK001", "8934680011234", "Bánh Oreo Vani 120g", "Gói", 14000, 19000, 36, 10),
            P("Bánh kẹo", "BK002", "8935006500118", "Snack khoai tây Oishi 42g", "Gói", 5500, 8000, 55, 12),
            P("Bánh kẹo", "BK003", "8934680099119", "Bánh ChocoPie Orion hộp 12 cái", "Hộp", 44000, 55000, 3, 6),
            P("Hóa mỹ phẩm", "HM001", "8934868112233", "Kem đánh răng P/S Bảo vệ 123 180g", "Tuýp", 26000, 34000, 28, 8),
            P("Hóa mỹ phẩm", "HM002", "8934868155447", "Dầu gội Clear Bạc Hà 630g", "Chai", 135000, 168000, 12, 5),
            P("Hóa mỹ phẩm", "HM003", "8934868199001", "Nước giặt OMO Matic túi 3.6kg", "Túi", 148000, 185000, 14, 4),
            P("Gia dụng thiết yếu", "GD001", "8936036020112", "Khăn giấy rút Bless You 250 tờ", "Hộp", 15000, 21000, 40, 10),
            P("Gia dụng thiết yếu", "GD002", "8936036020556", "Cuộn túi đựng rác tự hủy (3 cuộn)", "Lốc", 18000, 25000, 5, 8),
        };
        db.Products.AddRange(products);
        db.SaveChanges();

        var prodBySku = products.ToDictionary(p => p.Sku);

        // Đơn vị quy đổi mẫu (Thùng 24 chai, Thùng 30 gói)
        db.ProductUnits.AddRange(
            new ProductUnit
            {
                ProductId = prodBySku["DU001"].Id,
                UnitName = "Thùng (24 chai)",
                ConversionFactor = 24m,
                UnitBarcode = "8935049500112-TH24",
                UnitSalePrice = 112_000m
            },
            new ProductUnit
            {
                ProductId = prodBySku["DU002"].Id,
                UnitName = "Thùng (24 chai)",
                ConversionFactor = 24m,
                UnitBarcode = "8935049500228-TH24",
                UnitSalePrice = 228_000m
            },
            new ProductUnit
            {
                ProductId = prodBySku["TP001"].Id,
                UnitName = "Thùng (30 gói)",
                ConversionFactor = 30m,
                UnitBarcode = "8934563138165-TH30",
                UnitSalePrice = 128_000m
            });
        db.SaveChanges();

        var customers = new[]
        {
            new Customer { Name = "Phạm Quỳnh Trang", Phone = "0912345678", Points = 35, CreatedAt = nowText },
            new Customer { Name = "Nguyễn Đức Mạnh", Phone = "0987654321", Points = 120, CreatedAt = nowText },
            new Customer { Name = "Hoàng Thị Lan", Phone = "0904112233", Points = 18, CreatedAt = nowText },
            new Customer { Name = "Vũ Minh Tuấn", Phone = "0936556677", Points = 52, CreatedAt = nowText },
        };
        db.Customers.AddRange(customers);
        db.SaveChanges();

        // Đơn đặt / đề nghị nhập hàng mẫu (BM02)
        var su003Seed = prodBySku["SU003"];
        var bk003Seed = prodBySku["BK003"];
        var samplePo = new PurchaseOrder
        {
            OrderCode = $"DN{todayCode}-0001",
            SupplierId = suppliers[1].Id,
            SupplierName = suppliers[1].Name,
            ExpectedDeliveryDate = now.AddDays(2).ToString("yyyy-MM-dd"),
            Note = "Đề nghị nhập bổ sung nhóm sữa chua và bánh ChocoPie dưới ngưỡng tồn tối thiểu",
            Status = PurchaseOrderStatus.APPROVED,
            TotalEstimatedAmount = 12 * su003Seed.CostPrice + 10 * bk003Seed.CostPrice,
            CreatedBy = warehouse.Id,
            CreatedAt = nowText,
            Items =
            [
                new PurchaseOrderItem
                {
                    ProductId = su003Seed.Id,
                    ProductName = su003Seed.Name,
                    Sku = su003Seed.Sku,
                    Unit = su003Seed.Unit,
                    OrderedQty = 12,
                    EstimatedUnitCost = su003Seed.CostPrice,
                    LineTotal = 12 * su003Seed.CostPrice
                },
                new PurchaseOrderItem
                {
                    ProductId = bk003Seed.Id,
                    ProductName = bk003Seed.Name,
                    Sku = bk003Seed.Sku,
                    Unit = bk003Seed.Unit,
                    OrderedQty = 10,
                    EstimatedUnitCost = bk003Seed.CostPrice,
                    LineTotal = 10 * bk003Seed.CostPrice
                }
            ]
        };
        db.PurchaseOrders.Add(samplePo);

        // Phiếu nhập kho mẫu (BM03) kèm lô & HSD
        var receipt = new StockReceipt
        {
            ReceiptCode = $"PN{todayCode}-0001",
            CreatedBy = warehouse.Id,
            SupplierId = suppliers[0].Id,
            SupplierName = suppliers[0].Name,
            TotalCost = 48 * 3500m + 60 * 3500m,
            Note = "Nhập bổ sung hàng đầu tuần",
            CreatedAt = nowText,
            Items =
            [
                new StockReceiptItem
                {
                    ProductId = prodBySku["DU001"].Id,
                    Quantity = 48,
                    UnitCost = 3500m,
                    LineTotal = 48 * 3500m,
                    BatchCode = $"LO-DU001-{todayCode}",
                    ExpiryDate = now.Date.AddDays(180)
                },
                new StockReceiptItem
                {
                    ProductId = prodBySku["TP001"].Id,
                    Quantity = 60,
                    UnitCost = 3500m,
                    LineTotal = 60 * 3500m,
                    BatchCode = $"LO-TP001-{todayCode}",
                    ExpiryDate = now.Date.AddDays(120)
                },
            ]
        };
        db.StockReceipts.Add(receipt);
        db.SaveChanges();

        // Lô hàng FEFO mẫu (gồm 1 lô sữa chua cận date 12 ngày để hiển thị cảnh báo FEFO ngay trên Dashboard!)
        db.ProductBatches.AddRange(
            new ProductBatch
            {
                ProductId = prodBySku["SU003"].Id,
                BatchCode = $"LO-SU003-FEFO",
                ExpiryDate = now.Date.AddDays(12),
                InitialQty = 12m,
                RemainingQty = 4m,
                UnitCost = prodBySku["SU003"].CostPrice,
                ReceivedAt = nowText
            },
            new ProductBatch
            {
                ProductId = prodBySku["SU001"].Id,
                BatchCode = $"LO-SU001-FEFO",
                ExpiryDate = now.Date.AddDays(22),
                InitialQty = 42m,
                RemainingQty = 42m,
                UnitCost = prodBySku["SU001"].CostPrice,
                ReceivedAt = nowText
            },
            new ProductBatch
            {
                ProductId = prodBySku["DU001"].Id,
                BatchCode = $"LO-DU001-{todayCode}",
                ExpiryDate = now.Date.AddDays(180),
                InitialQty = 120m,
                RemainingQty = 120m,
                UnitCost = prodBySku["DU001"].CostPrice,
                StockReceiptId = receipt.Id,
                ReceivedAt = nowText
            },
            new ProductBatch
            {
                ProductId = prodBySku["TP001"].Id,
                BatchCode = $"LO-TP001-{todayCode}",
                ExpiryDate = now.Date.AddDays(120),
                InitialQty = 200m,
                RemainingQty = 200m,
                UnitCost = prodBySku["TP001"].CostPrice,
                StockReceiptId = receipt.Id,
                ReceivedAt = nowText
            });

        // 1 ca thu ngân đã chốt mẫu (hôm qua)
        var yesterday = now.AddDays(-1);
        var closedShift = new CashShift
        {
            ShiftCode = $"CA-{yesterday:yyyyMMdd}-01",
            OpenedBy = cashier.Id,
            OpenedAt = yesterday.Date.AddHours(7).ToString("yyyy-MM-dd HH:mm:ss"),
            OpeningCash = 1_000_000m,
            ClosedBy = cashier.Id,
            ClosedAt = yesterday.Date.AddHours(15),
            TotalCashSales = 1_450_000m,
            TotalNonCashSales = 980_000m,
            TotalCashRefunds = 0m,
            ExpectedCash = 2_450_000m,
            ActualCash = 2_450_000m,
            VarianceCash = 0m,
            OrderCount = 18,
            Note = "Ca sáng hôm qua — két tiền khớp 100%",
            Status = ShiftStatus.CLOSED
        };
        db.CashShifts.Add(closedShift);

        // 3 hóa đơn mẫu hôm nay (BM01)
        var o1Subtotal = 2 * prodBySku["SU001"].SalePrice + prodBySku["BK001"].SalePrice + 3 * prodBySku["DU002"].SalePrice;
        var o1Points = (int)Math.Floor(o1Subtotal / 10_000m);
        var o1 = new Order
        {
            OrderCode = $"HD{todayCode}-0001",
            CashierId = cashier.Id,
            CustomerId = customers[0].Id,
            Subtotal = o1Subtotal,
            DiscountAmount = 0m,
            TaxAmount = 0m,
            TotalAmount = o1Subtotal,
            PaymentMethod = PaymentMethod.CASH,
            AmountPaid = 150000m,
            ChangeAmount = 150000m - o1Subtotal,
            Status = OrderStatus.COMPLETED,
            PointsEarned = o1Points,
            Note = "Khách quen thanh toán tiền mặt",
            CreatedAt = nowText,
            Items =
            [
                new OrderItem { ProductId = prodBySku["SU001"].Id, ProductName = prodBySku["SU001"].Name, UnitName = prodBySku["SU001"].Unit, ConversionFactor = 1m, Quantity = 2, UnitPrice = prodBySku["SU001"].SalePrice, UnitCost = prodBySku["SU001"].CostPrice, LineTotal = 2 * prodBySku["SU001"].SalePrice },
                new OrderItem { ProductId = prodBySku["BK001"].Id, ProductName = prodBySku["BK001"].Name, UnitName = prodBySku["BK001"].Unit, ConversionFactor = 1m, Quantity = 1, UnitPrice = prodBySku["BK001"].SalePrice, UnitCost = prodBySku["BK001"].CostPrice, LineTotal = prodBySku["BK001"].SalePrice },
                new OrderItem { ProductId = prodBySku["DU002"].Id, ProductName = prodBySku["DU002"].Name, UnitName = prodBySku["DU002"].Unit, ConversionFactor = 1m, Quantity = 3, UnitPrice = prodBySku["DU002"].SalePrice, UnitCost = prodBySku["DU002"].CostPrice, LineTotal = 3 * prodBySku["DU002"].SalePrice },
            ]
        };

        var o2Subtotal = prodBySku["TP002"].SalePrice + prodBySku["TP003"].SalePrice;
        var o2Discount = 10000m;
        var o2Total = o2Subtotal - o2Discount;
        var o2Points = (int)Math.Floor(o2Total / 10_000m);
        var o2 = new Order
        {
            OrderCode = $"HD{todayCode}-0002",
            CashierId = admin.Id,
            CustomerId = customers[1].Id,
            Subtotal = o2Subtotal,
            DiscountAmount = o2Discount,
            TaxAmount = 0m,
            TotalAmount = o2Total,
            PaymentMethod = PaymentMethod.TRANSFER,
            AmountPaid = o2Total,
            ChangeAmount = 0m,
            Status = OrderStatus.COMPLETED,
            PointsEarned = o2Points,
            Note = "Khách chuyển khoản QR ngân hàng",
            CreatedAt = nowText,
            Items =
            [
                new OrderItem { ProductId = prodBySku["TP002"].Id, ProductName = prodBySku["TP002"].Name, UnitName = prodBySku["TP002"].Unit, ConversionFactor = 1m, Quantity = 1, UnitPrice = prodBySku["TP002"].SalePrice, UnitCost = prodBySku["TP002"].CostPrice, LineTotal = prodBySku["TP002"].SalePrice },
                new OrderItem { ProductId = prodBySku["TP003"].Id, ProductName = prodBySku["TP003"].Name, UnitName = prodBySku["TP003"].Unit, ConversionFactor = 1m, Quantity = 1, UnitPrice = prodBySku["TP003"].SalePrice, UnitCost = prodBySku["TP003"].CostPrice, LineTotal = prodBySku["TP003"].SalePrice },
            ]
        };

        var o3Subtotal = prodBySku["HM001"].SalePrice + 2 * prodBySku["GD001"].SalePrice;
        var o3Points = (int)Math.Floor(o3Subtotal / 10_000m);
        var o3 = new Order
        {
            OrderCode = $"HD{todayCode}-0003",
            CashierId = cashier.Id,
            CustomerId = customers[2].Id,
            Subtotal = o3Subtotal,
            DiscountAmount = 0m,
            TaxAmount = 0m,
            TotalAmount = o3Subtotal,
            PaymentMethod = PaymentMethod.MOMO,
            AmountPaid = o3Subtotal,
            ChangeAmount = 0m,
            Status = OrderStatus.COMPLETED,
            PointsEarned = o3Points,
            Note = "Thanh toán qua QR Ví MoMo",
            CreatedAt = nowText,
            Items =
            [
                new OrderItem { ProductId = prodBySku["HM001"].Id, ProductName = prodBySku["HM001"].Name, UnitName = prodBySku["HM001"].Unit, ConversionFactor = 1m, Quantity = 1, UnitPrice = prodBySku["HM001"].SalePrice, UnitCost = prodBySku["HM001"].CostPrice, LineTotal = prodBySku["HM001"].SalePrice },
                new OrderItem { ProductId = prodBySku["GD001"].Id, ProductName = prodBySku["GD001"].Name, UnitName = prodBySku["GD001"].Unit, ConversionFactor = 1m, Quantity = 2, UnitPrice = prodBySku["GD001"].SalePrice, UnitCost = prodBySku["GD001"].CostPrice, LineTotal = 2 * prodBySku["GD001"].SalePrice },
            ]
        };
        db.Orders.AddRange(o1, o2, o3);
        db.SaveChanges();

        // Lịch sử điểm tích lũy mẫu
        db.PointTransactions.AddRange(
            new PointTransaction
            {
                CustomerId = customers[0].Id,
                OrderId = o1.Id,
                PointsDelta = o1Points,
                BalanceAfter = customers[0].Points,
                Type = PointTransactionType.EARN,
                Note = $"Tích điểm từ hóa đơn {o1.OrderCode}",
                CreatedAt = nowText
            },
            new PointTransaction
            {
                CustomerId = customers[1].Id,
                OrderId = o2.Id,
                PointsDelta = o2Points,
                BalanceAfter = customers[1].Points,
                Type = PointTransactionType.EARN,
                Note = $"Tích điểm từ hóa đơn {o2.OrderCode}",
                CreatedAt = nowText
            },
            new PointTransaction
            {
                CustomerId = customers[2].Id,
                OrderId = o3.Id,
                PointsDelta = o3Points,
                BalanceAfter = customers[2].Points,
                Type = PointTransactionType.EARN,
                Note = $"Tích điểm từ hóa đơn {o3.OrderCode}",
                CreatedAt = nowText
            });

        // Phiếu kiểm kho mẫu (BM04)
        var check = new StockCheck
        {
            CheckCode = $"KK{todayCode}-0001",
            CreatedBy = admin.Id,
            Note = "Kiểm kê định kỳ quầy đồ uống và bánh kẹo",
            CreatedAt = nowText,
            Items =
            [
                new StockCheckItem
                {
                    ProductId = prodBySku["DU004"].Id,
                    SystemQty = 9,
                    ActualQty = 8,
                    DiffQty = -1,
                    Reason = "1 lon móp vỏ đã kiểm kê lệch"
                }
            ]
        };
        db.StockChecks.Add(check);

        // Phiếu xuất hàng mẫu (BM05)
        var su003 = prodBySku["SU003"];
        var issue = new StockIssue
        {
            IssueCode = $"PX{todayCode}-0001",
            CreatedBy = warehouse.Id,
            IssueType = StockIssueType.EXPIRED,
            TotalCost = su003.CostPrice,
            Note = "Xuất hủy 1 lốc sữa chua cận hạn",
            CreatedAt = nowText,
            Items =
            [
                new StockIssueItem
                {
                    ProductId = su003.Id,
                    Quantity = 1,
                    UnitCost = su003.CostPrice,
                    LineTotal = su003.CostPrice,
                    Reason = "Cận hạn sử dụng 2 ngày"
                }
            ]
        };
        db.StockIssues.Add(issue);

        // Nhật ký kiểm toán mẫu
        db.AuditLogs.AddRange(
            new AuditLog
            {
                UserId = admin.Id,
                Username = admin.Username,
                Action = "STOCK_CHECK",
                EntityType = "StockCheck",
                EntityId = check.CheckCode,
                Details = "Duyệt cân bằng phiếu kiểm kho định kỳ (DU004: 9 -> 8)",
                CreatedAt = nowText
            },
            new AuditLog
            {
                UserId = cashier.Id,
                Username = cashier.Username,
                Action = "SHIFT_CLOSE",
                EntityType = "CashShift",
                EntityId = closedShift.ShiftCode,
                Details = "Chốt ca sáng hôm qua: Kỳ vọng 2.450.000 đ · Thực kiểm 2.450.000 đ · Chênh lệch 0 đ",
                CreatedAt = yesterday.Date.AddHours(15).ToString("yyyy-MM-dd HH:mm:ss")
            });

        db.SaveChanges();

        return new SeedStats(
            Seeded: true,
            Users: users.Length,
            Categories: catList.Length,
            Products: products.Length,
            Customers: customers.Length,
            Orders: 3,
            Receipts: 1);
    }

    public static StoreSetting CreateDefaultStoreSetting()
    {
        var def = StoreConfig.Default;
        var pay = def.PaymentAccounts;
        return new StoreSetting
        {
            Id = 1,
            StoreName = def.Name,
            BusinessType = def.BusinessType,
            Address = def.Address,
            Hotline = def.Hotline,
            BankName = pay.BankName,
            BankCode = pay.BankCode,
            BankBin = pay.BankBin,
            BankAccount = pay.BankAccount,
            BankAccountName = pay.BankAccountName,
            MomoPhone = pay.MomoPhone,
            MomoName = pay.MomoName,
            UpdatedAt = VietnamClock.NowTimestamp
        };
    }

    private static void EnsureDefaultStoreSetting(MiniMartDbContext db)
    {
        if (!db.StoreSettings.Any(s => s.Id == 1))
        {
            db.StoreSettings.Add(CreateDefaultStoreSetting());
            db.SaveChanges();
        }
    }
}
