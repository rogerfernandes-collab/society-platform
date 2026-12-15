namespace Society.TenantManagement.Application.Provisioning;

public interface IProductAdminAccess
{
    Task<bool> IsAllowedAsync(string subject, CancellationToken ct);
}
