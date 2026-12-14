using System;

namespace QuanLyTiemSpa.Models;

/// <summary>
/// Khách hàng thành viên và thông tin tích điểm đổi ưu đãi.
/// </summary>
public class Customer
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public int Points { get; set; }
    public decimal TotalSpent { get; set; }
    public string Tier { get; set; } = "Thành viên";
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public string FormattedTotalSpent => $"{TotalSpent:N0} ₫".Replace(',', '.');
    public string PointsDisplay => $"{Points:N0} điểm".Replace(',', '.');

    /// <summary>
    /// Quy đổi hạng hội viên tự động dựa trên tổng chi tiêu tích lũy.
    /// </summary>
    public static string CalculateTier(decimal totalSpent) => totalSpent switch
    {
        >= 20_000_000m => "Kim Cương",
        >= 10_000_000m => "Hạng Vàng",
        >= 3_000_000m => "Hạng Bạc",
        _ => "Thành viên"
    };
}

/// <summary>
/// Lịch sử biến động điểm tích lũy và đổi ưu đãi của khách hàng.
/// </summary>
public class PointTransaction
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public int? AppointmentId { get; set; }
    public string Description { get; set; } = string.Empty;
    public int PointsDelta { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public string PointsDeltaDisplay => PointsDelta >= 0 ? $"+{PointsDelta:N0} điểm".Replace(',', '.') : $"{PointsDelta:N0} điểm".Replace(',', '.');
    public string DateDisplay => CreatedAt.ToString("dd/MM/yyyy");
}

/// <summary>
/// Voucher ưu đãi khách hàng đã đổi từ điểm tích lũy và có thể áp dụng khi thanh toán.
/// </summary>
public class CustomerVoucher
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public string Title { get; set; } = string.Empty;
    public decimal DiscountAmount { get; set; }
    public int PointsCost { get; set; }
    public bool IsUsed { get; set; }
    public int? UsedAppointmentId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? UsedAt { get; set; }

    public string FormattedDiscount => $"{DiscountAmount:N0} ₫".Replace(',', '.');
}
