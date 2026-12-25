# Aura Spa — Ứng dụng Quản lý Tiệm Tóc & Spa (`QuanLyTiemSpa`)

Ứng dụng desktop quản lý vận hành tại quầy cho tiệm tóc và spa, xây dựng bằng **C# / Avalonia UI (.NET 10)** kết hợp cơ sở dữ liệu cục bộ **SQLite**.

- **Họ và tên:** Phạm Ngọc Tú
- **MSSV:** `6551071092`
- **Đề tài:** ĐT14 — Quản lý tiệm tóc / spa
- **Công nghệ:** C#, Avalonia 12, .NET 10, Microsoft.Data.Sqlite

---

## 1. Tính năng chính & Nghiệp vụ trọng tâm (ĐT14)

1. **Đăng nhập & Phân quyền 4 vai trò (2 lớp UI + Repository):**
   - `Admin` *(Quản trị viên IT)*: Quản lý toàn bộ tài khoản 4 vai trò (bắt buộc gắn `StaffId` duy nhất cho KTV, mật khẩu ≥ 4 ký tự khi tạo/reset), kiểm tra CSDL SQLite, khôi phục dữ liệu mẫu; ẩn doanh thu vận hành ở tab Lịch hẹn.
   - `Manager` *(Quản lý tiệm)*: Toàn quyền vận hành lịch hẹn (kể cả hủy lịch chưa thanh toán), CRUD dịch vụ & tỷ lệ `% hoa hồng`, CRUD nhân viên, quản lý tài khoản Lễ tân / KTV, điều chỉnh điểm thủ công (kèm lý do) và xóa mềm hội viên.
   - `Receptionist` *(Lễ tân / Thu ngân)*: Tạo lịch hẹn (Hội viên & Khách vãng lai, có validate SĐT và kiểm tra trùng giờ KTV), điều phối ca làm việc, thanh toán trước/sau, quản lý hội viên và đổi ưu đãi nhanh.
   - `Technician` *(Kỹ thuật viên)*: Chỉ xem lịch hẹn được phân công cho mình, cập nhật tiến độ (`Chờ phục vụ` ↔ `Đang làm`), theo dõi số lượt & hoa hồng cá nhân và tự đổi trạng thái ca. KTV đang **`Nghỉ phép`** bị chặn ngay từ màn hình đăng nhập và không thể phân công lịch mới.

2. **Lịch hẹn & Thanh toán liên thông (`SqliteTransaction`):**
   - Hỗ trợ đặt lịch trước hoặc tiếp đón **khách vãng lai** ghé trực tiếp (`Giờ hiện tại` + `Bắt đầu phục vụ ngay`), chọn nhiều dịch vụ kèm KTV thực hiện từng dịch vụ, kiểm tra **trùng khoảng thời gian theo từng KTV** (`[bắt đầu, bắt đầu + thời lượng)`).
   - **Tách 2 bước Thanh toán & Hoàn thành:** Hỗ trợ cả **thanh toán trước** (`IsPaid = 1` khi đang chờ → làm xong bấm `Hoàn thành dịch vụ` mà không thu trùng) lẫn **làm xong mới trả tiền**.
   - **Hoa hồng nhân viên theo dịch vụ:** Tự động tính trên giá gốc (`Giá dịch vụ × % hoa hồng`), chốt cộng vào số lượt phục vụ & tổng hoa hồng tích lũy của từng KTV khi thanh toán.
   - **Tích điểm & Đổi ưu đãi:** Quy đổi điểm (`10.000 ₫ = 1 điểm` tính trên **tiền thực trả sau giảm**). Mỗi hóa đơn áp dụng **tối đa 1 ưu đãi** (chọn **1 Voucher đã đổi** *HOẶC* **dùng 500 điểm giảm 100.000 ₫**), tự động xét nâng hạng (`Thành viên` → `Hạng Bạc` ≥ 3tr → `Hạng Vàng` ≥ 10tr → `Kim Cương` ≥ 20tr) và lưu lịch sử `PointTransactions`.

