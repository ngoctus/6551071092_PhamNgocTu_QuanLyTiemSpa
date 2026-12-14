using System;
using System.Linq;

namespace QuanLyTiemSpa.Models;

/// <summary>
/// Thông tin kỹ thuật viên / nhân viên phục vụ và hoa hồng tích lũy.
/// </summary>
public class StaffMember
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Specialty { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Status { get; set; } = "Đang rảnh";
    public int ServiceCount { get; set; }
    public decimal TotalCommission { get; set; }
    public bool IsActive { get; set; } = true;

    public string FormattedCommission => $"{TotalCommission:N0} ₫".Replace(',', '.');

    public string Initials
    {
        get
        {
            var parts = FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "NV";
            if (parts.Length == 1) return parts[0][..1].ToUpperInvariant();
            return string.Concat(parts[^2][0], parts[^1][0]).ToUpperInvariant();
        }
    }
}
