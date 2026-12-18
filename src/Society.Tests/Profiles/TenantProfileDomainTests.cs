using Society.Domain.Profiles;
using Xunit;

namespace Society.Tests.Profiles;

public sealed class TenantProfileDomainTests
{
    [Fact]
    public void Update_validates_and_copies_input_collections()
    {
        var registrations = new List<ProfileRegistration>
        {
            new("maharashtra-public-trust", "123", "Authority", new DateOnly(2025, 1, 1))
        };
        var profile = TenantProfile.Update(Guid.NewGuid(), " Example ", " TRUST ", [], [], registrations, 1);
        registrations.Clear();
        Assert.Equal("Example", profile.DisplayName);
        Assert.Equal("trust", profile.EntityType);
        Assert.Single(profile.Registrations);
    }

    [Fact]
    public void Update_rejects_missing_registration_and_version()
    {
        Assert.Throws<ProfileValidationException>(() => TenantProfile.Update(Guid.NewGuid(), "Example", "trust", [], [], [], 1));
        var registrations = new[] { new ProfileRegistration("maharashtra-public-trust", "123", "Authority", new DateOnly(2025, 1, 1)) };
        Assert.Throws<ProfileValidationException>(() => TenantProfile.Update(Guid.NewGuid(), "Example", "trust", [], [], registrations, 0));
    }
}
