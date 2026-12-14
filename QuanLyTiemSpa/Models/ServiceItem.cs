namespace QuanLyTiemSpa.Models;

/// <summary>
/// Dịch vụ tại tiệm tóc / spa kèm đơn giá và tỷ lệ hoa hồng cho kỹ thuật viên.
/// </summary>
public class ServiceItem
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "Chăm sóc da";
    public int DurationMinutes { get; set; } = 60;
    public decimal Price { get; set; }
    public decimal CommissionPercent { get; set; }
    public bool IsActive { get; set; } = true;

    public string FormattedPrice => $"{Price:N0} ₫".Replace(',', '.');
    public string DurationDisplay => $"{DurationMinutes} phút";
    public string CommissionDisplay => $"{CommissionPercent:0.##}%";
}
