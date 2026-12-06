# Đề tài Bài tập lớn số 8 (DeBTL 08) — MiniMartPOS

**Tên đề tài:** *“Phát triển phần mềm Quản lý bán hàng MiniMartPOS cho Hộ Kinh Doanh (HKD) 2K-MiniShop and Food theo Công nghệ Phần mềm”*  
**Học phần:** Nhập môn Công nghệ Phần mềm (Trường Đại học Mở Hà Nội — Khoa CNTT)  
**Lớp học phần:** `Lớp CDNVT621 - IT40`  
**Sinh viên thực hiện:** `Phạm Tấn Dăng — MSSV: 24C1002H3252` *(tự tổ chức kiểm chứng chéo hai vai trò `rAI` & `DT` theo chuẩn học phần)*  
**Đơn vị thực tế (O):** 2K-MiniShop and Food — Quy mô: Hộ Kinh Doanh (HKD) (48 Hồ Biểu Chánh, Hòa Cường, Đà Nẵng · ĐT: 0903456789)  
**Ngăn xếp công nghệ:** **C# (.NET 10) + WPF MVVM (`Windows`) & Avalonia UI (`macOS/Linux/Windows`) + Entity Framework Core 10 (`IDbContextFactory`) + SQLite (`WAL` + `BEGIN IMMEDIATE`) + `QRCoder` (VietQR EMVCo/NAPAS247 CRC-16 & MoMo)**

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
│   ├── 02-yeu-cau-va-phan-tich.md               # Pha R > A toàn hệ thống (FR01–07, NFR01–06, UC01–10, Domain Model)
│   ├── 03-thiet-ke-he-thong.md                  # Pha D tổng quan & chỉ mục hồ sơ thiết kế
│   ├── 04-kiem-thu-va-chat-luong.md             # Pha T (Test Plan, RTM, TC01–TC34, 26/26 xUnit, ISO/IEC 25010:2011)
│   ├── thiet-ke/                                # Bộ hồ sơ thiết kế kiến trúc & biểu đồ chuyên sâu
│   │   ├── images/                              # 22 sơ đồ ByteByteGo 2x Retina (.png + .svg)
│   │   ├── screenshots/                         # 11 ảnh chụp Desktop App thật (.NET 10 Avalonia)
│   │   ├── scripts/                             # Script Python BBGCanvas & capture màn hình
│   │   ├── 01-kien-truc-va-trien-khai.md        # C4, 3-Tier WPF/Avalonia MVVM, Deployment LAN, ADR-01..04
│   │   ├── 02-component-va-module-diagram.md    # Component, Package Dependency, Class Diagram
│   │   ├── 03-luong-xu-ly-va-trang-thai.md      # End-to-End Flow, DFD 0/1, 6 Sequence, 3 State Machines
│   │   ├── 04-thiet-ke-csdl-va-api.md           # ERD 13 bảng + 10 Indexes, ACID, 7 Core Services (29 phương thức) & RACI
│   │   ├── 05-thiet-ke-giao-dien-va-in-an.md    # Điều hướng WPF/Avalonia, POS 7*:5*, QRCoder EMVCo & In K80/A5
│   │   └── 06-mo-ta-nghiep-vu-screen-flow-va-man-hinh.md # Use Cases (UC01-UC10), Screen Flow, RACI, 11 ảnh thật & HDSD
│   └── bieu-mau/
│       ├── images/                              # 5 ảnh mẫu chứng từ thực tế (BM01–BM05)
│       ├── BM01-hoa-don-thanh-toan-pos.md       # Hóa đơn thanh toán máy POS (kèm QR VietQR EMVCo & MoMo, không gồm thuế GTGT)
│       ├── BM02-don-nhap-hang.md                # Đơn đặt / đề nghị nhập hàng
│       ├── BM03-phieu-nhap-hang.md              # Phiếu nhập hàng (nhập kho)
│       ├── BM04-phieu-kiem-kho.md               # Phiếu kiểm kho
│       ├── BM05-phieu-xuat-hang.md              # Phiếu xuất hàng (ngoài bán lẻ POS)
│       ├── BM06-phieu-khao-sat-yeu-cau.md
│       └── BM07-bien-ban-nghiem-thu-kiem-thu.md
└── src/                                         # Mã nguồn C# .NET 10 (Pha I > T)
    ├── MiniMartPOS.sln                          # Visual Studio / .NET 10 Solution
    ├── data/                                    # Thư mục lưu tệp CSDL SQLite (minimart.db)
    ├── MiniMartPOS.Core/                        # Tầng Nghiệp vụ & Dữ liệu (net10.0)
    │   ├── Entities/                            # 13 thực thể EF Core 10 + 7 Enum
    │   ├── Data/                                # MiniMartDbContext (13 bảng, 10 indexes), PragmaInterceptor, Initializer, Seeder
    │   ├── Security/                            # PBKDF2-SHA256 PasswordHasher, SessionContext, RaciPolicy, AppException
    │   ├── Config/                              # StoreConfig (2K-MiniShop and Food · HKD · 0903456789), QrPayloadBuilder (EMVCo CRC-16)
    │   ├── DTOs/                                # Record DTOs & Request/Response contracts
    │   └── Services/                            # 7 Services (29 phương thức): Auth, Category, Product, Customer, Order, Inventory, Report
    ├── MiniMartPOS.Wpf/                         # Ứng dụng Desktop WPF MVVM cho Windows (net10.0-windows)
    │   ├── Windows/                             # LoginWindow, MainWindow, ReceiptWindow, ChangePasswordWindow
    │   ├── Views/                               # PosView, OrdersView, ProductsView, InventoryView, DashboardView, UsersView
    │   ├── ViewModels/                          # MVVM ViewModels (CommunityToolkit.Mvvm + IDbContextFactory)
    │   ├── Printing/                            # QrImageHelper (QRCoder), ReceiptDocumentBuilder (FlowDocument K80/A5)
    │   ├── Converters/                          # VND currency & Vietnamese label converters
    │   └── Styles/                              # Theme.xaml
    ├── MiniMartPOS.Desktop/                     # Ứng dụng Desktop Avalonia MVVM đa nền tảng (net10.0)
    │   ├── Windows/                             # LoginWindow, MainWindow, ReceiptWindow (live QRCoder + xuất PNG), ChangePasswordWindow
    │   ├── Views/                               # 6 màn hình nghiệp vụ thật kết nối Core + SQLite
    │   └── ViewModels/                          # MVVM ViewModels & chế độ --capture-screenshots
    └── MiniMartPOS.Tests/                       # Bộ kiểm thử tích hợp xUnit trên SQLite :memory: (net10.0)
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

