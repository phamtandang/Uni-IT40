# Đề tài Bài tập lớn số 8 (DeBTL 08) — MiniMartPOS

**Tên đề tài:** *“Phát triển phần mềm Quản lý bán hàng MiniMartPOS cho Hộ Kinh Doanh (HKD) 2K-MiniShop and Food theo Công nghệ Phần mềm”*  
**Học phần:** Nhập môn Công nghệ Phần mềm (Trường Đại học Mở Hà Nội — Khoa CNTT)  
**Lớp học phần:** `Lớp CDNVT621 - IT40`  
**Sinh viên thực hiện:** `Phạm Tấn Dăng — MSSV: 24C1002H3252` *(tự tổ chức kiểm chứng chéo hai vai trò `rAI` & `DT` theo chuẩn học phần)*  
**Đơn vị thực tế (O):** 2K-MiniShop and Food — Quy mô: Hộ Kinh Doanh (HKD) (48 Hồ Biểu Chánh, Hòa Cường, Đà Nẵng · ĐT: 0903456789)  
**Ngăn xếp công nghệ:** **C# (.NET 10) + Shared `MiniMartPOS.Presentation` MVVM + WPF (`Windows`) & Avalonia UI (`macOS/Linux/Windows`) + Entity Framework Core 10 (`IDbContextFactory`) + SQLite (`WAL` + `BEGIN IMMEDIATE` + `VACUUM INTO`) + `QRCoder` (VietQR EMVCo/NAPAS247 `CRC-16` & MoMo) + OWASP `PBKDF2-SHA256` (`600.000` vòng)**

---

## 1. Cấu trúc thư mục dự án

