using Society.TenantManagement.Domain.Users;

namespace Society.TenantManagement.Tests.Users;

public sealed class TenantUserPoliciesTests
{
    [Theory]
    [InlineData("  Trustee@Example.COM ", "trustee@example.com")]
    [InlineData("a@b", "a@b")]
    public void NormalizeEmail_returns_trimmed_lowercase_address(string input, string expected) =>
        Assert.Equal(expected, TenantUserPolicies.NormalizeEmail(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("not-an-email")]
    public void NormalizeEmail_rejects_invalid_address(string? input) =>
        Assert.Null(TenantUserPolicies.NormalizeEmail(input));

    [Fact]
    public void NormalizeEmail_rejects_address_longer_than_254_characters() =>
        Assert.Null(TenantUserPolicies.NormalizeEmail($"a@{new string('x', 253)}"));

    [Theory]
    [InlineData(" READ-ONLY ", "read-only")]
    [InlineData("Write", "write")]
    public void NormalizeAccessLevel_accepts_only_supported_values(string input, string expected) =>
        Assert.Equal(expected, TenantUserPolicies.NormalizeAccessLevel(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("admin")]
    [InlineData("read_only")]
    public void NormalizeAccessLevel_rejects_unknown_values(string? input) =>
        Assert.Null(TenantUserPolicies.NormalizeAccessLevel(input));

    [Theory]
    [InlineData(false, 0, true)]
    [InlineData(false, 1, true)]
    [InlineData(true, 0, false)]
    [InlineData(true, 1, false)]
    [InlineData(true, 2, true)]
    public void CanRemoveTenantAdmin_preserves_one_active_admin(bool targetIsAdmin, int activeAdmins, bool expected) =>
        Assert.Equal(expected, TenantUserPolicies.CanRemoveTenantAdmin(targetIsAdmin, activeAdmins));
}
