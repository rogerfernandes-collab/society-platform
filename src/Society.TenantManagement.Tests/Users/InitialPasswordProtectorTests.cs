using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Society.TenantManagement.Infrastructure.Identity;

namespace Society.TenantManagement.Tests.Users;

public sealed class InitialPasswordProtectorTests
{
    private static InitialPasswordProtector Create() => new(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["IdentityProvisioning:EncryptionKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        }).Build());

    [Fact]
    public void Protect_round_trips_and_binds_to_invitation()
    {
        var protector = Create();
        var id = Guid.NewGuid();
        const string password = "TemporaryPassword123!";
        var encrypted = protector.Protect(id, password);
        Assert.DoesNotContain(password, encrypted);
        Assert.NotEqual(encrypted, protector.Protect(id, password));
        Assert.Equal(password, protector.Unprotect(id, encrypted));
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(Guid.NewGuid(), encrypted));
    }
}