# Xuất lại toàn bộ 11 ảnh chụp màn hình thật từ Desktop App
dotnet run --project MiniMartPOS.Desktop/MiniMartPOS.Desktop.csproj -- --capture-screenshots ../docs/thiet-ke/screenshots
```
*(Khi khởi động lần đầu, `DatabaseInitializer.Initialize()` tự động tạo schema **13 bảng** SQLite với `PRAGMA journal_mode = WAL; PRAGMA foreign_keys = ON; PRAGMA synchronous = NORMAL;` tại `src/data/minimart.db` và nạp đầy đủ dữ liệu mẫu ban đầu.)*

---

## 3. Tài khoản demo phân quyền đa người dùng

| Vai trò | Tên đăng nhập | Mật khẩu | Phạm vi chức năng |
| :--- | :--- | :--- | :--- |
| **Quản lý (`ADMIN`)** | `admin` | `admin123` | Toàn quyền (`A` trên cả 10 chức năng RACI: POS, Hủy đơn hoàn kho, Hàng hóa, Nhập/Kiểm/Xuất kho, Thống kê, Nhân sự & RACI) |
| **Thu ngân (`CASHIER`)** | `thungan1` | `123456` | Bán hàng POS (`R`), In K80/A5, Xem hóa đơn (`R`), Khách hàng (`R`), Xem hàng hóa & Thống kê (`I`) |
| **Thủ kho (`WAREHOUSE`)** | `thukho1` | `123456` | Quản lý danh mục/sản phẩm (`R`), Lập phiếu Nhập/Xuất kho (`R`), Xem kiểm kho (`R` — duyệt cân bằng `BM04` cần mức `A`), Xem báo cáo & cảnh báo tồn (`C`) |
| **Thu ngân (Khóa mẫu)** | `thungan2` | `123456` | Trạng thái `LOCKED` (`FailedLoginCount = 5`) — minh họa cơ chế tự khóa & mở khóa bởi Quản lý |
| **Thủ kho (Chờ duyệt)** | `thukho2` | `123456` | Trạng thái `PENDING` (`MustChangePassword = true`) — minh họa kích hoạt tài khoản mới & bắt buộc đổi mật khẩu lần đầu |

---

## 4. Chạy bộ kiểm thử tự động (xUnit)

```bash
cd src
dotnet test MiniMartPOS.Tests/MiniMartPOS.Tests.csproj --verbosity normal
```
Chạy toàn bộ **26 integration tests** tự động `xUnit` trên CSDL SQLite `:memory:` cô lập (sử dụng `IDbContextFactory<MiniMartDbContext>`) qua 4 nhóm: `AuthTests.cs` (11 tests), `ProductTests.cs` (3 tests), `OrderTests.cs` (6 tests), `InventoryAndReportTests.cs` (6 tests), bao phủ `TC01–TC34`.

---

## 5. Quản lý mã nguồn Git & Đóng gói nộp bài cuối kỳ

- **Quản lý mã nguồn Git (Repository `Uni-IT40`):** Toàn bộ mã nguồn `.NET 10` (`src/`), hồ sơ thiết kế (`docs/thiet-ke/`), bộ biểu mẫu (`docs/bieu-mau/`) và báo cáo tổng hợp (`docs/BAO-CAO-TONG-HOP-MINIMARTPOS.md/.docx`) được kiểm soát phiên bản sạch trên nhánh `main` (tách biệt các commit theo từng nhóm thành phần: dọn prototype cũ, mã nguồn `.NET 10` + test, và hồ sơ báo cáo + biểu đồ).
- **Đóng gói file `.zip` khi kết thúc bài tập lớn:** Loại trừ các thư mục `bin/`, `obj/` và file tạm `src/data/*.db*`, giữ đầy đủ `docs/` + `src/` + `.git/`.
