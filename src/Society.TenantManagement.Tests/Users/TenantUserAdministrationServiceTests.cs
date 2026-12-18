using Society.TenantManagement.Application.Users;

namespace Society.TenantManagement.Tests.Users;

public sealed class TenantUserAdministrationServiceTests
{
    private static readonly Guid TenantId = Guid.Parse("a42ad30c-040f-4e75-9226-7a1e2e35c4ec");

    [Fact]
    public async Task ListUsers_returns_store_data_for_tenant_admin()
    {
        var store = new FakeStore { IsAdmin = true };
        var expected = new[] { new TenantUserSummary("identity-1", "user@example.com", "write", true, "active", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null) };
        store.Users = expected;

        var result = await NewService(store).ListUsersAsync(TenantId, "actor", CancellationToken.None);

        Assert.Equal(expected, result);
        Assert.Equal(1, store.ListUsersCalls);
    }

    [Fact]
    public async Task ListUsers_denies_non_admin_without_loading_users()
    {
        var store = new FakeStore();
        await Assert.ThrowsAsync<TenantUserAccessDeniedException>(() => NewService(store).ListUsersAsync(TenantId, "actor", CancellationToken.None));
        Assert.Equal(0, store.ListUsersCalls);
    }

    [Fact]
    public async Task ListInvitations_returns_store_data_for_tenant_admin()
    {
        var store = new FakeStore { IsAdmin = true };
        var expected = new[] { new TenantInvitationSummary(Guid.NewGuid(), "invite@example.com", "read-only", false, "pending", DateTimeOffset.UtcNow, null) };
        store.Invitations = expected;

        var result = await NewService(store).ListInvitationsAsync(TenantId, "actor", CancellationToken.None);

        Assert.Equal(expected, result);
        Assert.Equal(1, store.ListInvitationsCalls);
    }

    [Fact]
    public async Task ListInvitations_denies_non_admin_without_loading_invitations()
    {
        var store = new FakeStore();
        await Assert.ThrowsAsync<TenantUserAccessDeniedException>(() => NewService(store).ListInvitationsAsync(TenantId, "actor", CancellationToken.None));
        Assert.Equal(0, store.ListInvitationsCalls);
    }

