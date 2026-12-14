using System;
using System.Security.Cryptography;
using System.Text;

namespace QuanLyTiemSpa.Data;

/// <summary>
/// Tiện ích băm và kiểm tra mật khẩu bằng SHA-256 (có salt cố định theo ứng dụng).
/// </summary>
public static class PasswordHasher
{
    private const string AppSalt = "AuraSpa_2026_Salt";

    public static string Hash(string plainText)
    {
        var bytes = Encoding.UTF8.GetBytes($"{AppSalt}:{plainText}");
        var hashBytes = SHA256.HashData(bytes);
        return Convert.ToHexString(hashBytes);
    }

    public static bool Verify(string plainText, string storedHash)
    {
        return string.Equals(Hash(plainText), storedHash, StringComparison.OrdinalIgnoreCase);
    }
}
