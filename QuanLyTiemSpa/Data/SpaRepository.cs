using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using QuanLyTiemSpa.Models;

namespace QuanLyTiemSpa.Data;

/// <summary>
/// Lớp truy cập dữ liệu SQLite cho toàn bộ nghiệp vụ của Aura Spa.
/// </summary>
public class SpaRepository
{
    public const int RedeemPointsRequired = 500;
    public const decimal RedeemDiscountAmount = 100_000m;
    public const decimal EarnPointPerAmount = 10_000m;

    private readonly string? _dbPath;

    public SpaRepository(string? dbPath = null)
    {
        _dbPath = dbPath;
    }

    private SqliteConnection OpenConnection() => DatabaseInitializer.CreateConnection(_dbPath);

    // =========================================================================
    // 1. ĐĂNG NHẬP & QUẢN LÝ TÀI KHOẢN (Admin IT)
    // =========================================================================

    public UserAccount? Authenticate(string username, string password)
        => AuthenticateWithReason(username, password).User;

    public (UserAccount? User, string? ErrorMessage) AuthenticateWithReason(string username, string password)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT u.Id, u.Username, u.PasswordHash, u.FullName, u.Role, u.StaffId, u.IsActive, u.CreatedAt,
                   s.Status, s.IsActive
            FROM Users u
            LEFT JOIN Staff s ON s.Id = u.StaffId
            WHERE u.Username = @username
            LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("@username", username.Trim());

        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return (null, "Sai tên đăng nhập hoặc mật khẩu.");

        var user = ReadUser(reader);
        if (!PasswordHasher.Verify(password, user.PasswordHash))
            return (null, "Sai tên đăng nhập hoặc mật khẩu.");

        if (!user.IsActive)
            return (null, "Tài khoản đang bị khóa. Vui lòng liên hệ Admin IT hoặc Quản lý.");

        if (user.Role == UserRole.Technician)
        {
            var staffStatus = reader.IsDBNull(8) ? null : reader.GetString(8);
            var staffIsActive = !reader.IsDBNull(9) && reader.GetInt32(9) == 1;

            if (!user.StaffId.HasValue || string.IsNullOrWhiteSpace(staffStatus) || !staffIsActive)
                return (null, "Tài khoản KTV chưa gắn hồ sơ nhân viên đang hoạt động. Vui lòng liên hệ Admin IT.");

            if (string.Equals(staffStatus, "Nghỉ phép", StringComparison.OrdinalIgnoreCase))
                return (null, "Nhân viên đang ở trạng thái Nghỉ phép nên tạm chặn đăng nhập. Vui lòng liên hệ Quản lý / Admin.");
        }

