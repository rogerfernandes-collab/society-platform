using Society.TenantManagement.Application.Provisioning;
using Society.TenantManagement.Domain.Users;

namespace Society.TenantManagement.Application.Directory;

public sealed record CreateTenantRequest(string? Name, string? EntityType, string? InitialAdminEmail);
public sealed record TenantSummary(Guid TenantId, string Name, string EntityType, string Status, string ProvisioningState, uint Version = 0);
public sealed record TenantMembershipSummary(Guid TenantId, string Name, string EntityType, string Status, string AccessLevel, bool IsTenantAdmin);
public sealed record TenantAccess(string AccessLevel, bool IsTenantAdmin);

public interface ITenantDirectoryStore
{
    Task<IReadOnlyList<TenantSummary>> ListAsync(CancellationToken ct);
    Task<TenantSummary> CreateAsync(string name, string entityType, string email, string actor, CancellationToken ct);
    Task<IReadOnlyList<TenantMembershipSummary>> ListMembershipsAsync(string subject, CancellationToken ct);
    Task<IReadOnlyList<Guid>> AcceptInvitationsAsync(string subject, string? verifiedEmail, CancellationToken ct);
    Task<TenantAccess?> GetAccessAsync(Guid tenantId, string subject, CancellationToken ct);
}

public sealed class TenantDirectoryService(ITenantDirectoryStore store, IProductAdminAccess productAdmin, IUnitOfWork work)
{
    public Task<bool> IsProductAdminAsync(string subject, CancellationToken ct) => productAdmin.IsAllowedAsync(subject, ct);

    public async Task<IReadOnlyList<TenantSummary>> ListAsync(string subject, CancellationToken ct)
    {
        if (!await productAdmin.IsAllowedAsync(subject, ct)) throw new UnauthorizedAccessException();
        return await store.ListAsync(ct);
    }

    public async Task<TenantSummary> CreateAsync(CreateTenantRequest request, string subject, CancellationToken ct)
    {
        if (!await productAdmin.IsAllowedAsync(subject, ct)) throw new UnauthorizedAccessException();
        var name = request.Name?.Trim();
        var type = request.EntityType?.Trim().ToLowerInvariant();
        var email = TenantUserPolicies.NormalizeEmail(request.InitialAdminEmail);
        if (string.IsNullOrWhiteSpace(name) || name.Length > 160 || type is not ("trust" or "society") || email is null)
            throw new ArgumentException("Provide a tenant name, Trust/Society type, and valid initial administrator email.");
        return await work.ExecuteAsync(token => store.CreateAsync(name, type, email, subject, token), _ => true, ct);
    }

    public Task<IReadOnlyList<TenantMembershipSummary>> ListMembershipsAsync(string subject, CancellationToken ct) =>
        store.ListMembershipsAsync(subject, ct);

    public Task<IReadOnlyList<Guid>> AcceptInvitationsAsync(string subject, string? verifiedEmail, CancellationToken ct) =>
        work.ExecuteAsync(token => store.AcceptInvitationsAsync(subject, verifiedEmail, token), _ => true, ct);

    public Task<TenantAccess?> GetAccessAsync(Guid tenantId, string subject, CancellationToken ct) =>
        store.GetAccessAsync(tenantId, subject, ct);
}
