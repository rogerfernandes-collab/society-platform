namespace Society.TenantManagement.Domain.Users;

public static class TenantUserPolicies
{
    public static string? NormalizeEmail(string? email)
    {
        var value = email?.Trim().ToLowerInvariant();
        return value is { Length: > 0 and <= 254 } && value.Contains('@') ? value : null;
    }

    public static string? NormalizeAccessLevel(string? accessLevel)
    {
        var value = accessLevel?.Trim().ToLowerInvariant();
        return value is "read-only" or "write" ? value : null;
    }

    public static bool CanRemoveTenantAdmin(bool targetIsAdmin, int activeAdminCount) =>
        !targetIsAdmin || activeAdminCount > 1;
}
