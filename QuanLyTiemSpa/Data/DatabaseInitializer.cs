using System;
using System.IO;
using Microsoft.Data.Sqlite;
using QuanLyTiemSpa.Models;

namespace QuanLyTiemSpa.Data;

/// <summary>
/// Khởi tạo file SQLite, tạo bảng quan hệ và nạp dữ liệu mẫu ban đầu cho Aura Spa.
/// </summary>
public static class DatabaseInitializer
{
    public static string DefaultDbPath => Path.Combine(AppContext.BaseDirectory, "Data", "auraspa.db");

    public static SqliteConnection CreateConnection(string? dbPath = null)
    {
        var path = dbPath ?? DefaultDbPath;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var connection = new SqliteConnection($"Data Source={path}");
        connection.Open();

        using var pragmaCmd = connection.CreateCommand();
        pragmaCmd.CommandText = "PRAGMA foreign_keys = ON;";
        pragmaCmd.ExecuteNonQuery();

        return connection;
    }

    public static void Initialize(string? dbPath = null)
    {
        using var conn = CreateConnection(dbPath);
        CreateSchema(conn);
        MigrateAppointmentsWalkIn(conn);
        MigrateLegacyRoles(conn);
        MigrateCustomersIsActive(conn);
        SeedIfEmpty(conn);
        SeedSampleVouchersIfEmpty(conn);
    }

    /// <summary>
    /// Khôi phục toàn bộ dữ liệu về trạng thái mẫu ban đầu (giữ nguyên schema).
    /// </summary>
    public static void ResetToSampleData(string? dbPath = null)
    {
        using var conn = CreateConnection(dbPath);
        CreateSchema(conn);

        using (var tx = conn.BeginTransaction())
        {
            ExecuteNonQuery(conn, tx, """
                DELETE FROM CustomerVouchers;
                DELETE FROM PointTransactions;
                DELETE FROM AppointmentDetails;
                DELETE FROM Appointments;
                DELETE FROM Customers;
                DELETE FROM Users;
                DELETE FROM Staff;
                DELETE FROM Services;
                DELETE FROM sqlite_sequence;
                """);
            tx.Commit();
        }

        SeedIfEmpty(conn);
        SeedSampleVouchersIfEmpty(conn);
    }

