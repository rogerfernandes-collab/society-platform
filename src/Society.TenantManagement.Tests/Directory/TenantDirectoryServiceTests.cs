using Society.TenantManagement.Application.Directory;
using Society.TenantManagement.Application.Provisioning;

namespace Society.TenantManagement.Tests.Directory;

public sealed class TenantDirectoryServiceTests
{
    [Fact]
    public async Task Create_requires_product_admin()
    {
        var store = new Store();
        var service = new TenantDirectoryService(store, new Admin(false), global::Society.TenantManagement.Tests.TestUnitOfWork.Instance);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CreateAsync(new("Name", "trust", "a@example.com"), "actor", CancellationToken.None));
        Assert.False(store.Created);
    }

    [Theory]
    [InlineData("", "trust", "a@example.com")]
    [InlineData("Name", "company", "a@example.com")]
    [InlineData("Name", "trust", "invalid")]
    public async Task Create_rejects_invalid_input(string name, string type, string email)
    {
        var store = new Store();
        var service = new TenantDirectoryService(store, new Admin(true), global::Society.TenantManagement.Tests.TestUnitOfWork.Instance);
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(new(name, type, email), "actor", CancellationToken.None));
        Assert.False(store.Created);
    }

    [Fact]
    public async Task Create_normalizes_input_and_returns_pending_tenant()
    {
        var store = new Store();
        var result = await new TenantDirectoryService(store, new Admin(true), global::Society.TenantManagement.Tests.TestUnitOfWork.Instance)
            .CreateAsync(new(" Name ", " TRUST ", " Admin@Example.COM "), "actor", CancellationToken.None);
        Assert.True(store.Created);
        Assert.Equal("Name", result.Name);
        Assert.Equal("trust", result.EntityType);
        Assert.Equal("pending", result.Status);
        Assert.Equal("admin@example.com", store.Email);
    }

    [Fact]
    public async Task List_requires_product_admin()
    {
        var service = new TenantDirectoryService(new Store(), new Admin(false), global::Society.TenantManagement.Tests.TestUnitOfWork.Instance);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ListAsync("actor", CancellationToken.None));
    }

    private sealed class Admin(bool allowed) : IProductAdminAccess
    {
        public Task<bool> IsAllowedAsync(string subject, CancellationToken ct) => Task.FromResult(allowed);
    }

    private sealed class Store : ITenantDirectoryStore
    {
        public bool Created { get; private set; }
        public string? Email { get; private set; }
        public Task<IReadOnlyList<TenantSummary>> ListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<TenantSummary>>([]);
        public Task<TenantSummary> CreateAsync(string name, string entityType, string email, string actor, CancellationToken ct)
        { Created = true; Email = email; return Task.FromResult(new TenantSummary(Guid.NewGuid(), name, entityType, "pending", "pending")); }
        public Task<IReadOnlyList<TenantMembershipSummary>> ListMembershipsAsync(string subject, CancellationToken ct) => Task.FromResult<IReadOnlyList<TenantMembershipSummary>>([]);
        public Task<IReadOnlyList<Guid>> AcceptInvitationsAsync(string subject, string? verifiedEmail, CancellationToken ct) => Task.FromResult<IReadOnlyList<Guid>>([]);
        public Task<TenantAccess?> GetAccessAsync(Guid tenantId, string subject, CancellationToken ct) => Task.FromResult<TenantAccess?>(null);
    }
}
