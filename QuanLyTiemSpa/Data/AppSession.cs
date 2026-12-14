using QuanLyTiemSpa.Models;

namespace QuanLyTiemSpa.Data;

/// <summary>
/// Lưu phiên đăng nhập hiện tại của người dùng trong suốt thời gian chạy app.
/// </summary>
public static class AppSession
{
    public static UserAccount? CurrentUser { get; set; }

    public static bool IsAdmin => CurrentUser?.Role == UserRole.Admin;
    public static bool IsManager => CurrentUser?.Role == UserRole.Manager;
    public static bool CanManageAccounts => CurrentUser?.Role is UserRole.Admin or UserRole.Manager;
    public static bool IsReceptionist => CurrentUser?.Role == UserRole.Receptionist;
    public static bool IsTechnician => CurrentUser?.Role == UserRole.Technician;
}