    private static void SeedSampleVouchersIfEmpty(SqliteConnection conn)
    {
        using var checkCmd = conn.CreateCommand();
        checkCmd.CommandText = "SELECT COUNT(*) FROM CustomerVouchers;";
        if (Convert.ToInt32(checkCmd.ExecuteScalar()) > 0) return;

        var now = DateTime.Now.ToString("O");
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO CustomerVouchers (CustomerId, Title, DiscountAmount, PointsCost, IsUsed, CreatedAt)
            SELECT Id, 'Voucher giảm trực tiếp 100.000 ₫', 100000, 500, 0, @now
            FROM Customers WHERE Id = 1;

            INSERT INTO CustomerVouchers (CustomerId, Title, DiscountAmount, PointsCost, IsUsed, CreatedAt)
            SELECT Id, 'Voucher ưu đãi dịch vụ 350.000 ₫', 350000, 1000, 0, @now
            FROM Customers WHERE Id = 2;
            """;
        cmd.Parameters.AddWithValue("@now", now);
        cmd.ExecuteNonQuery();
    }

    private static void MigrateAppointmentsWalkIn(SqliteConnection conn)
    {
        var hasWalkInColumn = false;
        using (var infoCmd = conn.CreateCommand())
        {
            infoCmd.CommandText = "PRAGMA table_info(Appointments);";
            using var reader = infoCmd.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), "WalkInName", StringComparison.OrdinalIgnoreCase))
                {
                    hasWalkInColumn = true;
                    break;
                }
            }
        }

        if (hasWalkInColumn) return;

        using (var fkOff = conn.CreateCommand())
        {
            fkOff.CommandText = "PRAGMA foreign_keys = OFF;";
            fkOff.ExecuteNonQuery();
        }

        using (var tx = conn.BeginTransaction())
        {
            ExecuteNonQuery(conn, tx, """
                CREATE TABLE Appointments_new (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Code TEXT NOT NULL UNIQUE,
                    CustomerId INTEGER NULL REFERENCES Customers(Id),
                    WalkInName TEXT NULL,
                    WalkInPhone TEXT NULL,
                    ScheduledAt TEXT NOT NULL,
                    Status TEXT NOT NULL,
                    UseRewardPoints INTEGER NOT NULL DEFAULT 0,
                    UsedPoints INTEGER NOT NULL DEFAULT 0,
                    DiscountAmount REAL NOT NULL DEFAULT 0,
                    SubtotalAmount REAL NOT NULL DEFAULT 0,
                    TotalAmount REAL NOT NULL DEFAULT 0,
                    TotalCommission REAL NOT NULL DEFAULT 0,
                    IsPaid INTEGER NOT NULL DEFAULT 0,
                    CreatedByUserId INTEGER NULL REFERENCES Users(Id) ON DELETE SET NULL
                );

                INSERT INTO Appointments_new
                    (Id, Code, CustomerId, WalkInName, WalkInPhone, ScheduledAt, Status, UseRewardPoints, UsedPoints, DiscountAmount, SubtotalAmount, TotalAmount, TotalCommission, IsPaid, CreatedByUserId)
                SELECT
                    Id, Code, CustomerId, NULL, NULL, ScheduledAt, Status, UseRewardPoints, UsedPoints, DiscountAmount, SubtotalAmount, TotalAmount, TotalCommission, IsPaid, CreatedByUserId
                FROM Appointments;

                DROP TABLE Appointments;
                ALTER TABLE Appointments_new RENAME TO Appointments;
                """);
            tx.Commit();
        }

        using (var fkOn = conn.CreateCommand())
        {
            fkOn.CommandText = "PRAGMA foreign_keys = ON;";
            fkOn.ExecuteNonQuery();
        }
    }

    private static void MigrateLegacyRoles(SqliteConnection conn)
    {
        // Cập nhật tài khoản KTV cũ (gắn StaffId nhưng từng mang Role=3) sang Role=4 (Technician)
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Users SET Role = @techRole WHERE StaffId IS NOT NULL AND Role = 3;";
        cmd.Parameters.AddWithValue("@techRole", (int)UserRole.Technician);
        cmd.ExecuteNonQuery();
    }

    private static void MigrateCustomersIsActive(SqliteConnection conn)
    {
        var hasIsActive = false;
        using (var infoCmd = conn.CreateCommand())
        {
            infoCmd.CommandText = "PRAGMA table_info(Customers);";
            using var reader = infoCmd.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), "IsActive", StringComparison.OrdinalIgnoreCase))
                {
                    hasIsActive = true;
                    break;
                }
            }
        }

        if (hasIsActive) return;

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "ALTER TABLE Customers ADD COLUMN IsActive INTEGER NOT NULL DEFAULT 1;";
        cmd.ExecuteNonQuery();
    }

    private static void CreateSchema(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Services (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL,
                Category TEXT NOT NULL,
                DurationMinutes INTEGER NOT NULL CHECK (DurationMinutes > 0),
                Price REAL NOT NULL CHECK (Price >= 0),
                CommissionPercent REAL NOT NULL CHECK (CommissionPercent >= 0 AND CommissionPercent <= 100),
                IsActive INTEGER NOT NULL DEFAULT 1
            );

            CREATE TABLE IF NOT EXISTS Staff (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                FullName TEXT NOT NULL,
                Specialty TEXT NOT NULL,
                Phone TEXT NOT NULL,
                Status TEXT NOT NULL DEFAULT 'Đang rảnh',
                ServiceCount INTEGER NOT NULL DEFAULT 0,
                TotalCommission REAL NOT NULL DEFAULT 0,
                IsActive INTEGER NOT NULL DEFAULT 1
            );

            CREATE TABLE IF NOT EXISTS Users (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Username TEXT NOT NULL UNIQUE,
                PasswordHash TEXT NOT NULL,
                FullName TEXT NOT NULL,
                Role INTEGER NOT NULL,
                StaffId INTEGER NULL REFERENCES Staff(Id) ON DELETE SET NULL,
                IsActive INTEGER NOT NULL DEFAULT 1,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Customers (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                FullName TEXT NOT NULL,
                Phone TEXT NOT NULL UNIQUE,
                Points INTEGER NOT NULL DEFAULT 0,
                TotalSpent REAL NOT NULL DEFAULT 0,
                Tier TEXT NOT NULL DEFAULT 'Thành viên',
                IsActive INTEGER NOT NULL DEFAULT 1,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Appointments (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Code TEXT NOT NULL UNIQUE,
                CustomerId INTEGER NULL REFERENCES Customers(Id),
                WalkInName TEXT NULL,
                WalkInPhone TEXT NULL,
                ScheduledAt TEXT NOT NULL,
                Status TEXT NOT NULL,
                UseRewardPoints INTEGER NOT NULL DEFAULT 0,
                UsedPoints INTEGER NOT NULL DEFAULT 0,
                DiscountAmount REAL NOT NULL DEFAULT 0,
                SubtotalAmount REAL NOT NULL DEFAULT 0,
                TotalAmount REAL NOT NULL DEFAULT 0,
                TotalCommission REAL NOT NULL DEFAULT 0,
                IsPaid INTEGER NOT NULL DEFAULT 0,
                CreatedByUserId INTEGER NULL REFERENCES Users(Id) ON DELETE SET NULL
            );

            CREATE TABLE IF NOT EXISTS AppointmentDetails (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                AppointmentId INTEGER NOT NULL REFERENCES Appointments(Id) ON DELETE CASCADE,
                ServiceId INTEGER NOT NULL REFERENCES Services(Id),
                StaffId INTEGER NOT NULL REFERENCES Staff(Id),
                ServicePrice REAL NOT NULL,
                CommissionPercent REAL NOT NULL,
                CommissionAmount REAL NOT NULL
            );

            CREATE TABLE IF NOT EXISTS PointTransactions (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                CustomerId INTEGER NOT NULL REFERENCES Customers(Id) ON DELETE CASCADE,
                AppointmentId INTEGER NULL REFERENCES Appointments(Id) ON DELETE SET NULL,
                Description TEXT NOT NULL,
                PointsDelta INTEGER NOT NULL,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS CustomerVouchers (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                CustomerId INTEGER NOT NULL REFERENCES Customers(Id) ON DELETE CASCADE,
                Title TEXT NOT NULL,
                DiscountAmount REAL NOT NULL DEFAULT 0,
                PointsCost INTEGER NOT NULL,
                IsUsed INTEGER NOT NULL DEFAULT 0,
                UsedAppointmentId INTEGER NULL REFERENCES Appointments(Id) ON DELETE SET NULL,
                CreatedAt TEXT NOT NULL,
                UsedAt TEXT NULL
            );
            """;
        cmd.ExecuteNonQuery();
    }

