namespace Society.TenantManagement.Application.Provisioning;

public interface IAccountingTenantProvisioner
{
    Task ProvisionAsync(Guid messageId, Guid tenantId, string name, string entityType, CancellationToken ct);
}

public interface IProvisioningStore
{
    Task<IProvisioningLease?> ClaimAsync(Guid messageId, CancellationToken ct);
    Task<bool> IsDeadLetterAsync(Guid messageId, CancellationToken ct);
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
    Task<bool> FailAsync(bool permanent, CancellationToken ct);
}

public enum ProvisioningAttempt { NoWork, Completed, RetryScheduled, DeadLetter }

public static class ProvisioningFailure
{
    public static bool IsPermanent(Exception error) => error switch
    {
        HttpRequestException { StatusCode: { } status } => (int)status is >= 400 and < 500
            && status is not (System.Net.HttpStatusCode.RequestTimeout or System.Net.HttpStatusCode.TooManyRequests),
        ArgumentException or System.Text.Json.JsonException or InvalidOperationException => true,
        _ => false
    };
}

public sealed class TenantProvisioningService(IProvisioningStore store, IAccountingTenantProvisioner accounting)
{
    public async Task<ProvisioningAttempt> ProcessAsync(Guid messageId, CancellationToken ct)
    {
        await using var lease = await store.ClaimAsync(messageId, ct);
        if (lease is null)
            return await store.IsDeadLetterAsync(messageId, ct) ? ProvisioningAttempt.DeadLetter : ProvisioningAttempt.NoWork;
        try
        {
            await accounting.ProvisionAsync(messageId, lease.TenantId, lease.Name, lease.EntityType, ct);
            await lease.CompleteAsync(ct);
            return ProvisioningAttempt.Completed;
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            var dead = await lease.FailAsync(ProvisioningFailure.IsPermanent(error), ct);
            return dead ? ProvisioningAttempt.DeadLetter : ProvisioningAttempt.RetryScheduled;
        }
    }

}

public sealed class TenantLifecycleService(IProvisioningStore store, IUnitOfWork work)
{
    public Task<bool> SetDisabledAsync(Guid tenantId, bool disabled, uint version, CancellationToken ct) =>
        work.ExecuteAsync(token => store.SetDisabledAsync(tenantId, disabled, version, token), result => result, ct);

    public Task<bool> RetryAsync(Guid tenantId, uint version, CancellationToken ct) => work.ExecuteAsync(token => store.RetryAsync(tenantId, version, token), result => result, ct);
}
