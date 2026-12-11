using System.Security.Cryptography;
using System.Text;

namespace DienChiNhanh.Core.Security;

/// <summary>
/// Mã hóa đối xứng AES-256-GCM phục vụ lưu và giải mã mật khẩu cho riêng Quản trị viên xem/quản lý.
/// </summary>
public static class PasswordProtector
{
    private const string Prefix = "enc1";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const string DefaultVaultSecret = "ElectricityBillProMax::DienChiNhanh::VaultKey::2026!";

    public static string Protect(string plaintext)
    {
        ArgumentException.ThrowIfNullOrEmpty(plaintext);

        var key = DeriveKey();
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plainBytes, cipherBytes, tag);

        return $"{Prefix}${Convert.ToBase64String(nonce)}${Convert.ToBase64String(tag)}${Convert.ToBase64String(cipherBytes)}";
    }

    public static string? TryUnprotect(string? protectedValue)
    {
        if (string.IsNullOrWhiteSpace(protectedValue))
        {
            return null;
        }

        var parts = protectedValue.Split('$');
        if (parts.Length != 4 || !string.Equals(parts[0], Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            var nonce = Convert.FromBase64String(parts[1]);
            var tag = Convert.FromBase64String(parts[2]);
            var cipherBytes = Convert.FromBase64String(parts[3]);
            if (nonce.Length != NonceSize || tag.Length != TagSize)
            {
                return null;
            }

            var plainBytes = new byte[cipherBytes.Length];
            var key = DeriveKey();
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, cipherBytes, tag, plainBytes);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch
        {
            return null;
        }
    }

    private static byte[] DeriveKey()
    {
        var envKey = Environment.GetEnvironmentVariable("DIENCHINHANH_PASSWORD_VAULT_KEY");
        var secret = string.IsNullOrWhiteSpace(envKey) ? DefaultVaultSecret : envKey.Trim();
        return SHA256.HashData(Encoding.UTF8.GetBytes(secret));
    }
}
