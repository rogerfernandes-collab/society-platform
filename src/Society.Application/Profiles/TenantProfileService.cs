using Society.Domain.Profiles;

namespace Society.Application.Profiles;

public sealed record TenantPermission(bool IsTenantAdmin, string? AccessLevel = null);
public sealed record ProfileUpdate(string? DisplayName, string? EntityType, IReadOnlyList<ProfileAddress>? Addresses, IReadOnlyList<ProfileContact>? Contacts, IReadOnlyList<ProfileRegistration>? Registrations, uint Version = 0);
public enum ProfileResult { Success, Forbidden, Invalid, NotFound, Conflict }

public interface ITenantAccessVerifier
{
    Task<TenantPermission?> VerifyAsync(Guid tenantId, string authorization, CancellationToken ct);
}

public interface ITenantProfileStore
{
    Task<TenantProfile?> GetAsync(Guid tenantId, CancellationToken ct);
    Task<bool> SaveAsync(TenantProfile profile, CancellationToken ct);
    Task ProvisionAsync(Guid messageId, Guid tenantId, string name, string entityType, CancellationToken ct);
}

public sealed class TenantProfileService(ITenantAccessVerifier access, ITenantProfileStore store, IUnitOfWork work)
{
    public Task<bool> ProvisionAsync(Guid messageId, Guid tenantId, string name, string entityType, CancellationToken ct) =>
        work.ExecuteAsync(async token => { await store.ProvisionAsync(messageId, tenantId, name, entityType, token); return true; }, result => result, ct);

    public async Task<(ProfileResult Result, TenantProfile? Profile)> GetAsync(Guid tenantId, string authorization, CancellationToken ct)
    {
        if (await access.VerifyAsync(tenantId, authorization, ct) is null) return (ProfileResult.Forbidden, null);
        var profile = await store.GetAsync(tenantId, ct);
        return (profile is null ? ProfileResult.NotFound : ProfileResult.Success, profile);
    }

    public async Task<ProfileResult> SaveAsync(Guid tenantId, string authorization, ProfileUpdate input, CancellationToken ct)
    {
        if (await access.VerifyAsync(tenantId, authorization, ct) is not { IsTenantAdmin: true }) return ProfileResult.Forbidden;
        var addresses = input.Addresses ?? [];
        var contacts = input.Contacts ?? [];
        var registrations = input.Registrations ?? [];
        if (!TenantProfilePolicy.IsValid(input.DisplayName, input.EntityType, addresses, contacts, registrations)) return ProfileResult.Invalid;
        if (input.Version == 0) return ProfileResult.Conflict;
        var profile = TenantProfile.Update(tenantId, input.DisplayName, input.EntityType, addresses, contacts, registrations, input.Version);
        var saved = await work.ExecuteAsync(token => store.SaveAsync(profile, token), result => result, ct);
        return saved ? ProfileResult.Success : ProfileResult.Conflict;
    }
}
