namespace Society.TenantManagement.Application.Users;

public sealed record TenantUserSummary(string IdentitySubject, string? Email, string AccessLevel, bool IsTenantAdmin, string Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? DisabledAt);
public sealed record TenantInvitationSummary(Guid InvitationId, string Email, string AccessLevel, bool IsTenantAdmin, string Status, DateTimeOffset CreatedAt, DateTimeOffset? AcceptedAt, string? IdentityProvisioningStatus = null);
public sealed record InvitationInput(string? Email, string? AccessLevel, bool IsTenantAdmin, string? FirstName = null, string? LastName = null, string? InitialPassword = null);
public sealed record MembershipInput(string? AccessLevel, bool IsTenantAdmin);
public sealed record OperationResult(bool Succeeded, string? Error = null, object? Value = null)
{
    public static OperationResult Ok(object? value = null) => new(true, Value: value);
    public static OperationResult Fail(string error) => new(false, error);
}

public interface ITenantUserAdministrationStore
{
    Task<bool> IsTenantAdminAsync(Guid tenantId, string subject, CancellationToken ct);
    Task<IReadOnlyList<TenantUserSummary>> ListUsersAsync(Guid tenantId, CancellationToken ct);
    Task<IReadOnlyList<TenantInvitationSummary>> ListInvitationsAsync(Guid tenantId, CancellationToken ct);
    Task<OperationResult> CreateInvitationAsync(Guid tenantId, string actor, InvitationInput input, CancellationToken ct);
    Task<OperationResult> RevokeInvitationAsync(Guid tenantId, Guid invitationId, string actor, CancellationToken ct);
    Task<OperationResult> UpdateMembershipAsync(Guid tenantId, string identitySubject, string actor, MembershipInput input, CancellationToken ct);
    Task<OperationResult> DeactivateMembershipAsync(Guid tenantId, string identitySubject, string actor, CancellationToken ct);
    Task<OperationResult> ReactivateMembershipAsync(Guid tenantId, string identitySubject, string actor, CancellationToken ct);
}

public sealed class TenantUserAdministrationService(ITenantUserAdministrationStore store, IUnitOfWork work)
{
    public async Task<IReadOnlyList<TenantUserSummary>> ListUsersAsync(Guid tenantId, string actor, CancellationToken ct) =>
        await store.IsTenantAdminAsync(tenantId, actor, ct)
            ? await store.ListUsersAsync(tenantId, ct)
            : throw new TenantUserAccessDeniedException();

    public async Task<IReadOnlyList<TenantInvitationSummary>> ListInvitationsAsync(Guid tenantId, string actor, CancellationToken ct) =>
        await store.IsTenantAdminAsync(tenantId, actor, ct)
            ? await store.ListInvitationsAsync(tenantId, ct)
            : throw new TenantUserAccessDeniedException();

    public async Task<OperationResult> CreateInvitationAsync(Guid tenantId, string actor, InvitationInput input, CancellationToken ct)
    {
        var email = Society.TenantManagement.Domain.Users.TenantUserPolicies.NormalizeEmail(input.Email);
        var access = Society.TenantManagement.Domain.Users.TenantUserPolicies.NormalizeAccessLevel(input.AccessLevel);
        if (email is null || access is null) return OperationResult.Fail("invalid_invitation");
        if (!input.IsTenantAdmin && (string.IsNullOrWhiteSpace(input.FirstName) || input.FirstName.Trim().Length > 100 ||
            string.IsNullOrWhiteSpace(input.LastName) || input.LastName.Trim().Length > 100 ||
            input.InitialPassword is null || input.InitialPassword.Length is < 16 or > 128)) return OperationResult.Fail("invalid_identity");
        if (!await store.IsTenantAdminAsync(tenantId, actor, ct)) return OperationResult.Fail("forbidden");
        return await work.ExecuteAsync(token => store.CreateInvitationAsync(tenantId, actor, input with { Email = email, AccessLevel = access }, token), result => result.Succeeded, ct);
    }

    public async Task<OperationResult> RevokeInvitationAsync(Guid tenantId, Guid invitationId, string actor, CancellationToken ct) =>
        await store.IsTenantAdminAsync(tenantId, actor, ct) ? await work.ExecuteAsync(token => store.RevokeInvitationAsync(tenantId, invitationId, actor, token), result => result.Succeeded, ct) : OperationResult.Fail("forbidden");

    public async Task<OperationResult> UpdateMembershipAsync(Guid tenantId, string target, string actor, MembershipInput input, CancellationToken ct)
    {
        var access = Society.TenantManagement.Domain.Users.TenantUserPolicies.NormalizeAccessLevel(input.AccessLevel);
        if (access is null) return OperationResult.Fail("invalid_access_level");
        if (!await store.IsTenantAdminAsync(tenantId, actor, ct)) return OperationResult.Fail("forbidden");
        return await work.ExecuteAsync(token => store.UpdateMembershipAsync(tenantId, target, actor, input with { AccessLevel = access }, token), result => result.Succeeded, ct);
    }

    public async Task<OperationResult> DeactivateMembershipAsync(Guid tenantId, string target, string actor, CancellationToken ct) =>
        await store.IsTenantAdminAsync(tenantId, actor, ct) ? await work.ExecuteAsync(token => store.DeactivateMembershipAsync(tenantId, target, actor, token), result => result.Succeeded, ct) : OperationResult.Fail("forbidden");

    public async Task<OperationResult> ReactivateMembershipAsync(Guid tenantId, string target, string actor, CancellationToken ct) =>
        await store.IsTenantAdminAsync(tenantId, actor, ct) ? await work.ExecuteAsync(token => store.ReactivateMembershipAsync(tenantId, target, actor, token), result => result.Succeeded, ct) : OperationResult.Fail("forbidden");
}

public sealed class TenantUserAccessDeniedException : Exception { }
