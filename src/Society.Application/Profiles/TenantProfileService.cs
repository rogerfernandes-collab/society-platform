using Society.Domain.Profiles;

namespace Society.Application.Profiles;

public sealed record TenantPermission(bool IsTenantAdmin);
public sealed record ProfileUpdate(string? DisplayName, string? EntityType, IReadOnlyList<ProfileAddress>? Addresses, IReadOnlyList<ProfileContact>? Contacts, IReadOnlyList<ProfileRegistration>? Registrations);
public enum ProfileResult { Success, Forbidden, Invalid, NotFound }

public interface ITenantAccessVerifier
{
    Task<TenantPermission?> VerifyAsync(Guid tenantId, string authorization, CancellationToken ct);
}

public interface ITenantProfileStore
{
    Task<TenantProfile?> GetAsync(Guid tenantId, CancellationToken ct);
    Task SaveAsync(TenantProfile profile, CancellationToken ct);
    Task ProvisionAsync(Guid tenantId, string name, string entityType, CancellationToken ct);
}

public sealed class TenantProfileService(ITenantAccessVerifier access, ITenantProfileStore store)
{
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
        await store.SaveAsync(new(tenantId, input.DisplayName!.Trim(), input.EntityType!.Trim().ToLowerInvariant(), addresses, contacts, registrations), ct);
        return ProfileResult.Success;
    }
}
