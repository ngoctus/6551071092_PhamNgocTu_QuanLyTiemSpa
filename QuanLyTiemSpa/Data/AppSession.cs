using QuanLyTiemSpa.Models;

namespace QuanLyTiemSpa.Data;

/// <summary>
/// Lưu phiên đăng nhập hiện tại của người dùng trong suốt thời gian chạy app.
/// </summary>
public static class AppSession
{
    public static UserAccount? CurrentUser { get; set; }

    public static bool IsAdmin => CurrentUser?.Role == UserRole.Admin;
    public static bool IsManagerOrAdmin => CurrentUser?.Role is UserRole.Admin or UserRole.Manager;
}
