namespace Society.TenantManagement.Tests;

internal sealed class TestUnitOfWork : Society.TenantManagement.Application.IUnitOfWork
{
    public static TestUnitOfWork Instance { get; } = new();
    public Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, Func<T, bool> shouldCommit, CancellationToken ct) => operation(ct);
}

