namespace Society.Domain.Profiles;

public sealed record ProfileAddress(string AddressKind, string AddressLine1, string? AddressLine2, string City, string State, string PostalCode, string? Country);
public sealed record ProfileContact(string ContactKind, string Name, string? Email, string? Phone);
public sealed record ProfileRegistration(string RegistrationType, string RegistrationNumber, string RegisteringAuthority, DateOnly RegistrationDate, string? RegistrationTypeName = null);
public sealed class ProfileValidationException(string message) : Exception(message);

public sealed class TenantProfile
{
    public Guid TenantId { get; private set; }
    public string DisplayName { get; private set; } = "";
    public string EntityType { get; private set; } = "";
    public IReadOnlyList<ProfileAddress> Addresses { get; private set; } = [];
    public IReadOnlyList<ProfileContact> Contacts { get; private set; } = [];
    public IReadOnlyList<ProfileRegistration> Registrations { get; private set; } = [];
    public uint Version { get; private set; }

    private TenantProfile() { }

    // Rehydrate persisted profiles, including the initially incomplete provisioned profile.
    public static TenantProfile Restore(Guid tenantId, string name, string type, IReadOnlyList<ProfileAddress> addresses,
        IReadOnlyList<ProfileContact> contacts, IReadOnlyList<ProfileRegistration> registrations, uint version)
    {
        if (tenantId == Guid.Empty || !TenantProfilePolicy.IsValidIdentity(name, type))
            throw new ProfileValidationException("Invalid profile identity.");
        return new TenantProfile { TenantId = tenantId, DisplayName = name.Trim(), EntityType = type.Trim().ToLowerInvariant(),
            Addresses = Array.AsReadOnly(addresses.ToArray()), Contacts = Array.AsReadOnly(contacts.ToArray()),
            Registrations = Array.AsReadOnly(registrations.ToArray()), Version = version };
    }

    public static TenantProfile Update(Guid tenantId, string? name, string? type, IReadOnlyList<ProfileAddress> addresses,
        IReadOnlyList<ProfileContact> contacts, IReadOnlyList<ProfileRegistration> registrations, uint version)
    {
        if (version == 0 || !TenantProfilePolicy.IsValid(name, type, addresses, contacts, registrations))
            throw new ProfileValidationException("Invalid profile details or version.");
        return Restore(tenantId, name!, type!, addresses, contacts, registrations, version);
    }
}

public static class TenantProfilePolicy
{
    public static bool IsValidIdentity(string? name, string? type) =>
        !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 160 && type?.Trim().ToLowerInvariant() is "trust" or "society";

    public static bool IsValid(string? name, string? type, IReadOnlyList<ProfileAddress> addresses, IReadOnlyList<ProfileContact> contacts, IReadOnlyList<ProfileRegistration> registrations) =>
        IsValidIdentity(name, type) && registrations.Count > 0 &&
        addresses.All(a => a is not null && !string.IsNullOrWhiteSpace(a.AddressKind) && a.AddressKind.Length <= 30 && !string.IsNullOrWhiteSpace(a.AddressLine1) && a.AddressLine1.Length <= 200 &&
            (a.AddressLine2?.Length ?? 0) <= 200 && !string.IsNullOrWhiteSpace(a.City) && a.City.Length <= 100 && !string.IsNullOrWhiteSpace(a.State) && a.State.Length <= 100 &&
            !string.IsNullOrWhiteSpace(a.PostalCode) && a.PostalCode.Length <= 20 && (a.Country?.Length ?? 0) <= 100) &&
        contacts.All(c => c is not null && !string.IsNullOrWhiteSpace(c.ContactKind) && c.ContactKind.Length <= 30 && !string.IsNullOrWhiteSpace(c.Name) && c.Name.Length <= 160 &&
            (c.Email?.Length ?? 0) <= 254 && (c.Phone?.Length ?? 0) <= 30) &&
        registrations.All(r => r is not null && r.RegistrationType is "maharashtra-society" or "maharashtra-public-trust" or "maharashtra-private-trust" &&
            !string.IsNullOrWhiteSpace(r.RegistrationNumber) && r.RegistrationNumber.Length <= 100 &&
            !string.IsNullOrWhiteSpace(r.RegisteringAuthority) && r.RegisteringAuthority.Length <= 160 && r.RegistrationDate != DateOnly.MinValue);
}