```text
Uni-IT40/
├── docs/                                        # Hồ sơ R > A > D > T, Báo cáo chuẩn mẫu và Biểu mẫu
│   ├── BAO-CAO-TONG-HOP-MINIMARTPOS.docx        # Báo cáo tổng hợp chuẩn Google Docs/Word (A4 in 2 mặt, lặp tiêu đề bảng, Phụ lục A–E)
│   ├── BAO-CAO-TONG-HOP-MINIMARTPOS.md          # Bản nguồn Markdown báo cáo tổng hợp 6 Chương + Phụ lục A–E
│   ├── scripts/build_report_docx.py             # Script Python sinh file .docx từ Markdown chuẩn mẫu
│   ├── scripts/render_forms_bm01_bm05.py        # Script Python kết xuất 5 ảnh mẫu chứng từ BM01–BM05
│   ├── 01-nghien-cuu-va-ke-hoach.md             # Mục 2.1.1 – 2.1.4 (Khảo sát, Phân công rAI/DT & Kế hoạch 8 tuần)
│   ├── 02-yeu-cau-va-phan-tich.md               # Pha R > A toàn hệ thống (FR01–07, NFR01–06, UC01–10, Domain Model 24 thực thể)
│   ├── 03-thiet-ke-he-thong.md                  # Pha D tổng quan & chỉ mục hồ sơ thiết kế
│   ├── 04-kiem-thu-va-chat-luong.md             # Pha T (Test Plan, RTM, TC01–TC71, 63/63 xUnit, ISO/IEC 25010:2011)
│   ├── thiet-ke/                                # Bộ hồ sơ thiết kế kiến trúc & biểu đồ chuyên sâu
│   │   ├── images/                              # 22 sơ đồ ByteByteGo 2x Retina (.png + .svg)
│   │   ├── screenshots/                         # 15 ảnh chụp Desktop App thật (.NET 10 Avalonia)
│   │   ├── scripts/                             # Script Python BBGCanvas & capture màn hình
│   │   ├── 01-kien-truc-va-trien-khai.md        # C4, 3-Tier Shared Presentation MVVM, Deployment LAN, ADR-01..04
│   │   ├── 02-component-va-module-diagram.md    # Component, Package Dependency (5 projects), Class Diagram
│   │   ├── 03-luong-xu-ly-va-trang-thai.md      # End-to-End Flow, DFD 0/1, 6 Sequence, 3 State Machines
│   │   ├── 04-thiet-ke-csdl-va-api.md           # ERD 24 bảng + 22 Indexes, ACID, 12 Core Services (57 phương thức) & RACI
│   │   ├── 05-thiet-ke-giao-dien-va-in-an.md    # Điều hướng WPF/Avalonia (9 Views), POS 7*:5*, QRCoder EMVCo, K80/A5 & HTML BM02–05 + S1-HKD
│   │   └── 06-mo-ta-nghiep-vu-screen-flow-va-man-hinh.md # Use Cases (UC01-UC10), Screen Flow S01–S12, RACI, 15 ảnh thật & HDSD
│   └── bieu-mau/
│       ├── images/                              # 5 ảnh mẫu chứng từ thực tế (BM01–BM05)
│       ├── BM01-hoa-don-thanh-toan-pos.md       # Hóa đơn thanh toán máy POS (kèm QR VietQR EMVCo & MoMo, không gồm thuế GTGT)
│       ├── BM02-don-nhap-hang.md                # Đơn đặt / đề nghị nhập hàng (lưu DB purchase_orders + NCC + SL thập phân + HTML/CSV)
│       ├── BM03-phieu-nhap-hang.md              # Phiếu nhập hàng (nhập kho theo lô HSD/FEFO, tham chiếu BM02 + giá vốn bình quân + HTML/CSV)
│       ├── BM04-phieu-kiem-kho.md               # Phiếu kiểm kho (SL thập phân, duyệt mức A + xuất HTML/CSV)
│       ├── BM05-phieu-xuat-hang.md              # Phiếu xuất hàng ngoài bán lẻ (trừ lô FEFO + NCC + lý do từng dòng + HTML/CSV)
│       ├── BM06-phieu-khao-sat-yeu-cau.md
│       └── BM07-bien-ban-nghiem-thu-kiem-thu.md
└── src/                                         # Mã nguồn C# .NET 10 (5 Projects — Pha I > T)
    ├── MiniMartPOS.sln                          # Visual Studio / .NET 10 Solution (5 projects)
    ├── data/                                    # Thư mục lưu tệp CSDL SQLite (minimart.db)
    ├── MiniMartPOS.Core/                        # Tầng Nghiệp vụ & Dữ liệu (net10.0)
    │   ├── Entities/                            # 24 thực thể EF Core 10 (SL decimal 3 chữ số) + 10 Enum
    │   ├── Data/                                # MiniMartDbContext (24 bảng, 22 indexes), PragmaInterceptor, Initializer, Seeder
    │   ├── Security/                            # OWASP PBKDF2-SHA256 (600.000 vòng) PasswordHasher, SessionContext, RaciPolicy, AppException
    │   ├── Config/                              # StoreConfig (2K-MiniShop and Food · HKD · 0903456789), QrPayloadBuilder (EMVCo CRC-16), VietnamClock
    │   ├── Export/                              # DocumentExportHelper (10 hàm xuất HTML/CSV: BM02–BM05 & Sổ S1-HKD TT 88/2021/TT-BTC)
    │   ├── DTOs/                                # Record DTOs & Request/Response contracts (decimal qty, FEFO, Shift, Return, Audit)
    │   └── Services/                            # 12 Services (57 phương thức): Auth, Category, Product, Customer, Order, Inventory, Report, StoreSettings, DatabaseBackup, CashShift, Supplier, AuditLog
    ├── MiniMartPOS.Presentation/                # Thư viện MVVM dùng chung giữa WPF & Avalonia (net10.0)
    │   ├── Abstractions/                        # IPlatformConfirmationService, IReceiptPrintAdapter
    │   └── ViewModels/                          # 12 Shared ViewModels (Login, ChangePassword, Main, Dashboard, Pos, Orders, Products, Customers, Inventory, Users, Shifts, SuppliersAudit)
    ├── MiniMartPOS.Wpf/                         # Ứng dụng Desktop WPF MVVM cho Windows (net10.0-windows)
    │   ├── Windows/                             # LoginWindow, MainWindow, ReceiptWindow, ChangePasswordWindow
    │   ├── Views/                               # 9 Views: Dashboard, Pos, Orders, Products, Customers, Inventory (5 Tab), Shifts, SuppliersAudit (2 Tab), Users (2 Tab)
    │   ├── ViewModels/                          # ReceiptViewModel đặc thù WPF (BitmapImage/FlowDocument) + Platform Adapters
    │   ├── Printing/                            # QrImageHelper (QRCoder), ReceiptDocumentBuilder (FlowDocument K80/A5)
    │   ├── Converters/                          # Frozen SolidColorBrush, VND currency, decimal & Vietnamese label converters
    │   └── Styles/                              # Theme.xaml (ModernTextBox có placeholder Tag)
    ├── MiniMartPOS.Desktop/                     # Ứng dụng Desktop Avalonia MVVM đa nền tảng (net10.0)
    │   ├── Windows/                             # LoginWindow, MainWindow, ReceiptWindow (live QRCoder + xuất PNG), ChangePasswordWindow
    │   ├── Views/                               # 9 màn hình nghiệp vụ thật kết nối Presentation + Core + SQLite (100% parity WPF)
    │   └── ViewModels/                          # ReceiptViewModel đặc thù Avalonia (Skia Bitmap .Dispose()) & --capture-screenshots (15 ảnh)
    └── MiniMartPOS.Tests/                       # Bộ kiểm thử tích hợp & ViewModel xUnit trên SQLite :memory: (net10.0 — 8 lớp, 63 tests)
```