3. **Dịch vụ, Nhân viên & Khách hàng thân thiết:**
   - Tìm kiếm realtime, lọc theo trạng thái / nhóm dịch vụ / 4 hạng hội viên, sắp xếp đa cột (`▲/▼`) trên tất cả các bảng.
   - Xóa mềm (soft-delete) dịch vụ/nhân viên đã phát sinh hóa đơn để bảo toàn lịch sử.
   - Cơ chế xác nhận 2 nhịp cho thao tác nguy hiểm (xóa dịch vụ, xóa nhân viên, hủy lịch hẹn, khôi phục dữ liệu mẫu) và thông báo toast góc trên không che nút.

---

## 2. Tài khoản mẫu để trải nghiệm (Mật khẩu chung: `123456`)

Màn hình đăng nhập có sẵn 4 nút điền nhanh tương ứng từng vai trò:

| Tên đăng nhập | Mật khẩu | Vai trò | Phạm vi chính |
| :--- | :---: | :--- | :--- |
| `admin` | `123456` | Quản trị viên IT | Quản lý tất cả tài khoản, kiểm tra & reset CSDL SQLite |
| `quanly` | `123456` | Quản lý tiệm | Toàn quyền dịch vụ, nhân sự, hoa hồng, lịch hẹn & hủy lịch |
| `letan` | `123456` | Lễ tân / Thu ngân | Đặt lịch, thanh toán, áp voucher/điểm, quản lý hội viên |
| `ngoc.ktv` | `123456` | Kỹ thuật viên | Xem lịch được giao, cập nhật tiến độ & hoa hồng cá nhân |

---

## 3. Cấu trúc dự án & Cơ sở dữ liệu

```text
BTTH/
├── docs/                           # Tài liệu thiết kế (DESIGN.md, NghiepVu.md, PhanQuyen.md)
├── scripts/
│   └── publish-win-x64.ps1         # Script đóng gói file .exe độc lập & nén .zip
├── QuanLyTiemSpa/
│   ├── Data/                       # DatabaseInitializer, SpaRepository, AppSession, PasswordHasher
│   ├── Models/                     # Appointment, Customer, ServiceItem, StaffMember, UserAccount
│   ├── Views/                      # LoginWindow, AppointmentsView, ServicesStaffView, LoyaltyView, AdminUsersView
│   ├── MainWindow.axaml(.cs)       # Khung điều hướng Sidebar + Header + Toast
│   └── App.axaml(.cs)              # Design System (Warm Alabaster & Champagne Gold)
└── QuanLyTiemSpa.slnx
```

**Cơ sở dữ liệu SQLite (`Data/auraspa.db`):** Tự động khởi tạo & nạp dữ liệu mẫu ngay lần chạy đầu tiên với 8 bảng quan hệ (`Services`, `Staff`, `Users`, `Customers`, `Appointments`, `AppointmentDetails`, `PointTransactions`, `CustomerVouchers`), bật `PRAGMA foreign_keys = ON`.

---

## 4. Hướng dẫn chạy & Đóng gói `.exe`

### Chạy từ mã nguồn (yêu cầu .NET 10 SDK)
```powershell
dotnet run --project QuanLyTiemSpa/QuanLyTiemSpa.csproj
```

### Đóng gói bản phát hành `.exe` (Windows x64, không cần cài .NET trên máy chạy)
```powershell
.\scripts\publish-win-x64.ps1
```
Kết quả xuất ra tại:
- `publish\AuraSpa-win-x64\QuanLyTiemSpa.exe` *(chạy trực tiếp)*
- `publish\AuraSpa-win-x64.zip` *(nén sẵn để tải lên GitHub Releases)*

---

## 5. Sản phẩm nộp & Demo

- **Video Demo (3–5 phút):** *(Đang cập nhật link YouTube / Google Drive)*
- **Bản phát hành `.exe` (`.zip`):** Tải tại mục **Releases** của repository GitHub này.
- **Ảnh chụp màn hình:** *(Có thể đính kèm ảnh chụp thực tế sau khi quay demo)*
