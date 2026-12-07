# Aura Spa — Ứng dụng Quản lý Tiệm Tóc / Spa

- **Sinh viên thực hiện:** Phạm Ngọc Tú
- **MSSV:** 6551071092
- **Đề tài:** ĐT14 — Quản lý tiệm tóc / spa
- **Công nghệ sử dụng:** C# / Avalonia UI (.NET)

## Mô tả ngắn gọn
Ứng dụng desktop hỗ trợ quản lý vận hành tại quầy cho tiệm tóc / spa, bao gồm điều phối lịch hẹn, thanh toán hóa đơn, quản lý danh mục dịch vụ – nhân viên (tính hoa hồng theo từng dịch vụ) và chương trình khách hàng thân thiết (tích điểm đổi ưu đãi).

## Danh sách chức năng dự kiến
1. **Lịch hẹn & Thanh toán:**
   - Tạo, xem và cập nhật trạng thái lịch hẹn (Chờ phục vụ, Đang làm, Hoàn thành).
   - Chọn dịch vụ và nhân viên thực hiện cho từng lượt khách.
   - Tính tiền hóa đơn, tự động ghi nhận hoa hồng nhân viên theo dịch vụ và cộng/đổi điểm cho khách hàng.
2. **Dịch vụ & Nhân viên:**
   - Thêm, sửa, xóa dịch vụ (tên dịch vụ, thời lượng, đơn giá, tỷ lệ % hoa hồng).
   - Quản lý danh sách nhân viên và theo dõi tổng hoa hồng tích lũy theo dịch vụ đã thực hiện.
3. **Khách hàng thân thiết:**
   - Quản lý danh sách hội viên, hạng thành viên và điểm tích lũy.
   - Đổi điểm lấy ưu đãi và xem lịch sử tích/đổi điểm.
4. **Lưu trữ dữ liệu:**
   - Lưu trữ cục bộ bằng file JSON hoặc SQLite để đảm bảo dữ liệu không bị mất khi tắt ứng dụng.