---

## 2. Yêu cầu môi trường & Hướng dẫn chạy thực hành

- **Yêu cầu bắt buộc:** **.NET 10 SDK (`10.0.x`)**.
  - Để **chạy giao diện Desktop WPF (`MiniMartPOS.Wpf`)**: **Windows 10 / Windows 11**.
  - Để **chạy giao diện Desktop đa nền tảng (`MiniMartPOS.Desktop`)**, **biên dịch toàn bộ Solution (`EnableWindowsTargeting=true`)** và **chạy bộ kiểm thử tự động `MiniMartPOS.Tests`**: hỗ trợ trên cả **Windows, macOS (`osx-arm64`/`x64`) và Linux**.

### Bước 1: Khôi phục gói NuGet & Biên dịch toàn bộ Solution
```bash
cd src
dotnet restore MiniMartPOS.sln
dotnet build MiniMartPOS.sln --no-restore
```

### Bước 2: Chạy ứng dụng Desktop thật (`MiniMartPOS.Desktop` đa nền tảng hoặc `MiniMartPOS.Wpf` Windows)
```bash
cd src
# Chạy đa nền tảng (macOS / Linux / Windows) bằng Avalonia .NET 10
dotnet run --project MiniMartPOS.Desktop/MiniMartPOS.Desktop.csproj

# Hoặc chạy WPF thuần trên Windows 10/11
dotnet run --project MiniMartPOS.Wpf/MiniMartPOS.Wpf.csproj

# Xuất lại toàn bộ 15 ảnh chụp màn hình thật từ Desktop App
dotnet run --project MiniMartPOS.Desktop/MiniMartPOS.Desktop.csproj -- --capture-screenshots ../docs/thiet-ke/screenshots
```
*(Khi khởi động lần đầu, `DatabaseInitializer.Initialize()` tự động tạo schema **24 bảng / 22 chỉ mục** SQLite với `PRAGMA journal_mode = WAL; PRAGMA foreign_keys = ON; PRAGMA synchronous = NORMAL;` tại `src/data/minimart.db` và nạp đầy đủ dữ liệu mẫu ban đầu gồm `store_settings`, 5 tài khoản, 6 danh mục, 19 sản phẩm, 3 đơn vị quy đổi (`Thùng 24`/`Thùng 30`), 4 lô HSD (`product_batches`, gồm 2 lô sữa cận date để cảnh báo FEFO), 3 nhà cung cấp (`NCC001–NCC003`), 4 khách hàng + 3 sổ cái điểm (`point_transactions`), 1 ca thu ngân đã chốt (`cash_shifts`), 3 hóa đơn có snapshot `UnitCost`/`PointsEarned`, 1 đơn đặt `BM02`, các phiếu kho `BM03–BM05` và 2 bản ghi `audit_logs`.)*

---

## 3. Tài khoản demo phân quyền đa người dùng