    [Theory]
    [InlineData(" Trustee@Example.COM ", " WRITE ", "trustee@example.com", "write")]
    [InlineData("reader@example.com", "read-only", "reader@example.com", "read-only")]
    public async Task CreateInvitation_normalizes_input_and_calls_store(string email, string access, string normalizedEmail, string normalizedAccess)
    {
        var store = new FakeStore { IsAdmin = true };
        var input = new InvitationInput(email, access, true);

        var result = await NewService(store).CreateInvitationAsync(TenantId, "actor", input, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(normalizedEmail, store.LastInvitation?.Email);
        Assert.Equal(normalizedAccess, store.LastInvitation?.AccessLevel);
        Assert.True(store.LastInvitation?.IsTenantAdmin);
        Assert.Equal("actor", store.LastActor);
    }

    [Theory]
    [InlineData(null, "write")]
    [InlineData("bad-email", "write")]
    [InlineData("valid@example.com", "admin")]
    public async Task CreateInvitation_rejects_invalid_input_without_store_call(string? email, string? access)
    {
        var store = new FakeStore { IsAdmin = true };
        var result = await NewService(store).CreateInvitationAsync(TenantId, "actor", new(email, access, false), CancellationToken.None);
        Assert.False(result.Succeeded);
        Assert.Equal("invalid_invitation", result.Error);
        Assert.Equal(0, store.CreateInvitationCalls);
    }

    [Fact]
    public async Task Regular_invitation_requires_identity_details()
    {
        var store = new FakeStore { IsAdmin = true };
        var result = await NewService(store).CreateInvitationAsync(TenantId, "actor",
            new("valid@example.com", "write", false), CancellationToken.None);
        Assert.Equal("invalid_identity", result.Error);
        Assert.Equal(0, store.CreateInvitationCalls);
    }

    [Fact]
    public async Task CreateInvitation_denies_non_admin()
    {
        var store = new FakeStore();
        var result = await NewService(store).CreateInvitationAsync(TenantId, "actor", new("valid@example.com", "write", false, "Test", "User", "TemporaryPassword123!"), CancellationToken.None);
        Assert.Equal("forbidden", result.Error);
        Assert.Equal(0, store.CreateInvitationCalls);
    }

    [Fact]
    public async Task CreateInvitation_propagates_store_conflict()
    {
        var store = new FakeStore { IsAdmin = true, InvitationResult = OperationResult.Fail("duplicate_invitation") };
        var result = await NewService(store).CreateInvitationAsync(TenantId, "actor", new("valid@example.com", "write", false, "Test", "User", "TemporaryPassword123!"), CancellationToken.None);
        Assert.Equal("duplicate_invitation", result.Error);
    }

    [Fact]
    public async Task RevokeInvitation_requires_admin_and_delegates()
    {
        var store = new FakeStore { IsAdmin = true };
        var invitationId = Guid.NewGuid();
        Assert.True((await NewService(store).RevokeInvitationAsync(TenantId, invitationId, "actor", CancellationToken.None)).Succeeded);
        Assert.Equal(invitationId, store.LastInvitationId);
        Assert.Equal(1, store.RevokeCalls);

        store.IsAdmin = false;
        Assert.Equal("forbidden", (await NewService(store).RevokeInvitationAsync(TenantId, invitationId, "actor", CancellationToken.None)).Error);
        Assert.Equal(1, store.RevokeCalls);
    }

    [Fact]
    public async Task UpdateMembership_normalizes_access_level_and_delegates()
    {
        var store = new FakeStore { IsAdmin = true };
        var result = await NewService(store).UpdateMembershipAsync(TenantId, "target", "actor", new(" WRITE ", true), CancellationToken.None);
        Assert.True(result.Succeeded);
        Assert.Equal("write", store.LastMembership?.AccessLevel);
        Assert.True(store.LastMembership?.IsTenantAdmin);
        Assert.Equal("target", store.LastTarget);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("admin")]
    public async Task UpdateMembership_rejects_invalid_access_without_store_call(string? access)
    {
        var store = new FakeStore { IsAdmin = true };
        var result = await NewService(store).UpdateMembershipAsync(TenantId, "target", "actor", new(access, false), CancellationToken.None);
        Assert.Equal("invalid_access_level", result.Error);
        Assert.Equal(0, store.UpdateCalls);
    }

    [Fact]
    public async Task UpdateMembership_denies_non_admin()
    {
        var store = new FakeStore();
        var result = await NewService(store).UpdateMembershipAsync(TenantId, "target", "actor", new("write", false), CancellationToken.None);
        Assert.Equal("forbidden", result.Error);
        Assert.Equal(0, store.UpdateCalls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeactivateMembership_delegates_only_for_admin(bool isAdmin)
    {
        var store = new FakeStore { IsAdmin = isAdmin };
        var result = await NewService(store).DeactivateMembershipAsync(TenantId, "target", "actor", CancellationToken.None);
        Assert.Equal(isAdmin, result.Succeeded);
        Assert.Equal(isAdmin ? 1 : 0, store.DeactivateCalls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReactivateMembership_delegates_only_for_admin(bool isAdmin)
    {
        var store = new FakeStore { IsAdmin = isAdmin };
        var result = await NewService(store).ReactivateMembershipAsync(TenantId, "target", "actor", CancellationToken.None);
        Assert.Equal(isAdmin, result.Succeeded);
        Assert.Equal(isAdmin ? 1 : 0, store.ReactivateCalls);
    }

    private static TenantUserAdministrationService NewService(FakeStore store) => new(store, new TestUnitOfWork());

    private sealed class FakeStore : ITenantUserAdministrationStore
    {
        public bool IsAdmin { get; set; }
        public IReadOnlyList<TenantUserSummary> Users { get; set; } = [];
        public IReadOnlyList<TenantInvitationSummary> Invitations { get; set; } = [];
        public OperationResult InvitationResult { get; set; } = OperationResult.Ok();
        public int ListUsersCalls { get; private set; }
        public int ListInvitationsCalls { get; private set; }
        public int CreateInvitationCalls { get; private set; }
        public int RevokeCalls { get; private set; }
        public int UpdateCalls { get; private set; }
        public int DeactivateCalls { get; private set; }
        public int ReactivateCalls { get; private set; }
        public string? LastActor { get; private set; }
        public string? LastTarget { get; private set; }
        public Guid? LastInvitationId { get; private set; }
        public InvitationInput? LastInvitation { get; private set; }
        public MembershipInput? LastMembership { get; private set; }

        public Task<bool> IsTenantAdminAsync(Guid tenantId, string subject, CancellationToken ct) => Task.FromResult(IsAdmin);
        public Task<IReadOnlyList<TenantUserSummary>> ListUsersAsync(Guid tenantId, CancellationToken ct) { ListUsersCalls++; return Task.FromResult(Users); }
        public Task<IReadOnlyList<TenantInvitationSummary>> ListInvitationsAsync(Guid tenantId, CancellationToken ct) { ListInvitationsCalls++; return Task.FromResult(Invitations); }
        public Task<OperationResult> CreateInvitationAsync(Guid tenantId, string actor, InvitationInput input, CancellationToken ct) { CreateInvitationCalls++; LastActor = actor; LastInvitation = input; return Task.FromResult(InvitationResult); }
        public Task<OperationResult> RevokeInvitationAsync(Guid tenantId, Guid invitationId, string actor, CancellationToken ct) { RevokeCalls++; LastInvitationId = invitationId; LastActor = actor; return Task.FromResult(OperationResult.Ok()); }
        public Task<OperationResult> UpdateMembershipAsync(Guid tenantId, string identitySubject, string actor, MembershipInput input, CancellationToken ct) { UpdateCalls++; LastTarget = identitySubject; LastActor = actor; LastMembership = input; return Task.FromResult(OperationResult.Ok()); }
        public Task<OperationResult> DeactivateMembershipAsync(Guid tenantId, string identitySubject, string actor, CancellationToken ct) { DeactivateCalls++; LastTarget = identitySubject; LastActor = actor; return Task.FromResult(OperationResult.Ok()); }
        public Task<OperationResult> ReactivateMembershipAsync(Guid tenantId, string identitySubject, string actor, CancellationToken ct) { ReactivateCalls++; LastTarget = identitySubject; LastActor = actor; return Task.FromResult(OperationResult.Ok()); }
    }
}
