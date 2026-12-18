using Society.Application.Profiles;
using Society.Domain.Profiles;
using Xunit;

namespace Society.Tests.Profiles;

public sealed class TenantProfileServiceTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly ProfileUpdate Valid = new("  Example Trust  ", " TRUST ", [], [], [new("maharashtra-public-trust", "123", "Authority", new DateOnly(2025, 1, 1))], 1);

    [Fact]
    public async Task Save_without_version_returns_conflict_without_writing()
    {
        var store = new Store();
        var result = await new TenantProfileService(new Access(new(true)), store, global::Society.Tests.TestUnitOfWork.Instance)
            .SaveAsync(Tenant, "Bearer token", Valid with { Version = 0 }, CancellationToken.None);
        Assert.Equal(ProfileResult.Conflict, result);
        Assert.False(store.Saved);
    }

    [Fact]
    public async Task Save_with_stale_version_returns_conflict()
    {
        var store = new Store { AcceptSave = false };
        var result = await new TenantProfileService(new Access(new(true)), store, global::Society.Tests.TestUnitOfWork.Instance)
            .SaveAsync(Tenant, "Bearer token", Valid, CancellationToken.None);
        Assert.Equal(ProfileResult.Conflict, result);
    }

    [Fact]
    public async Task Read_requires_membership()
    {
        var store = new Store();
        var result = await new TenantProfileService(new Access(null), store, global::Society.Tests.TestUnitOfWork.Instance).GetAsync(Tenant, "Bearer token", CancellationToken.None);
        Assert.Equal(ProfileResult.Forbidden, result.Result);
        Assert.False(store.Read);
    }

    [Fact]
    public async Task Read_returns_not_found_for_unconfigured_profile()
    {
        var result = await new TenantProfileService(new Access(new(false)), new Store(), global::Society.Tests.TestUnitOfWork.Instance).GetAsync(Tenant, "Bearer token", CancellationToken.None);
        Assert.Equal(ProfileResult.NotFound, result.Result);
    }

    [Fact]
    public async Task Read_returns_profile_for_member()
    {
        var store = new Store { Profile = TenantProfile.Restore(Tenant, "Trust", "trust", [], [], [], 1) };
        var result = await new TenantProfileService(new Access(new(false)), store, global::Society.Tests.TestUnitOfWork.Instance).GetAsync(Tenant, "Bearer token", CancellationToken.None);
        Assert.Equal(ProfileResult.Success, result.Result);
        Assert.Equal(store.Profile, result.Profile);
    }

    [Fact]
    public async Task Save_requires_tenant_admin()
    {
        var store = new Store();
        var result = await new TenantProfileService(new Access(new(false)), store, global::Society.Tests.TestUnitOfWork.Instance).SaveAsync(Tenant, "Bearer token", Valid, CancellationToken.None);
        Assert.Equal(ProfileResult.Forbidden, result);
        Assert.False(store.Saved);
    }

    [Fact]
    public async Task Save_validates_and_normalizes_profile()
    {
        var store = new Store();
        var result = await new TenantProfileService(new Access(new(true)), store, global::Society.Tests.TestUnitOfWork.Instance).SaveAsync(Tenant, "Bearer token", Valid, CancellationToken.None);
        Assert.Equal(ProfileResult.Success, result);
        Assert.True(store.Saved);
        Assert.Equal("Example Trust", store.Profile?.DisplayName);
        Assert.Equal("trust", store.Profile?.EntityType);
    }

    [Fact]
    public async Task Save_rejects_unknown_registration_without_persisting()
    {
        var store = new Store();
        var input = Valid with { Registrations = [new("unknown", "123", "Authority", new DateOnly(2025, 1, 1))] };
        var result = await new TenantProfileService(new Access(new(true)), store, global::Society.Tests.TestUnitOfWork.Instance).SaveAsync(Tenant, "Bearer token", input, CancellationToken.None);
        Assert.Equal(ProfileResult.Invalid, result);
        Assert.False(store.Saved);
    }

    [Theory]
    [InlineData("maharashtra-society")]
    [InlineData("maharashtra-public-trust")]
    [InlineData("maharashtra-private-trust")]
    public void Policy_accepts_configured_registration_types(string type)
    {
        Assert.True(TenantProfilePolicy.IsValid("Name", "trust", [], [], [new(type, "123", "Authority", new DateOnly(2025, 1, 1))]));
    }

    [Fact]
    public void Policy_rejects_incomplete_address_and_contact()
    {
        ProfileRegistration[] registrations = [new("maharashtra-public-trust", "123", "Authority", new DateOnly(2025, 1, 1))];
        Assert.False(TenantProfilePolicy.IsValid("Name", "trust", [new("registered", "", null, "", "", "", null)], [], registrations));
        Assert.False(TenantProfilePolicy.IsValid("Name", "trust", [], [new("primary", "", null, null)], registrations));
        Assert.False(TenantProfilePolicy.IsValid("Name", "trust", [], [], []));
    }

    private sealed class Access(TenantPermission? permission) : ITenantAccessVerifier
    {
        public Task<TenantPermission?> VerifyAsync(Guid tenantId, string authorization, CancellationToken ct) => Task.FromResult(permission);
    }
    private sealed class Store : ITenantProfileStore
    {
        public TenantProfile? Profile { get; set; }
        public bool Read { get; private set; }
        public bool Saved { get; private set; }
        public bool AcceptSave { get; init; } = true;
        public Task<TenantProfile?> GetAsync(Guid tenantId, CancellationToken ct) { Read = true; return Task.FromResult(Profile); }
        public Task<bool> SaveAsync(TenantProfile profile, CancellationToken ct) { if (!AcceptSave) return Task.FromResult(false); Saved = true; Profile = profile; return Task.FromResult(true); }
        public Task ProvisionAsync(Guid messageId, Guid tenantId, string name, string entityType, CancellationToken ct) => Task.CompletedTask;
    }
}