| Vai trò | Tên đăng nhập | Mật khẩu | Phạm vi chức năng |
| :--- | :--- | :--- | :--- |
| **Quản lý (`ADMIN`)** | `admin` | `admin123` | Toàn quyền (`A` trên cả 10 chức năng RACI: POS đa ĐVT/đổi điểm, Ca làm việc/két tiền, Hủy đơn & Trả hàng một phần, Hàng hóa/ĐVT & Danh mục, Khách hàng & Sổ cái điểm, Kho 5 Tab `BM02–BM05` + FEFO, NCC & Nhật ký Audit, Thống kê COGS/S1-HKD TT 88, Nhân sự, Cấu hình HKD & Sao lưu WAL) |
| **Thu ngân (`CASHIER`)** | `thungan1` | `123456` | Bán hàng POS (`R`, đa ĐVT & đổi điểm), Mở/Chốt ca làm việc (`R`), In K80/A5, Xem hóa đơn (`R`), Khách hàng & Sổ cái điểm (`R`), Xem hàng hóa & Thống kê (`I`) |
| **Thủ kho (`WAREHOUSE`)** | `thukho1` | `123456` | Quản lý danh mục/sản phẩm/ĐVT (`R`), Quản lý NCC (`R`), Lập đơn đặt `BM02` / Nhập theo lô FEFO `BM03` / Xuất FEFO `BM05` (`R`), Xem kiểm kho (`R` — duyệt `BM02`/`BM04` cần mức `A`), Xem cảnh báo cận date & báo cáo (`C`) |
| **Thu ngân (Khóa mẫu)** | `thungan2` | `123456` | Trạng thái `LOCKED` (`FailedLoginCount = 5`) — minh họa cơ chế tự khóa & mở khóa bởi Quản lý |
| **Thủ kho (Chờ duyệt)** | `thukho2` | `123456` | Trạng thái `PENDING` (`MustChangePassword = true`) — minh họa kích hoạt tài khoản mới & bắt buộc đổi mật khẩu lần đầu |

---

## 4. Chạy bộ kiểm thử tự động (xUnit)

```bash
cd src
dotnet test MiniMartPOS.Tests/MiniMartPOS.Tests.csproj --verbosity normal
```
Chạy toàn bộ **63 tests (`[Fact]`)** tự động `xUnit` trên CSDL SQLite `:memory:` cô lập (sử dụng `IDbContextFactory<MiniMartDbContext>`) và kiểm thử `MiniMartPOS.Presentation` ViewModels qua **8 lớp kiểm thử**: `AuthTests.cs` (13), `CategoryTests.cs` (2), `CustomerAndSettingsTests.cs` (4), `ProductTests.cs` (4), `OrderTests.cs` (8), `InventoryAndReportTests.cs` (10), `Wave4RetailTests.cs` (11), `PresentationViewModelTests.cs` (11), bao phủ đầy đủ **`TC01–TC71`** (`0 Error(s), 0 Warning(s)`).

---

## 5. Quản lý mã nguồn Git & Đóng gói nộp bài cuối kỳ

- **Kho mã nguồn GitHub công khai:** [https://github.com/phamtandang/Uni-IT40](https://github.com/phamtandang/Uni-IT40) (nhánh `main`) lưu trữ toàn bộ mã nguồn `.NET 10` **5 projects** (`src/`) và `README.md` qua chuỗi commit sạch:
  - `2fe4c00` — `chore: configure .NET 10 gitignore (exclude docs) and README`
  - `329c168` — `feat: implement MiniMartPOS .NET 10 (Core, WPF, Avalonia Desktop, xUnit tests)`
  - `8be5e4f` — `feat: implement Wave 3 HKD features (StoreSettings, BM02 PO, COGS, CRUD, WAL backup & expanded tests)`
  - `f4d248f` — `feat: implement Wave 4 retail ERP features (FEFO batches, CashShift, returns, multi-unit, shared Presentation & 61 tests)`
- **Hồ sơ báo cáo & biểu mẫu (`docs/` — bàn giao cục bộ):** Thư mục `docs/` được loại trừ khỏi GitHub công khai qua `.gitignore` (cùng `bin/`, `obj/`, `src/data/*.db*`, `exports/`, `backups/`, `receipts/`) và được đóng gói bàn giao cục bộ gồm: báo cáo tổng hợp `BAO-CAO-TONG-HOP-MINIMARTPOS.md/.docx` (**42 ảnh nhúng**), bộ tài liệu `01–04` & `thiet-ke/01–06`, **22 sơ đồ ByteByteGo**, **15 ảnh chụp Desktop thật** và bộ biểu mẫu `BM01–BM07`.
