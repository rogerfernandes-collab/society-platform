namespace Society.TenantManagement.Application;

// Executes a local write atomically. External service calls must remain outside this boundary.
public interface IUnitOfWork
{
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, Func<T, bool> shouldCommit, CancellationToken ct);
}

