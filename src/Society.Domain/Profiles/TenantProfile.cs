namespace Society.Domain.Profiles;

public sealed record ProfileAddress(string AddressKind, string AddressLine1, string? AddressLine2, string City, string State, string PostalCode, string? Country);
public sealed record ProfileContact(string ContactKind, string Name, string? Email, string? Phone);
public sealed record ProfileRegistration(string RegistrationType, string RegistrationNumber, string RegisteringAuthority, DateOnly RegistrationDate, string? RegistrationTypeName = null);
public sealed record TenantProfile(Guid TenantId, string DisplayName, string EntityType, IReadOnlyList<ProfileAddress> Addresses, IReadOnlyList<ProfileContact> Contacts, IReadOnlyList<ProfileRegistration> Registrations, uint Version = 0);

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
