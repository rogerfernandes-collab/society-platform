using Society.TenantManagement.Application.Provisioning;

namespace Society.TenantManagement.Tests.Provisioning;

public sealed class TenantProvisioningServiceTests
{
    [Fact]
    public async Task No_work_does_not_call_accounting()
    {
        var store = new Store();
        var accounting = new Accounting();
        var result = await new TenantProvisioningService(store, accounting).ProcessAsync(Guid.NewGuid(), CancellationToken.None);
        Assert.Equal(ProvisioningAttempt.NoWork, result);
        Assert.Equal(0, accounting.Calls);
    }

    [Fact]
    public async Task Successful_provisioning_completes_the_claim()
    {
        var lease = new Lease();
        var accounting = new Accounting();
        var result = await new TenantProvisioningService(new Store { Lease = lease }, accounting).ProcessAsync(Guid.NewGuid(), CancellationToken.None);
        Assert.Equal(ProvisioningAttempt.Completed, result);
        Assert.Equal(lease.TenantId, accounting.LastTenant);
        Assert.True(lease.Completed);
        Assert.True(lease.Disposed);
        Assert.False(lease.Failed);
    }

    [Fact]
    public async Task Failed_provisioning_records_failure_and_releases_the_claim()
    {
        var lease = new Lease();
        var result = await new TenantProvisioningService(new Store { Lease = lease }, new Accounting { Fail = true }).ProcessAsync(Guid.NewGuid(), CancellationToken.None);
        Assert.Equal(ProvisioningAttempt.RetryScheduled, result);
        Assert.True(lease.Failed);
        Assert.True(lease.Disposed);
        Assert.False(lease.Completed);
    }

    [Fact]
    public async Task Cancellation_does_not_record_a_failure()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var lease = new Lease();
        var service = new TenantProvisioningService(new Store { Lease = lease }, new Accounting { Cancel = true });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ProcessAsync(Guid.NewGuid(), cancellation.Token));
        Assert.False(lease.Failed);
        Assert.True(lease.Disposed);
    }

    [Fact]
    public async Task Validation_failure_is_dead_lettered_immediately()
    {
        var lease = new Lease();
        var result = await new TenantProvisioningService(new Store { Lease = lease }, new Accounting { Permanent = true })
            .ProcessAsync(Guid.NewGuid(), default);
        Assert.Equal(ProvisioningAttempt.DeadLetter, result);
        Assert.True(lease.Failed);
    }

    private sealed class Store : IProvisioningStore
    {
        public Lease? Lease { get; init; }
        public Task<IProvisioningLease?> ClaimAsync(Guid messageId, CancellationToken ct) => Task.FromResult<IProvisioningLease?>(Lease);
        public Task<bool> IsDeadLetterAsync(Guid messageId, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> SetDisabledAsync(Guid tenantId, bool disabled, uint version, CancellationToken ct) => Task.FromResult(true);
        public Task<bool> RetryAsync(Guid tenantId, uint version, CancellationToken ct) => Task.FromResult(true);
    }
    private sealed class Lease : IProvisioningLease
    {
        public Guid TenantId { get; } = Guid.NewGuid();
        public string Name => "Example";
        public string EntityType => "trust";
        public int Attempts => 0;
        public bool Completed { get; private set; }
        public bool Failed { get; private set; }
        public bool Disposed { get; private set; }
        public Task CompleteAsync(CancellationToken ct) { Completed = true; return Task.CompletedTask; }
        public Task<bool> FailAsync(bool permanent, CancellationToken ct) { Failed = true; return Task.FromResult(permanent); }
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
    }
    private sealed class Accounting : IAccountingTenantProvisioner
    {
        public bool Fail { get; init; }
        public bool Permanent { get; init; }
        public bool Cancel { get; init; }
        public int Calls { get; private set; }
        public Guid LastTenant { get; private set; }
        public Task ProvisionAsync(Guid messageId, Guid tenantId, string name, string entityType, CancellationToken ct)
        {
            Calls++; LastTenant = tenantId;
            if (Cancel) throw new OperationCanceledException(ct);
            if (Permanent) throw new HttpRequestException("Invalid request", null, System.Net.HttpStatusCode.BadRequest);
            if (Fail) throw new HttpRequestException();
            return Task.CompletedTask;
        }
    }
}
