using System;

namespace QuanLyTiemSpa.Models;

/// <summary>
/// 4 vai trò người dùng nội bộ trong hệ thống Aura Spa.
/// </summary>
public enum UserRole
{
    Admin = 1,
    Manager = 2,
    Receptionist = 3,
    Technician = 4
}

/// <summary>
/// Tài khoản đăng nhập vào ứng dụng tại quầy.
/// </summary>
public class UserAccount
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Receptionist;
    public int? StaffId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public string RoleDisplayName => Role switch
    {
        UserRole.Admin => "Quản trị viên IT",
        UserRole.Manager => "Quản lý tiệm",
        UserRole.Receptionist => "Lễ tân / Thu ngân",
        UserRole.Technician => "Kỹ thuật viên",
        _ => "Nhân viên"
    };
}
