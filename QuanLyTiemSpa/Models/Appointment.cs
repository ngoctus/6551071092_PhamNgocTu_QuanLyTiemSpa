using System;
using System.Collections.Generic;
using System.Linq;

namespace QuanLyTiemSpa.Models;

/// <summary>
/// Lịch hẹn & hóa đơn thanh toán tại quầy.
/// </summary>
public class Appointment
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public int? CustomerId { get; set; }
    public string? WalkInName { get; set; }
    public string? WalkInPhone { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerPhone { get; set; } = string.Empty;
    public string CustomerTier { get; set; } = "Thành viên";
    public int CustomerPoints { get; set; }
    public bool IsMember => CustomerId.HasValue;
    public DateTime ScheduledAt { get; set; } = DateTime.Now;
    public string Status { get; set; } = "Chờ phục vụ";
    public bool UseRewardPoints { get; set; }
    public int UsedPoints { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal SubtotalAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal TotalCommission { get; set; }
    public bool IsPaid { get; set; }
    public int? CreatedByUserId { get; set; }

    public List<AppointmentDetail> Details { get; set; } = [];

    public string TimeDisplay => ScheduledAt.ToString("HH:mm");
    public string ServicesSummary => Details.Count == 0
        ? "Chưa chọn dịch vụ"
        : string.Join(" + ", Details.Select(d => d.ServiceName));
    public string StaffSummary => Details.Count == 0
        ? "Chưa chỉ định"
        : string.Join(", ", Details.Select(d => d.StaffName).Distinct());
    public string FormattedTotal => $"{TotalAmount:N0} ₫".Replace(',', '.');
}

/// <summary>
/// Chi tiết từng dịch vụ trong một lịch hẹn, lưu snapshot giá và % hoa hồng tại thời điểm phục vụ.
/// </summary>
public class AppointmentDetail
{
    public int Id { get; set; }
    public int AppointmentId { get; set; }
    public int ServiceId { get; set; }
    public string ServiceName { get; set; } = string.Empty;
    public int StaffId { get; set; }
    public string StaffName { get; set; } = string.Empty;
    public decimal ServicePrice { get; set; }
    public decimal CommissionPercent { get; set; }
    public decimal CommissionAmount { get; set; }

    public string FormattedPrice => $"{ServicePrice:N0} ₫".Replace(',', '.');
    public string FormattedCommission => $"{CommissionAmount:N0} ₫".Replace(',', '.');
}