    private static void SeedIfEmpty(SqliteConnection conn)
    {
        using var checkCmd = conn.CreateCommand();
        checkCmd.CommandText = "SELECT COUNT(*) FROM Users;";
        var userCount = Convert.ToInt32(checkCmd.ExecuteScalar());
        if (userCount > 0)
        {
            return;
        }

        using var tx = conn.BeginTransaction();

        // 1. Seed Services
        ExecuteNonQuery(conn, tx, """
            INSERT INTO Services (Id, Name, Category, DurationMinutes, Price, CommissionPercent, IsActive) VALUES
            (1, 'Chăm sóc da mặt chuyên sâu', 'Chăm sóc da', 75, 850000, 20, 1),
            (2, 'Gội đầu dưỡng sinh thảo dược', 'Tóc & Gội', 45, 350000, 15, 1),
            (3, 'Massage đá nóng thư giãn', 'Body Spa', 60, 650000, 20, 1),
            (4, 'Ủ trắng body thiên nhiên', 'Body Spa', 90, 950000, 18, 1),
            (5, 'Cắt tạo kiểu & Hấp dầu', 'Tóc & Gội', 60, 520000, 18, 1),
            (6, 'Trị liệu cổ vai gáy', 'Body Spa', 50, 480000, 20, 1);
            """);

        // 2. Seed Staff
        ExecuteNonQuery(conn, tx, """
            INSERT INTO Staff (Id, FullName, Specialty, Phone, Status, ServiceCount, TotalCommission, IsActive) VALUES
            (1, 'Trần Bảo Ngọc', 'Chuyên viên Da', '0912 334 556', 'Đang rảnh', 28, 4850000, 1),
            (2, 'Lê Thu Hà', 'Gội dưỡng sinh', '0915 221 889', 'Đang làm', 34, 3120000, 1),
            (3, 'Phạm Gia Hân', 'Trị liệu Body', '0938 667 120', 'Đang làm', 25, 3900000, 1),
            (4, 'Nguyễn Khánh Linh', 'Tạo mẫu tóc', '0908 774 319', 'Đang rảnh', 22, 2640000, 1),
            (5, 'Võ Thảo Vy', 'Chuyên viên Body', '0979 412 505', 'Đang làm', 19, 2450000, 1);
            """);

        // 3. Seed Users (4 vai trò: Admin IT, Manager, Receptionist, Technician)
        var defaultPasswordHash = PasswordHasher.Hash("123456");
        var createdAt = DateTime.Now.ToString("O");
        using (var userCmd = conn.CreateCommand())
        {
            userCmd.Transaction = tx;
            userCmd.CommandText = """
                INSERT INTO Users (Username, PasswordHash, FullName, Role, StaffId, IsActive, CreatedAt) VALUES
                ('admin', @hash, 'Quản trị viên IT', @adminRole, NULL, 1, @now),
                ('quanly', @hash, 'Quản lý Aura Spa', @managerRole, NULL, 1, @now),
                ('letan', @hash, 'Lễ tân Quầy 01', @receptionistRole, NULL, 1, @now),
                ('ngoc.ktv', @hash, 'Trần Bảo Ngọc', @technicianRole, 1, 1, @now);
                """;
            userCmd.Parameters.AddWithValue("@hash", defaultPasswordHash);
            userCmd.Parameters.AddWithValue("@adminRole", (int)UserRole.Admin);
            userCmd.Parameters.AddWithValue("@managerRole", (int)UserRole.Manager);
            userCmd.Parameters.AddWithValue("@receptionistRole", (int)UserRole.Receptionist);
            userCmd.Parameters.AddWithValue("@technicianRole", (int)UserRole.Technician);
            userCmd.Parameters.AddWithValue("@now", createdAt);
            userCmd.ExecuteNonQuery();
        }

        // 4. Seed Customers
        ExecuteNonQuery(conn, tx, $"""
            INSERT INTO Customers (Id, FullName, Phone, Points, TotalSpent, Tier, CreatedAt) VALUES
            (1, 'Nguyễn Minh Anh', '0903 456 789', 1250, 14800000, 'Hạng Vàng', '{createdAt}'),
            (2, 'Trần Thảo My', '0918 223 411', 2840, 29500000, 'Kim Cương', '{createdAt}'),
            (3, 'Phạm Quỳnh Chi', '0937 889 102', 920, 11200000, 'Hạng Vàng', '{createdAt}'),
            (4, 'Đỗ Lan Phương', '0909 112 678', 410, 5400000, 'Hạng Bạc', '{createdAt}'),
            (5, 'Lê Hoàng Nam', '0982 554 321', 320, 4150000, 'Hạng Bạc', '{createdAt}'),
            (6, 'Vũ Ngọc Hân', '0966 301 945', 180, 1950000, 'Thành viên', '{createdAt}');
            """);

        // 5. Seed Appointments (dùng ngày hôm nay để danh sách lịch hẹn hiển thị tự nhiên)
        var today = DateTime.Today;
        string AtHour(int hour, int minute) => today.AddHours(hour).AddMinutes(minute).ToString("O");

        ExecuteNonQuery(conn, tx, $"""
            INSERT INTO Appointments (Id, Code, CustomerId, ScheduledAt, Status, UseRewardPoints, UsedPoints, DiscountAmount, SubtotalAmount, TotalAmount, TotalCommission, IsPaid, CreatedByUserId) VALUES
            (1, '#LH-101', 2, '{AtHour(9, 0)}', 'Hoàn thành', 0, 0, 0, 650000, 650000, 130000, 1, 3),
            (2, '#LH-102', 5, '{AtHour(9, 30)}', 'Hoàn thành', 0, 0, 0, 350000, 350000, 52500, 1, 3),
            (3, '#LH-103', 1, '{AtHour(10, 0)}', 'Đang làm', 1, 500, 100000, 1200000, 1100000, 222500, 0, 3),
            (4, '#LH-104', 3, '{AtHour(10, 30)}', 'Đang làm', 0, 0, 0, 950000, 950000, 171000, 0, 3),
            (5, '#LH-105', 4, '{AtHour(11, 15)}', 'Chờ phục vụ', 0, 0, 0, 520000, 520000, 93600, 0, 3),
            (6, '#LH-106', 6, '{AtHour(13, 30)}', 'Chờ phục vụ', 0, 0, 0, 480000, 480000, 96000, 0, 3);
            """);

        // 6. Seed AppointmentDetails
        ExecuteNonQuery(conn, tx, """
            INSERT INTO AppointmentDetails (AppointmentId, ServiceId, StaffId, ServicePrice, CommissionPercent, CommissionAmount) VALUES
            (1, 3, 3, 650000, 20, 130000),
            (2, 2, 2, 350000, 15, 52500),
            (3, 1, 1, 850000, 20, 170000),
            (3, 2, 2, 350000, 15, 52500),
            (4, 4, 5, 950000, 18, 171000),
            (5, 5, 4, 520000, 18, 93600),
            (6, 6, 3, 480000, 20, 96000);
            """);

        // 7. Seed PointTransactions
        ExecuteNonQuery(conn, tx, $"""
            INSERT INTO PointTransactions (CustomerId, AppointmentId, Description, PointsDelta, CreatedAt) VALUES
            (1, NULL, 'Chăm sóc da mặt chuyên sâu', 85, '{today.AddDays(-13):O}'),
            (1, NULL, 'Đổi voucher giảm 100.000 ₫', -500, '{today.AddDays(-3):O}'),
            (1, NULL, 'Thanh toán hóa đơn trước đó', 110, '{today.AddDays(-1):O}'),
            (2, 1, 'Thanh toán hóa đơn #LH-101', 65, '{AtHour(9, 50)}'),
            (5, 2, 'Thanh toán hóa đơn #LH-102', 35, '{AtHour(10, 15)}');
            """);

        tx.Commit();
    }

    private static void ExecuteNonQuery(SqliteConnection conn, SqliteTransaction tx, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}
