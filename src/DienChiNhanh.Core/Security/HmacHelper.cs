using System.Security.Cryptography;
using System.Text;

namespace DienChiNhanh.Core.Security;

/// <summary>
/// Tạo và xác thực chữ ký HMAC-SHA256 cho Webhook thanh toán VietQR.
/// </summary>
public static class HmacHelper
{
    public static string ComputeSha256Hex(string payload, string secret)
    {
        var keyBytes = Encoding.UTF8.GetBytes(secret);
        var dataBytes = Encoding.UTF8.GetBytes(payload);
        var hash = HMACSHA256.HashData(keyBytes, dataBytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool VerifySha256(string payload, string secret, string? providedSignature)
    {
        if (string.IsNullOrWhiteSpace(providedSignature) || string.IsNullOrEmpty(secret))
        {
            return false;
        }

        var normalized = providedSignature.Trim().ToLowerInvariant();
        if (normalized.StartsWith("sha256=", StringComparison.Ordinal))
        {
            normalized = normalized["sha256=".Length..];
        }

        var expected = ComputeSha256Hex(payload, secret);
        var expectedBytes = Encoding.ASCII.GetBytes(expected);
        var actualBytes = Encoding.ASCII.GetBytes(normalized);

        return expectedBytes.Length == actualBytes.Length &&
               CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }
}
