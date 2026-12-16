using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace Society.TenantManagement.Infrastructure.Identity;

public sealed class InitialPasswordProtector
{
    private readonly byte[] key;
    public InitialPasswordProtector(IConfiguration configuration)
    {
        var encoded = configuration["IdentityProvisioning:EncryptionKey"]
            ?? throw new InvalidOperationException("Identity provisioning encryption key is required.");
        key = Convert.FromBase64String(encoded);
        if (key.Length != 32) throw new InvalidOperationException("Identity provisioning key must be 32 bytes.");
    }

    public string Protect(Guid invitationId, string password)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plain = Encoding.UTF8.GetBytes(password);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        try
        {
            using var aes = new AesGcm(key, 16);
            aes.Encrypt(nonce, plain, cipher, tag, invitationId.ToByteArray());
            return Convert.ToBase64String([.. nonce, .. tag, .. cipher]);
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    public string Unprotect(Guid invitationId, string value)
    {
        var bytes = Convert.FromBase64String(value);
        if (bytes.Length < 29) throw new CryptographicException("Invalid protected value.");
        var plain = new byte[bytes.Length - 28];
        try
        {
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(bytes.AsSpan(0, 12), bytes.AsSpan(28), bytes.AsSpan(12, 16), plain, invitationId.ToByteArray());
            return Encoding.UTF8.GetString(plain);
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
}
