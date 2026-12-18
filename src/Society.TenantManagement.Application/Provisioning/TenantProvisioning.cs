namespace Society.TenantManagement.Application.Provisioning;

public interface IAccountingTenantProvisioner
{
    Task ProvisionAsync(Guid messageId, Guid tenantId, string name, string entityType, CancellationToken ct);
}

public interface IProvisioningStore
{
    Task<IProvisioningLease?> ClaimAsync(Guid messageId, CancellationToken ct);
    Task<bool> SetDisabledAsync(Guid tenantId, bool disabled, uint version, CancellationToken ct);
    Task<bool> RetryAsync(Guid tenantId, uint version, CancellationToken ct);
}

public interface IProvisioningLease : IAsyncDisposable
{
    Guid TenantId { get; }
    string Name { get; }
    string EntityType { get; }
    int Attempts { get; }
    Task CompleteAsync(CancellationToken ct);
    Task FailAsync(CancellationToken ct);
}

public enum ProvisioningAttempt { NoWork, Completed, Failed }

public sealed class TenantProvisioningService(IProvisioningStore store, IAccountingTenantProvisioner accounting)
{
    public async Task<ProvisioningAttempt> ProcessAsync(Guid messageId, CancellationToken ct)
    {
        await using var lease = await store.ClaimAsync(messageId, ct);
        if (lease is null) return ProvisioningAttempt.NoWork;
        try
        {
            await accounting.ProvisionAsync(messageId, lease.TenantId, lease.Name, lease.EntityType, ct);
            await lease.CompleteAsync(ct);
            return ProvisioningAttempt.Completed;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            await lease.FailAsync(ct);
            return ProvisioningAttempt.Failed;
        }
    }

}

public sealed class TenantLifecycleService(IProvisioningStore store, IUnitOfWork work)
{
    public Task<bool> SetDisabledAsync(Guid tenantId, bool disabled, uint version, CancellationToken ct) =>
        work.ExecuteAsync(token => store.SetDisabledAsync(tenantId, disabled, version, token), result => result, ct);

    public Task<bool> RetryAsync(Guid tenantId, uint version, CancellationToken ct) => work.ExecuteAsync(token => store.RetryAsync(tenantId, version, token), result => result, ct);
}