        return (user, null);
    }

    public List<UserAccount> GetUsers(UserAccount? actor = null)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, Username, PasswordHash, FullName, Role, StaffId, IsActive, CreatedAt
            FROM Users
            ORDER BY Role ASC, Id ASC;
            """;
        using var reader = cmd.ExecuteReader();
        var list = new List<UserAccount>();
        while (reader.Read())
        {
            list.Add(ReadUser(reader));
        }

        if (actor?.Role == UserRole.Manager)
        {
            return list.Where(u => u.Role is UserRole.Receptionist or UserRole.Technician).ToList();
        }

        return list;
    }

    public (bool Success, string Message) SaveUser(UserAccount user, string? plainPassword = null, UserAccount? actor = null)
    {
        if (string.IsNullOrWhiteSpace(user.Username) || string.IsNullOrWhiteSpace(user.FullName))
            return (false, "Tên đăng nhập và họ tên không được để trống.");

        if (actor != null)
        {
            if (actor.Role is UserRole.Receptionist or UserRole.Technician)
                return (false, "Bạn không có quyền quản lý tài khoản.");

            if (actor.Role == UserRole.Manager && user.Role is UserRole.Admin or UserRole.Manager)
                return (false, "Quản lý tiệm chỉ được tạo hoặc chỉnh sửa tài khoản Lễ tân và Kỹ thuật viên.");
        }

        if (user.Role == UserRole.Technician)
        {
            if (!user.StaffId.HasValue)
                return (false, "Tài khoản Kỹ thuật viên bắt buộc phải gắn với một hồ sơ nhân viên.");
        }
        else
        {
            user.StaffId = null;
        }

        if (user.Id == 0)
        {
            if (string.IsNullOrWhiteSpace(plainPassword) || plainPassword.Length < 4)
                return (false, "Mật khẩu tạo mới phải có ít nhất 4 ký tự.");
        }
        else if (!string.IsNullOrWhiteSpace(plainPassword) && plainPassword.Length < 4)
        {
            return (false, "Mật khẩu đặt lại phải có ít nhất 4 ký tự.");
        }

        using var conn = OpenConnection();
        try
        {
            if (user.Role == UserRole.Technician && user.StaffId.HasValue)
            {
                using var dupStaffCmd = conn.CreateCommand();
                dupStaffCmd.CommandText = "SELECT COUNT(*) FROM Users WHERE StaffId = @staffId AND Id != @id;";
                dupStaffCmd.Parameters.AddWithValue("@staffId", user.StaffId.Value);
                dupStaffCmd.Parameters.AddWithValue("@id", user.Id);
                if (Convert.ToInt32(dupStaffCmd.ExecuteScalar()) > 0)
                    return (false, "Hồ sơ nhân viên này đã được gắn cho một tài khoản khác.");
            }

            if (user.Id == 0)
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO Users (Username, PasswordHash, FullName, Role, StaffId, IsActive, CreatedAt)
                    VALUES (@username, @hash, @fullName, @role, @staffId, @isActive, @createdAt);
                    """;
                cmd.Parameters.AddWithValue("@username", user.Username.Trim());
                cmd.Parameters.AddWithValue("@hash", PasswordHasher.Hash(plainPassword!));
                cmd.Parameters.AddWithValue("@fullName", user.FullName.Trim());
                cmd.Parameters.AddWithValue("@role", (int)user.Role);
                cmd.Parameters.AddWithValue("@staffId", (object?)user.StaffId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@isActive", user.IsActive ? 1 : 0);
                cmd.Parameters.AddWithValue("@createdAt", DateTime.Now.ToString("O"));
                cmd.ExecuteNonQuery();
                return (true, "Đã tạo tài khoản mới.");
            }
            else
            {
                if (actor?.Role == UserRole.Manager)
                {
                    using var roleCheckCmd = conn.CreateCommand();
                    roleCheckCmd.CommandText = "SELECT Role FROM Users WHERE Id = @id;";
                    roleCheckCmd.Parameters.AddWithValue("@id", user.Id);
                    var existingRoleObj = roleCheckCmd.ExecuteScalar();
                    if (existingRoleObj != null && (UserRole)Convert.ToInt32(existingRoleObj) is UserRole.Admin or UserRole.Manager)
                        return (false, "Quản lý tiệm không được phép chỉnh sửa tài khoản Admin hoặc Quản lý khác.");
                }
                using var cmd = conn.CreateCommand();
                var updatePass = !string.IsNullOrWhiteSpace(plainPassword);
                cmd.CommandText = updatePass
                    ? """
                      UPDATE Users
                      SET FullName = @fullName, Role = @role, StaffId = @staffId, IsActive = @isActive, PasswordHash = @hash
                      WHERE Id = @id;
                      """
                    : """
                      UPDATE Users
                      SET FullName = @fullName, Role = @role, StaffId = @staffId, IsActive = @isActive
                      WHERE Id = @id;
                      """;
                cmd.Parameters.AddWithValue("@id", user.Id);
                cmd.Parameters.AddWithValue("@fullName", user.FullName.Trim());
                cmd.Parameters.AddWithValue("@role", (int)user.Role);
                cmd.Parameters.AddWithValue("@staffId", (object?)user.StaffId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@isActive", user.IsActive ? 1 : 0);
                if (updatePass)
                {
                    cmd.Parameters.AddWithValue("@hash", PasswordHasher.Hash(plainPassword!));
                }
                cmd.ExecuteNonQuery();
                return (true, "Đã cập nhật tài khoản.");
            }
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            return (false, "Tên đăng nhập đã tồn tại.");
        }
    }

    // =========================================================================
    // 2. DỊCH VỤ
    // =========================================================================

    public List<ServiceItem> GetServices(string? category = null, string? search = null)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, Name, Category, DurationMinutes, Price, CommissionPercent, IsActive
            FROM Services
            WHERE IsActive = 1
            ORDER BY Id ASC;
            """;

        using var reader = cmd.ExecuteReader();
        var list = new List<ServiceItem>();
        while (reader.Read())
        {
            list.Add(new ServiceItem
            {
                Id = reader.GetInt32(0),
                Name = reader.GetString(1),
                Category = reader.GetString(2),
                DurationMinutes = reader.GetInt32(3),
                Price = Convert.ToDecimal(reader.GetDouble(4)),
                CommissionPercent = Convert.ToDecimal(reader.GetDouble(5)),
                IsActive = reader.GetInt32(6) == 1
            });
        }

        if (!string.IsNullOrWhiteSpace(category) && category != "Tất cả")
        {
            list = list.Where(s => string.Equals(s.Category, category, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var kw = search.Trim();
            list = list.Where(s =>
                s.Name.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                s.Category.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return list;
    }

    public (bool Success, string Message) SaveService(ServiceItem service, UserAccount? actor = null)
    {
        if (actor != null && actor.Role != UserRole.Manager)
            return (false, "Chỉ Quản lý tiệm mới có quyền thêm hoặc sửa dịch vụ.");

        if (string.IsNullOrWhiteSpace(service.Name))
            return (false, "Tên dịch vụ không được để trống.");
        if (service.DurationMinutes <= 0)
            return (false, "Thời lượng dịch vụ phải lớn hơn 0 phút.");
        if (service.Price < 0)
            return (false, "Giá dịch vụ không hợp lệ.");
        if (service.CommissionPercent is < 0 or > 100)
            return (false, "Tỷ lệ hoa hồng phải từ 0% đến 100%.");

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();

        if (service.Id == 0)
        {
            cmd.CommandText = """
                INSERT INTO Services (Name, Category, DurationMinutes, Price, CommissionPercent, IsActive)
                VALUES (@name, @cat, @dur, @price, @comm, 1);
                """;
        }
        else
        {
            cmd.CommandText = """
                UPDATE Services
                SET Name = @name, Category = @cat, DurationMinutes = @dur, Price = @price, CommissionPercent = @comm
                WHERE Id = @id;
                """;
            cmd.Parameters.AddWithValue("@id", service.Id);
        }

        cmd.Parameters.AddWithValue("@name", service.Name.Trim());
        cmd.Parameters.AddWithValue("@cat", service.Category.Trim());
        cmd.Parameters.AddWithValue("@dur", service.DurationMinutes);
        cmd.Parameters.AddWithValue("@price", (double)service.Price);
        cmd.Parameters.AddWithValue("@comm", (double)service.CommissionPercent);
        cmd.ExecuteNonQuery();

        return (true, service.Id == 0 ? "Đã thêm dịch vụ mới." : "Đã lưu thay đổi dịch vụ.");
    }

    public (bool Success, string Message) DeleteService(int serviceId, UserAccount? actor = null)
    {
        if (actor != null && actor.Role != UserRole.Manager)
            return (false, "Chỉ Quản lý tiệm mới có quyền xóa dịch vụ.");

        using var conn = OpenConnection();
        using var checkCmd = conn.CreateCommand();
        checkCmd.CommandText = "SELECT COUNT(*) FROM AppointmentDetails WHERE ServiceId = @id;";
        checkCmd.Parameters.AddWithValue("@id", serviceId);
        var usedCount = Convert.ToInt32(checkCmd.ExecuteScalar());

        using var cmd = conn.CreateCommand();
        cmd.Parameters.AddWithValue("@id", serviceId);
        if (usedCount > 0)
        {
            cmd.CommandText = "UPDATE Services SET IsActive = 0 WHERE Id = @id;";
            cmd.ExecuteNonQuery();
            return (true, "Đã ngừng kinh doanh dịch vụ (lịch sử hóa đơn cũ vẫn được giữ nguyên).");
        }

        cmd.CommandText = "DELETE FROM Services WHERE Id = @id;";
        cmd.ExecuteNonQuery();
        return (true, "Đã xóa dịch vụ.");
    }

    // =========================================================================
    // 3. NHÂN VIÊN & HOA HỒNG
    // =========================================================================

    public List<StaffMember> GetStaff(string? search = null)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, FullName, Specialty, Phone, Status, ServiceCount, TotalCommission, IsActive
            FROM Staff
            WHERE IsActive = 1
            ORDER BY Id ASC;
            """;

        using var reader = cmd.ExecuteReader();
        var list = new List<StaffMember>();
        while (reader.Read())
        {
            list.Add(new StaffMember
            {
                Id = reader.GetInt32(0),
                FullName = reader.GetString(1),
                Specialty = reader.GetString(2),
                Phone = reader.GetString(3),
                Status = reader.GetString(4),
                ServiceCount = reader.GetInt32(5),
                TotalCommission = Convert.ToDecimal(reader.GetDouble(6)),
                IsActive = reader.GetInt32(7) == 1
            });
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var kw = search.Trim();
            list = list.Where(s =>
                s.FullName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                s.Specialty.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                s.Phone.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return list;
    }

    public (bool Success, string Message) SaveStaff(StaffMember staff, UserAccount? actor = null)
    {
        if (actor != null)
        {
            if (actor.Role == UserRole.Admin)
                return (false, "Quản trị viên IT không chỉnh sửa hồ sơ nhân sự vận hành.");

            if (actor.Role == UserRole.Technician)
            {
                if (staff.Id == 0 || actor.StaffId != staff.Id)
                    return (false, "Kỹ thuật viên chỉ được cập nhật trạng thái làm việc của chính mình.");
            }
            else if (actor.Role == UserRole.Receptionist && staff.Id == 0)
            {
                return (false, "Lễ tân chỉ được cập nhật trạng thái ca làm việc của nhân viên.");
            }
        }

        if (string.IsNullOrWhiteSpace(staff.FullName))
            return (false, "Họ tên nhân viên không được để trống.");

        if (actor?.Role is not (UserRole.Receptionist or UserRole.Technician) &&
            !string.IsNullOrWhiteSpace(staff.Phone) && !IsValidPhone(staff.Phone))
        {
            return (false, "Số điện thoại nhân viên không hợp lệ (cần 9–12 chữ số).");
        }

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();

        if (actor?.Role is UserRole.Receptionist or UserRole.Technician)
        {
            using var currentStatusCmd = conn.CreateCommand();
            currentStatusCmd.CommandText = "SELECT Status FROM Staff WHERE Id = @id;";
            currentStatusCmd.Parameters.AddWithValue("@id", staff.Id);
            var currentStatusObj = currentStatusCmd.ExecuteScalar();
            if (currentStatusObj == null)
                return (false, "Không tìm thấy hồ sơ nhân viên.");

            var currentStatus = Convert.ToString(currentStatusObj) ?? string.Empty;
            if (string.Equals(currentStatus, "Nghỉ phép", StringComparison.OrdinalIgnoreCase))
                return (false, "Nhân viên đang nghỉ phép. Chỉ Quản lý tiệm mới được mở lại trạng thái làm việc.");

            var targetStatus = staff.Status.Trim();
            if (targetStatus is not ("Đang rảnh" or "Đang làm"))
                return (false, "Bạn chỉ được chuyển trạng thái giữa Đang rảnh và Đang làm.");

            cmd.CommandText = "UPDATE Staff SET Status = @status WHERE Id = @id;";
            cmd.Parameters.AddWithValue("@id", staff.Id);
            cmd.Parameters.AddWithValue("@status", targetStatus);
            cmd.ExecuteNonQuery();
            return (true, "Đã cập nhật trạng thái làm việc.");
        }

        if (staff.Id == 0)
        {
            cmd.CommandText = """
                INSERT INTO Staff (FullName, Specialty, Phone, Status, ServiceCount, TotalCommission, IsActive)
                VALUES (@name, @spec, @phone, @status, 0, 0, 1);
                """;
        }
        else
        {
            cmd.CommandText = """
                UPDATE Staff
                SET FullName = @name, Specialty = @spec, Phone = @phone, Status = @status
                WHERE Id = @id;
                """;
            cmd.Parameters.AddWithValue("@id", staff.Id);
        }

        cmd.Parameters.AddWithValue("@name", staff.FullName.Trim());
        cmd.Parameters.AddWithValue("@spec", staff.Specialty.Trim());
        cmd.Parameters.AddWithValue("@phone", staff.Phone.Trim());
        cmd.Parameters.AddWithValue("@status", staff.Status.Trim());
        cmd.ExecuteNonQuery();

        return (true, staff.Id == 0 ? "Đã thêm nhân viên mới." : "Đã cập nhật thông tin nhân viên.");
    }

    public (bool Success, string Message) DeleteStaff(int staffId, UserAccount? actor = null)
    {
        if (actor != null && actor.Role != UserRole.Manager)
            return (false, "Chỉ Quản lý tiệm mới có quyền xóa nhân viên.");

        using var conn = OpenConnection();
        using var checkCmd = conn.CreateCommand();
        checkCmd.CommandText = "SELECT COUNT(*) FROM AppointmentDetails WHERE StaffId = @id;";
        checkCmd.Parameters.AddWithValue("@id", staffId);
        var usedCount = Convert.ToInt32(checkCmd.ExecuteScalar());

        using var cmd = conn.CreateCommand();
        cmd.Parameters.AddWithValue("@id", staffId);
        if (usedCount > 0)
        {
            cmd.CommandText = "UPDATE Staff SET IsActive = 0 WHERE Id = @id;";
            cmd.ExecuteNonQuery();
            return (true, "Đã chuyển nhân viên sang trạng thái nghỉ việc (giữ nguyên dữ liệu lịch cũ).");
        }

        cmd.CommandText = "DELETE FROM Staff WHERE Id = @id;";
        cmd.ExecuteNonQuery();
        return (true, "Đã xóa nhân viên.");
    }

    // =========================================================================
    // 4. KHÁCH HÀNG THÂN THIẾT & TÍCH / ĐỔI ĐIỂM
    // =========================================================================

    public List<Customer> GetCustomers(string? tierFilter = null, string? search = null)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, FullName, Phone, Points, TotalSpent, Tier, CreatedAt
            FROM Customers
            WHERE IsActive = 1
            ORDER BY TotalSpent DESC, Id ASC;
            """;

        using var reader = cmd.ExecuteReader();
        var list = new List<Customer>();
        while (reader.Read())
        {
            list.Add(new Customer
            {
                Id = reader.GetInt32(0),
                FullName = reader.GetString(1),
                Phone = reader.GetString(2),
                Points = reader.GetInt32(3),
                TotalSpent = Convert.ToDecimal(reader.GetDouble(4)),
                Tier = reader.GetString(5),
                CreatedAt = ParseDate(reader.GetString(6))
            });
        }

        if (!string.IsNullOrWhiteSpace(tierFilter) && tierFilter != "Tất cả")
        {
            list = list.Where(c => string.Equals(c.Tier, tierFilter, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var kw = search.Trim();
            list = list.Where(c =>
                c.FullName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                c.Phone.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return list;
    }

    public (bool Success, string Message) SaveCustomer(Customer customer, UserAccount? actor = null)
    {
        if (actor != null && actor.Role is not (UserRole.Manager or UserRole.Receptionist))
            return (false, "Bạn không có quyền thêm hoặc sửa hồ sơ khách hàng.");

        if (string.IsNullOrWhiteSpace(customer.FullName) || string.IsNullOrWhiteSpace(customer.Phone))
            return (false, "Vui lòng nhập đầy đủ tên và số điện thoại khách hàng.");

        if (!IsValidPhone(customer.Phone))
            return (false, "Số điện thoại khách hàng không hợp lệ (cần 9–12 chữ số).");

        using var conn = OpenConnection();
        try
        {
            using var cmd = conn.CreateCommand();
            customer.Tier = Customer.CalculateTier(customer.TotalSpent);

            if (customer.Id == 0)
            {
                cmd.CommandText = """
                    INSERT INTO Customers (FullName, Phone, Points, TotalSpent, Tier, CreatedAt)
                    VALUES (@name, @phone, @points, @spent, @tier, @createdAt);
                    """;
                cmd.Parameters.AddWithValue("@points", customer.Points);
                cmd.Parameters.AddWithValue("@spent", (double)customer.TotalSpent);
                cmd.Parameters.AddWithValue("@tier", customer.Tier);
                cmd.Parameters.AddWithValue("@createdAt", DateTime.Now.ToString("O"));
            }
            else
            {
                cmd.CommandText = """
                    UPDATE Customers
                    SET FullName = @name, Phone = @phone
                    WHERE Id = @id;
                    """;
                cmd.Parameters.AddWithValue("@id", customer.Id);
            }

            cmd.Parameters.AddWithValue("@name", customer.FullName.Trim());
            cmd.Parameters.AddWithValue("@phone", customer.Phone.Trim());
            cmd.ExecuteNonQuery();

            return (true, customer.Id == 0 ? "Đã thêm khách hàng mới." : "Đã cập nhật hồ sơ khách hàng.");
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            return (false, "Số điện thoại này đã thuộc về một khách hàng khác.");
        }
    }

    public (bool Success, string Message) AdjustCustomerPoints(int customerId, int pointsDelta, string reason, UserAccount? actor = null)
    {
        if (actor != null && actor.Role != UserRole.Manager)
            return (false, "Chỉ Quản lý tiệm mới có quyền điều chỉnh điểm thủ công.");

        if (pointsDelta == 0)
            return (false, "Số điểm điều chỉnh phải khác 0.");

        if (string.IsNullOrWhiteSpace(reason))
            return (false, "Vui lòng nhập lý do điều chỉnh điểm.");

        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        using var checkCmd = conn.CreateCommand();
        checkCmd.Transaction = tx;
        checkCmd.CommandText = "SELECT Points, FullName FROM Customers WHERE Id = @cid AND IsActive = 1;";
        checkCmd.Parameters.AddWithValue("@cid", customerId);

        int currentPoints;
        string fullName;
        using (var reader = checkCmd.ExecuteReader())
        {
            if (!reader.Read())
                return (false, "Không tìm thấy hội viên đang hoạt động.");

            currentPoints = reader.GetInt32(0);
            fullName = reader.GetString(1);
        }

        if (currentPoints + pointsDelta < 0)
            return (false, $"Không thể trừ {Math.Abs(pointsDelta)} điểm vì hội viên chỉ còn {currentPoints} điểm.");

        using var updateCmd = conn.CreateCommand();
        updateCmd.Transaction = tx;
        updateCmd.CommandText = "UPDATE Customers SET Points = Points + @delta WHERE Id = @cid;";
        updateCmd.Parameters.AddWithValue("@delta", pointsDelta);
        updateCmd.Parameters.AddWithValue("@cid", customerId);
        updateCmd.ExecuteNonQuery();

        var now = DateTime.Now.ToString("O");
        using var logCmd = conn.CreateCommand();
        logCmd.Transaction = tx;
        logCmd.CommandText = """
            INSERT INTO PointTransactions (CustomerId, AppointmentId, Description, PointsDelta, CreatedAt)
            VALUES (@cid, NULL, @desc, @delta, @now);
            """;
        logCmd.Parameters.AddWithValue("@cid", customerId);
        logCmd.Parameters.AddWithValue("@desc", $"Điều chỉnh thủ công: {reason.Trim()}");
        logCmd.Parameters.AddWithValue("@delta", pointsDelta);
        logCmd.Parameters.AddWithValue("@now", now);
        logCmd.ExecuteNonQuery();

        tx.Commit();
        var sign = pointsDelta > 0 ? $"+{pointsDelta}" : pointsDelta.ToString();
        return (true, $"Đã điều chỉnh {sign} điểm cho {fullName} (còn {currentPoints + pointsDelta} điểm).");
    }

    public (bool Success, string Message) DeleteCustomer(int customerId, UserAccount? actor = null)
    {
        if (actor != null && actor.Role != UserRole.Manager)
            return (false, "Chỉ Quản lý tiệm mới có quyền xóa hội viên.");

        using var conn = OpenConnection();
        using var checkCmd = conn.CreateCommand();
        checkCmd.CommandText = "SELECT COUNT(*) FROM Appointments WHERE CustomerId = @id;";
        checkCmd.Parameters.AddWithValue("@id", customerId);
        var apptCount = Convert.ToInt32(checkCmd.ExecuteScalar());

        using var cmd = conn.CreateCommand();
        cmd.Parameters.AddWithValue("@id", customerId);
        if (apptCount > 0)
        {
            cmd.CommandText = "UPDATE Customers SET IsActive = 0 WHERE Id = @id;";
            cmd.ExecuteNonQuery();
            return (true, "Đã xóa hội viên khỏi danh sách hoạt động (giữ nguyên lịch sử hóa đơn cũ).");
        }

        cmd.CommandText = "DELETE FROM Customers WHERE Id = @id;";
        cmd.ExecuteNonQuery();
        return (true, "Đã xóa hội viên khỏi hệ thống.");
    }

    public List<PointTransaction> GetPointTransactions(int customerId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, CustomerId, AppointmentId, Description, PointsDelta, CreatedAt
            FROM PointTransactions
            WHERE CustomerId = @cid
            ORDER BY CreatedAt DESC, Id DESC;
            """;
        cmd.Parameters.AddWithValue("@cid", customerId);

        using var reader = cmd.ExecuteReader();
        var list = new List<PointTransaction>();
        while (reader.Read())
        {
            list.Add(new PointTransaction
            {
                Id = reader.GetInt32(0),
                CustomerId = reader.GetInt32(1),
                AppointmentId = reader.IsDBNull(2) ? null : reader.GetInt32(2),
                Description = reader.GetString(3),
                PointsDelta = reader.GetInt32(4),
                CreatedAt = ParseDate(reader.GetString(5))
            });
        }
        return list;
    }

    public List<CustomerVoucher> GetCustomerVouchers(int customerId, bool onlyUnused = false)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = onlyUnused
            ? """
              SELECT Id, CustomerId, Title, DiscountAmount, PointsCost, IsUsed, UsedAppointmentId, CreatedAt, UsedAt
              FROM CustomerVouchers
              WHERE CustomerId = @cid AND IsUsed = 0
              ORDER BY CreatedAt DESC, Id DESC;
              """
            : """
              SELECT Id, CustomerId, Title, DiscountAmount, PointsCost, IsUsed, UsedAppointmentId, CreatedAt, UsedAt
              FROM CustomerVouchers
              WHERE CustomerId = @cid
              ORDER BY IsUsed ASC, CreatedAt DESC, Id DESC;
              """;
        cmd.Parameters.AddWithValue("@cid", customerId);

        using var reader = cmd.ExecuteReader();
        var list = new List<CustomerVoucher>();
        while (reader.Read())
        {
            list.Add(new CustomerVoucher
            {
                Id = reader.GetInt32(0),
                CustomerId = reader.GetInt32(1),
                Title = reader.GetString(2),
                DiscountAmount = Convert.ToDecimal(reader.GetDouble(3)),
                PointsCost = reader.GetInt32(4),
                IsUsed = reader.GetInt32(5) == 1,
                UsedAppointmentId = reader.IsDBNull(6) ? null : reader.GetInt32(6),
                CreatedAt = ParseDate(reader.GetString(7)),
                UsedAt = reader.IsDBNull(8) ? null : ParseDate(reader.GetString(8))
            });
        }
        return list;
    }

    public (bool Success, string Message) RedeemRewardPoints(int customerId, int pointsCost, decimal discountAmount, string rewardTitle, UserAccount? actor = null)
    {
        if (actor != null && actor.Role is not (UserRole.Manager or UserRole.Receptionist))
            return (false, "Bạn không có quyền đổi ưu đãi cho khách hàng.");

        if (pointsCost <= 0) return (false, "Số điểm quy đổi không hợp lệ.");

        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        using var checkCmd = conn.CreateCommand();
        checkCmd.Transaction = tx;
        checkCmd.CommandText = "SELECT Points FROM Customers WHERE Id = @cid;";
        checkCmd.Parameters.AddWithValue("@cid", customerId);
        var result = checkCmd.ExecuteScalar();
        if (result == null) return (false, "Không tìm thấy khách hàng.");

        var currentPoints = Convert.ToInt32(result);
        if (currentPoints < pointsCost)
            return (false, $"Khách hàng mới có {currentPoints} điểm, chưa đủ {pointsCost} điểm để đổi ưu đãi.");

        var now = DateTime.Now.ToString("O");

        using var updateCmd = conn.CreateCommand();
        updateCmd.Transaction = tx;
        updateCmd.CommandText = "UPDATE Customers SET Points = Points - @cost WHERE Id = @cid;";
        updateCmd.Parameters.AddWithValue("@cost", pointsCost);
        updateCmd.Parameters.AddWithValue("@cid", customerId);
        updateCmd.ExecuteNonQuery();

        using var voucherCmd = conn.CreateCommand();
        voucherCmd.Transaction = tx;
        voucherCmd.CommandText = """
            INSERT INTO CustomerVouchers (CustomerId, Title, DiscountAmount, PointsCost, IsUsed, CreatedAt)
            VALUES (@cid, @title, @discount, @cost, 0, @now);
            """;
        voucherCmd.Parameters.AddWithValue("@cid", customerId);
        voucherCmd.Parameters.AddWithValue("@title", rewardTitle);
        voucherCmd.Parameters.AddWithValue("@discount", (double)discountAmount);
        voucherCmd.Parameters.AddWithValue("@cost", pointsCost);
        voucherCmd.Parameters.AddWithValue("@now", now);
        voucherCmd.ExecuteNonQuery();

        using var logCmd = conn.CreateCommand();
        logCmd.Transaction = tx;
        logCmd.CommandText = """
            INSERT INTO PointTransactions (CustomerId, AppointmentId, Description, PointsDelta, CreatedAt)
            VALUES (@cid, NULL, @desc, @delta, @now);
            """;
        logCmd.Parameters.AddWithValue("@cid", customerId);
        logCmd.Parameters.AddWithValue("@desc", $"Đổi voucher: {rewardTitle}");
        logCmd.Parameters.AddWithValue("@delta", -pointsCost);
        logCmd.Parameters.AddWithValue("@now", now);
        logCmd.ExecuteNonQuery();

        tx.Commit();
        return (true, $"Đã cấp \"{rewardTitle}\" (-{pointsCost} điểm). Khách có thể dùng khi thanh toán lịch hẹn!");
    }

    // =========================================================================
    // 5. LỊCH HẸN & THANH TOÁN LIÊN THÔNG
    // =========================================================================

    public List<Appointment> GetAppointments(string? statusFilter = null, string? search = null)
    {
        using var conn = OpenConnection();
        var appointments = new List<Appointment>();

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT a.Id, a.Code, a.CustomerId, a.WalkInName, a.WalkInPhone,
                       c.FullName, c.Phone, c.Tier, c.Points,
                       a.ScheduledAt, a.Status, a.UseRewardPoints, a.UsedPoints,
                       a.DiscountAmount, a.SubtotalAmount, a.TotalAmount, a.TotalCommission,
                       a.IsPaid, a.CreatedByUserId
                FROM Appointments a
                LEFT JOIN Customers c ON c.Id = a.CustomerId
                ORDER BY a.ScheduledAt ASC, a.Id ASC;
                """;

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var customerId = reader.IsDBNull(2) ? (int?)null : reader.GetInt32(2);
                var walkInName = reader.IsDBNull(3) ? null : reader.GetString(3);
                var walkInPhone = reader.IsDBNull(4) ? null : reader.GetString(4);

                appointments.Add(new Appointment
                {
                    Id = reader.GetInt32(0),
                    Code = reader.GetString(1),
                    CustomerId = customerId,
                    WalkInName = walkInName,
                    WalkInPhone = walkInPhone,
                    CustomerName = customerId.HasValue
                        ? reader.GetString(5)
                        : (string.IsNullOrWhiteSpace(walkInName) ? "Khách vãng lai" : walkInName),
                    CustomerPhone = customerId.HasValue
                        ? reader.GetString(6)
                        : (string.IsNullOrWhiteSpace(walkInPhone) ? "Không để lại SĐT" : walkInPhone),
                    CustomerTier = customerId.HasValue ? reader.GetString(7) : "Khách vãng lai",
                    CustomerPoints = customerId.HasValue ? reader.GetInt32(8) : 0,
                    ScheduledAt = ParseDate(reader.GetString(9)),
                    Status = reader.GetString(10),
                    UseRewardPoints = reader.GetInt32(11) == 1,
                    UsedPoints = reader.GetInt32(12),
                    DiscountAmount = Convert.ToDecimal(reader.GetDouble(13)),
                    SubtotalAmount = Convert.ToDecimal(reader.GetDouble(14)),
                    TotalAmount = Convert.ToDecimal(reader.GetDouble(15)),
                    TotalCommission = Convert.ToDecimal(reader.GetDouble(16)),
                    IsPaid = reader.GetInt32(17) == 1,
                    CreatedByUserId = reader.IsDBNull(18) ? null : reader.GetInt32(18)
                });
            }
        }

        if (appointments.Count > 0)
        {
            var detailMap = LoadDetailsByAppointmentId(conn);
            foreach (var appt in appointments)
            {
                if (detailMap.TryGetValue(appt.Id, out var details))
                {
                    appt.Details = details;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(statusFilter) && statusFilter != "Tất cả")
        {
            appointments = appointments
                .Where(a => string.Equals(a.Status, statusFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var kw = search.Trim();
            appointments = appointments.Where(a =>
                a.Code.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                a.CustomerName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                a.CustomerPhone.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                a.ServicesSummary.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                a.StaffSummary.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return appointments;
    }

    public (bool Success, string Message, int AppointmentId) CreateAppointment(
        int? customerId,
        string? walkInName,
        string? walkInPhone,
        DateTime scheduledAt,
        string initialStatus,
        List<(int ServiceId, int StaffId)> selectedItems,
        int? createdByUserId = null,
        UserAccount? actor = null)
    {
        if (actor != null && actor.Role is not (UserRole.Manager or UserRole.Receptionist))
            return (false, "Chỉ Quản lý tiệm hoặc Lễ tân mới có quyền tạo lịch hẹn.", 0);

        if (selectedItems.Count == 0)
            return (false, "Vui lòng chọn ít nhất 1 dịch vụ cho lịch hẹn.", 0);

        if (!customerId.HasValue && !string.IsNullOrWhiteSpace(walkInPhone) && !IsValidPhone(walkInPhone))
            return (false, "Số điện thoại khách vãng lai không hợp lệ (cần 9–12 chữ số).", 0);

        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        var services = GetServices().ToDictionary(s => s.Id);
        var activeStaff = GetStaff().ToDictionary(s => s.Id);
        var details = new List<AppointmentDetail>();

        foreach (var (serviceId, staffId) in selectedItems)
        {
            if (!services.TryGetValue(serviceId, out var svc))
                return (false, "Dịch vụ được chọn không tồn tại.", 0);

            if (!activeStaff.TryGetValue(staffId, out var st))
                return (false, "Kỹ thuật viên được chọn không tồn tại hoặc đã ngừng làm việc.", 0);

            if (string.Equals(st.Status, "Nghỉ phép", StringComparison.OrdinalIgnoreCase))
                return (false, $"KTV {st.FullName} đang nghỉ phép, không thể phân công lịch hẹn.", 0);

            var commissionAmount = Math.Round(svc.Price * svc.CommissionPercent / 100m, 0);
            details.Add(new AppointmentDetail
            {
                ServiceId = svc.Id,
                StaffId = staffId,
                ServicePrice = svc.Price,
                CommissionPercent = svc.CommissionPercent,
                CommissionAmount = commissionAmount
            });
        }

        // Kiểm tra trùng khoảng thời gian [start, start + duration) theo từng KTV trong ngày
        var requestedByStaff = details
            .GroupBy(d => d.StaffId)
            .ToDictionary(g => g.Key, g => Math.Max(1, g.Sum(d => services[d.ServiceId].DurationMinutes)));

        var existingIntervals = new Dictionary<(int ApptId, int StaffId), (string Code, DateTime Start, int Duration)>();
        using (var conflictCmd = conn.CreateCommand())
        {
            conflictCmd.Transaction = tx;
            conflictCmd.CommandText = """
                SELECT a.Id, a.Code, a.ScheduledAt, d.StaffId, s.DurationMinutes
                FROM Appointments a
                INNER JOIN AppointmentDetails d ON d.AppointmentId = a.Id
                INNER JOIN Services s ON s.Id = d.ServiceId
                WHERE a.Status NOT IN ('Hoàn thành', 'Đã hủy');
                """;
            using var reader = conflictCmd.ExecuteReader();
            while (reader.Read())
            {
                var apptId = reader.GetInt32(0);
                var code = reader.GetString(1);
                var start = ParseDate(reader.GetString(2));
                if (start.Date != scheduledAt.Date) continue;

                var stId = reader.GetInt32(3);
                if (!requestedByStaff.ContainsKey(stId)) continue;

                var dur = Math.Max(1, reader.GetInt32(4));
                var key = (apptId, stId);
                if (existingIntervals.TryGetValue(key, out var existing))
                {
                    existingIntervals[key] = (existing.Code, existing.Start, existing.Duration + dur);
                }
                else
                {
                    existingIntervals[key] = (code, start, dur);
                }
            }
        }

        foreach (var kv in existingIntervals)
        {
            var staffId = kv.Key.StaffId;
            var newStart = scheduledAt;
            var newEnd = scheduledAt.AddMinutes(requestedByStaff[staffId]);
            var existStart = kv.Value.Start;
            var existEnd = existStart.AddMinutes(Math.Max(1, kv.Value.Duration));

            if (newStart < existEnd && existStart < newEnd)
            {
                var staffName = activeStaff[staffId].FullName;
                return (false, $"KTV {staffName} đã có lịch {kv.Value.Code} ({existStart:HH:mm}–{existEnd:HH:mm}). Vui lòng chọn giờ hoặc KTV khác.", 0);
            }
        }

        var subtotal = details.Sum(d => d.ServicePrice);
        var totalCommission = details.Sum(d => d.CommissionAmount);
        var nextCode = GenerateNextAppointmentCode(conn, tx);
        var status = string.IsNullOrWhiteSpace(initialStatus) ? "Chờ phục vụ" : initialStatus;
        var cleanWalkInName = customerId.HasValue
            ? null
            : (string.IsNullOrWhiteSpace(walkInName) ? "Khách vãng lai" : walkInName.Trim());
        var cleanWalkInPhone = customerId.HasValue || string.IsNullOrWhiteSpace(walkInPhone)
            ? null
            : walkInPhone.Trim();

        using var insertAppt = conn.CreateCommand();
        insertAppt.Transaction = tx;
        insertAppt.CommandText = """
            INSERT INTO Appointments
                (Code, CustomerId, WalkInName, WalkInPhone, ScheduledAt, Status, UseRewardPoints, UsedPoints, DiscountAmount, SubtotalAmount, TotalAmount, TotalCommission, IsPaid, CreatedByUserId)
            VALUES
                (@code, @cid, @wname, @wphone, @time, @status, 0, 0, 0, @sub, @total, @comm, 0, @uid);
            SELECT last_insert_rowid();
            """;
        insertAppt.Parameters.AddWithValue("@code", nextCode);
        insertAppt.Parameters.AddWithValue("@cid", (object?)customerId ?? DBNull.Value);
        insertAppt.Parameters.AddWithValue("@wname", (object?)cleanWalkInName ?? DBNull.Value);
        insertAppt.Parameters.AddWithValue("@wphone", (object?)cleanWalkInPhone ?? DBNull.Value);
        insertAppt.Parameters.AddWithValue("@time", scheduledAt.ToString("O"));
        insertAppt.Parameters.AddWithValue("@status", status);
        insertAppt.Parameters.AddWithValue("@sub", (double)subtotal);
        insertAppt.Parameters.AddWithValue("@total", (double)subtotal);
        insertAppt.Parameters.AddWithValue("@comm", (double)totalCommission);
        insertAppt.Parameters.AddWithValue("@uid", (object?)createdByUserId ?? DBNull.Value);

        var appointmentId = Convert.ToInt32(insertAppt.ExecuteScalar());

        foreach (var d in details)
        {
            using var insertDetail = conn.CreateCommand();
            insertDetail.Transaction = tx;
            insertDetail.CommandText = """
                INSERT INTO AppointmentDetails (AppointmentId, ServiceId, StaffId, ServicePrice, CommissionPercent, CommissionAmount)
                VALUES (@aid, @sid, @stid, @price, @pct, @comm);
                """;
            insertDetail.Parameters.AddWithValue("@aid", appointmentId);
            insertDetail.Parameters.AddWithValue("@sid", d.ServiceId);
            insertDetail.Parameters.AddWithValue("@stid", d.StaffId);
            insertDetail.Parameters.AddWithValue("@price", (double)d.ServicePrice);
            insertDetail.Parameters.AddWithValue("@pct", (double)d.CommissionPercent);
            insertDetail.Parameters.AddWithValue("@comm", (double)d.CommissionAmount);
            insertDetail.ExecuteNonQuery();
        }

        tx.Commit();
        return (true, $"Đã tạo lịch hẹn {nextCode}.", appointmentId);
    }

    public (bool Success, string Message) UpdateAppointmentStatus(int appointmentId, string newStatus, UserAccount? actor = null)
    {
        if (actor != null)
        {
            if (actor.Role == UserRole.Admin)
                return (false, "Quản trị viên IT chỉ có quyền xem lịch hẹn.");

            if (actor.Role == UserRole.Technician && newStatus == "Hoàn thành")
                return (false, "Kỹ thuật viên không được tự chốt hoàn thành hóa đơn.");
        }

        using var conn = OpenConnection();

        if (actor?.Role == UserRole.Technician)
        {
            using var assignCmd = conn.CreateCommand();
            assignCmd.CommandText = "SELECT COUNT(*) FROM AppointmentDetails WHERE AppointmentId = @aid AND StaffId = @sid;";
            assignCmd.Parameters.AddWithValue("@aid", appointmentId);
            assignCmd.Parameters.AddWithValue("@sid", (object?)actor.StaffId ?? -1);
            if (Convert.ToInt32(assignCmd.ExecuteScalar()) == 0)
                return (false, "Bạn chỉ được cập nhật trạng thái các lịch hẹn được phân công cho mình.");
        }

        using var checkCmd = conn.CreateCommand();
        checkCmd.CommandText = "SELECT IsPaid, Status FROM Appointments WHERE Id = @id;";
        checkCmd.Parameters.AddWithValue("@id", appointmentId);

        using var reader = checkCmd.ExecuteReader();
        if (!reader.Read()) return (false, "Không tìm thấy lịch hẹn.");

        var isPaid = reader.GetInt32(0) == 1;
        var currentStatus = reader.GetString(1);

        if (currentStatus == "Đã hủy")
            return (false, "Lịch hẹn này đã bị hủy, không thể thay đổi trạng thái.");

        if (currentStatus == "Hoàn thành" && isPaid)
            return (false, "Lịch hẹn đã hoàn thành và thanh toán.");

        if (newStatus == "Hoàn thành" && !isPaid)
            return (false, "Vui lòng bấm Thanh toán hóa đơn trước khi hoàn thành lịch hẹn.");

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Appointments SET Status = @status WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@status", newStatus);
        cmd.Parameters.AddWithValue("@id", appointmentId);
        cmd.ExecuteNonQuery();

        return (true, $"Đã chuyển trạng thái sang \"{newStatus}\".");
    }

    public (bool Success, string Message) CancelAppointment(int appointmentId, UserAccount? actor = null)
    {
        if (actor != null && actor.Role != UserRole.Manager)
            return (false, "Chỉ Quản lý tiệm mới có quyền hủy lịch hẹn.");

        using var conn = OpenConnection();
        using var checkCmd = conn.CreateCommand();
        checkCmd.CommandText = "SELECT Code, IsPaid, Status FROM Appointments WHERE Id = @id;";
        checkCmd.Parameters.AddWithValue("@id", appointmentId);

        using var reader = checkCmd.ExecuteReader();
        if (!reader.Read()) return (false, "Không tìm thấy lịch hẹn.");

        var code = reader.GetString(0);
        var isPaid = reader.GetInt32(1) == 1;
        var status = reader.GetString(2);

        if (isPaid)
            return (false, $"Không thể hủy lịch hẹn {code} vì hóa đơn đã thanh toán.");
        if (status == "Hoàn thành")
            return (false, $"Lịch hẹn {code} đã hoàn thành, không thể hủy.");
        if (status == "Đã hủy")
            return (false, $"Lịch hẹn {code} đã được hủy trước đó.");

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Appointments SET Status = 'Đã hủy' WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@id", appointmentId);
        cmd.ExecuteNonQuery();

        return (true, $"Đã hủy lịch hẹn {code}.");
    }

    /// <summary>
    /// Thanh toán lịch hẹn trong 1 SQLite Transaction:
    /// chốt hóa đơn, cộng hoa hồng cho nhân viên, trừ/cộng điểm + nâng hạng khách hàng và ghi lịch sử điểm.
    /// </summary>
    public (bool Success, string Message) CheckoutAppointment(int appointmentId, bool useRewardPoints, int? voucherId = null, UserAccount? actor = null)
    {
        if (actor != null && actor.Role is not (UserRole.Manager or UserRole.Receptionist))
            return (false, "Chỉ Quản lý tiệm hoặc Lễ tân mới có quyền xác nhận thanh toán.");

        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        string code;
        int? customerId;
        bool isPaid;
        string status;
        int customerPoints;
        decimal customerTotalSpent;

        using (var apptCmd = conn.CreateCommand())
        {
            apptCmd.Transaction = tx;
            apptCmd.CommandText = """
                SELECT a.Code, a.CustomerId, a.IsPaid, a.Status, IFNULL(c.Points, 0), IFNULL(c.TotalSpent, 0)
                FROM Appointments a
                LEFT JOIN Customers c ON c.Id = a.CustomerId
                WHERE a.Id = @id;
                """;
            apptCmd.Parameters.AddWithValue("@id", appointmentId);

            using var reader = apptCmd.ExecuteReader();
            if (!reader.Read())
                return (false, "Không tìm thấy lịch hẹn.");

            code = reader.GetString(0);
            customerId = reader.IsDBNull(1) ? null : reader.GetInt32(1);
            isPaid = reader.GetInt32(2) == 1;
            status = reader.GetString(3);
            customerPoints = reader.GetInt32(4);
            customerTotalSpent = Convert.ToDecimal(reader.GetDouble(5));
        }

        if (status == "Đã hủy")
            return (false, $"Không thể thanh toán lịch hẹn {code} đã bị hủy.");

        if (isPaid)
            return (false, $"Lịch hẹn {code} đã được thanh toán trước đó.");

        var details = new List<(int StaffId, decimal Price, decimal Commission)>();
        using (var detailCmd = conn.CreateCommand())
        {
            detailCmd.Transaction = tx;
            detailCmd.CommandText = """
                SELECT StaffId, ServicePrice, CommissionAmount
                FROM AppointmentDetails
                WHERE AppointmentId = @id;
                """;
            detailCmd.Parameters.AddWithValue("@id", appointmentId);

            using var reader = detailCmd.ExecuteReader();
            while (reader.Read())
            {
                details.Add((
                    reader.GetInt32(0),
                    Convert.ToDecimal(reader.GetDouble(1)),
                    Convert.ToDecimal(reader.GetDouble(2))
                ));
            }
        }

        if (details.Count == 0)
            return (false, "Lịch hẹn chưa có dịch vụ nào để thanh toán.");

        var subtotal = details.Sum(d => d.Price);
        var totalCommission = details.Sum(d => d.Commission);
        var applyRewardPoints = customerId.HasValue && useRewardPoints;
        if (customerId.HasValue && voucherId.HasValue && applyRewardPoints)
            return (false, "Mỗi hóa đơn chỉ được áp dụng 1 ưu đãi (chọn Voucher hoặc đổi 500 điểm trực tiếp).");

        var usedPoints = 0;
        decimal discount = 0;

        if (customerId.HasValue && voucherId.HasValue)
        {
            using var vCmd = conn.CreateCommand();
            vCmd.Transaction = tx;
            vCmd.CommandText = """
                SELECT DiscountAmount, IsUsed
                FROM CustomerVouchers
                WHERE Id = @vid AND CustomerId = @cid;
                """;
            vCmd.Parameters.AddWithValue("@vid", voucherId.Value);
            vCmd.Parameters.AddWithValue("@cid", customerId.Value);

            using var vReader = vCmd.ExecuteReader();
            if (!vReader.Read())
                return (false, "Voucher được chọn không thuộc về khách hàng này.");
            if (vReader.GetInt32(1) == 1)
                return (false, "Voucher này đã được sử dụng trước đó.");

            discount += Convert.ToDecimal(vReader.GetDouble(0));
        }

        if (applyRewardPoints)
        {
            if (customerPoints < RedeemPointsRequired)
                return (false, $"Khách hàng mới có {customerPoints} điểm, cần tối thiểu {RedeemPointsRequired} điểm để đổi ưu đãi.");

            usedPoints = RedeemPointsRequired;
            discount += RedeemDiscountAmount;
        }

        discount = Math.Min(discount, subtotal);
        var finalTotal = Math.Max(0m, subtotal - discount);
        var earnedPoints = customerId.HasValue ? (int)(finalTotal / EarnPointPerAmount) : 0;

        // 1. Chốt thanh toán hóa đơn (giữ nguyên tiến độ phục vụ để hoàn thành tách riêng)
        using (var updateAppt = conn.CreateCommand())
        {
            updateAppt.Transaction = tx;
            updateAppt.CommandText = """
                UPDATE Appointments
                SET IsPaid = 1,
                    UseRewardPoints = @usePts,
                    UsedPoints = @usedPts,
                    DiscountAmount = @discount,
                    SubtotalAmount = @subtotal,
                    TotalAmount = @total,
                    TotalCommission = @comm
                WHERE Id = @id;
                """;
            updateAppt.Parameters.AddWithValue("@id", appointmentId);
            updateAppt.Parameters.AddWithValue("@usePts", applyRewardPoints ? 1 : 0);
            updateAppt.Parameters.AddWithValue("@usedPts", usedPoints);
            updateAppt.Parameters.AddWithValue("@discount", (double)discount);
            updateAppt.Parameters.AddWithValue("@subtotal", (double)subtotal);
            updateAppt.Parameters.AddWithValue("@total", (double)finalTotal);
            updateAppt.Parameters.AddWithValue("@comm", (double)totalCommission);
            updateAppt.ExecuteNonQuery();
        }

        // 2. Cộng lượt phục vụ & hoa hồng cho từng nhân viên
        foreach (var staffGroup in details.GroupBy(d => d.StaffId))
        {
            using var updateStaff = conn.CreateCommand();
            updateStaff.Transaction = tx;
            updateStaff.CommandText = """
                UPDATE Staff
                SET ServiceCount = ServiceCount + @cnt,
                    TotalCommission = TotalCommission + @comm
                WHERE Id = @sid;
                """;
            updateStaff.Parameters.AddWithValue("@sid", staffGroup.Key);
            updateStaff.Parameters.AddWithValue("@cnt", staffGroup.Count());
            updateStaff.Parameters.AddWithValue("@comm", (double)staffGroup.Sum(x => x.Commission));
            updateStaff.ExecuteNonQuery();
        }

        // 3. Nếu là Hội viên thì đánh dấu voucher đã dùng (nếu có), cập nhật điểm, tổng chi tiêu & hạng + ghi lịch sử
        if (customerId.HasValue)
        {
            var now = DateTime.Now.ToString("O");

            if (voucherId.HasValue)
            {
                using var useVoucherCmd = conn.CreateCommand();
                useVoucherCmd.Transaction = tx;
                useVoucherCmd.CommandText = """
                    UPDATE CustomerVouchers
                    SET IsUsed = 1,
                        UsedAppointmentId = @aid,
                        UsedAt = @now
                    WHERE Id = @vid;
                    """;
                useVoucherCmd.Parameters.AddWithValue("@aid", appointmentId);
                useVoucherCmd.Parameters.AddWithValue("@now", now);
                useVoucherCmd.Parameters.AddWithValue("@vid", voucherId.Value);
                useVoucherCmd.ExecuteNonQuery();
            }

            var newPoints = customerPoints - usedPoints + earnedPoints;
            var newTotalSpent = customerTotalSpent + finalTotal;
            var newTier = Customer.CalculateTier(newTotalSpent);

            using (var updateCustomer = conn.CreateCommand())
            {
                updateCustomer.Transaction = tx;
                updateCustomer.CommandText = """
                    UPDATE Customers
                    SET Points = @pts,
                        TotalSpent = @spent,
                        Tier = @tier
                    WHERE Id = @cid;
                    """;
                updateCustomer.Parameters.AddWithValue("@cid", customerId.Value);
                updateCustomer.Parameters.AddWithValue("@pts", newPoints);
                updateCustomer.Parameters.AddWithValue("@spent", (double)newTotalSpent);
                updateCustomer.Parameters.AddWithValue("@tier", newTier);
                updateCustomer.ExecuteNonQuery();
            }

            if (usedPoints > 0)
            {
                InsertPointLog(conn, tx, customerId.Value, appointmentId, $"Đổi ưu đãi tại hóa đơn {code}", -usedPoints, now);
            }

            if (earnedPoints > 0)
            {
                InsertPointLog(conn, tx, customerId.Value, appointmentId, $"Thanh toán hóa đơn {code}", earnedPoints, now);
            }
        }

        tx.Commit();
        var successMsg = customerId.HasValue
            ? $"Thanh toán {code} thành công! Tổng thu {finalTotal:N0} ₫ (+{earnedPoints} điểm).".Replace(',', '.')
            : $"Thanh toán {code} (Khách vãng lai) thành công! Tổng thu {finalTotal:N0} ₫.".Replace(',', '.');
        return (true, successMsg);
    }

    // =========================================================================
    // HELPERS
    // =========================================================================

    private static void InsertPointLog(SqliteConnection conn, SqliteTransaction tx, int customerId, int appointmentId, string description, int delta, string createdAt)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO PointTransactions (CustomerId, AppointmentId, Description, PointsDelta, CreatedAt)
            VALUES (@cid, @aid, @desc, @delta, @now);
            """;
        cmd.Parameters.AddWithValue("@cid", customerId);
        cmd.Parameters.AddWithValue("@aid", appointmentId);
        cmd.Parameters.AddWithValue("@desc", description);
        cmd.Parameters.AddWithValue("@delta", delta);
        cmd.Parameters.AddWithValue("@now", createdAt);
        cmd.ExecuteNonQuery();
    }

    private static string GenerateNextAppointmentCode(SqliteConnection conn, SqliteTransaction tx)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT IFNULL(MAX(Id), 100) FROM Appointments;";
        var maxId = Convert.ToInt32(cmd.ExecuteScalar());
        return $"#LH-{100 + maxId + 1}";
    }

    private static Dictionary<int, List<AppointmentDetail>> LoadDetailsByAppointmentId(SqliteConnection conn)
    {
        var map = new Dictionary<int, List<AppointmentDetail>>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT d.Id, d.AppointmentId, d.ServiceId, s.Name, d.StaffId, st.FullName,
                   d.ServicePrice, d.CommissionPercent, d.CommissionAmount
            FROM AppointmentDetails d
            INNER JOIN Services s ON s.Id = d.ServiceId
            INNER JOIN Staff st ON st.Id = d.StaffId
            ORDER BY d.Id ASC;
            """;

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var detail = new AppointmentDetail
            {
                Id = reader.GetInt32(0),
                AppointmentId = reader.GetInt32(1),
                ServiceId = reader.GetInt32(2),
                ServiceName = reader.GetString(3),
                StaffId = reader.GetInt32(4),
                StaffName = reader.GetString(5),
                ServicePrice = Convert.ToDecimal(reader.GetDouble(6)),
                CommissionPercent = Convert.ToDecimal(reader.GetDouble(7)),
                CommissionAmount = Convert.ToDecimal(reader.GetDouble(8))
            };

            if (!map.TryGetValue(detail.AppointmentId, out var list))
            {
                list = [];
                map[detail.AppointmentId] = list;
            }
            list.Add(detail);
        }

        return map;
    }

    private static UserAccount ReadUser(SqliteDataReader reader)
    {
        return new UserAccount
        {
            Id = reader.GetInt32(0),
            Username = reader.GetString(1),
            PasswordHash = reader.GetString(2),
            FullName = reader.GetString(3),
            Role = (UserRole)reader.GetInt32(4),
            StaffId = reader.IsDBNull(5) ? null : reader.GetInt32(5),
            IsActive = reader.GetInt32(6) == 1,
            CreatedAt = ParseDate(reader.GetString(7))
        };
    }

    private static bool IsValidPhone(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        var allowedOnly = phone.All(c => char.IsDigit(c) || c is ' ' or '-' or '.' or '+');
        return allowedOnly && digits.Length is >= 9 and <= 12;
    }

    private static DateTime ParseDate(string iso)
    {
        return DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt)
            ? dt
            : DateTime.Now;
    }
}
