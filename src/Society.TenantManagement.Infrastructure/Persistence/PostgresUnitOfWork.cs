using Npgsql;
using Society.TenantManagement.Application;

namespace Society.TenantManagement.Infrastructure.Persistence;

// Scoped to one request/use case. Operations on one instance must be sequential.
public sealed class PostgresUnitOfWork(NpgsqlDataSource dataSource) : IUnitOfWork
{
    private Lease? current;
    private bool rollbackOnly;

    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, Func<T, bool> shouldCommit, CancellationToken ct)
    {
        if (current is not null)
        {
            try
            {
                var nested = await operation(ct);
                if (!shouldCommit(nested)) rollbackOnly = true;
                return nested;
            }
            catch { rollbackOnly = true; throw; }
        }
        await using var lease = await OpenAsync(ct);
        current = lease;
        try
        {
            var result = await operation(ct);
            if (shouldCommit(result))
            {
                if (rollbackOnly) throw new InvalidOperationException("A nested unit of work failed.");
                await lease.CommitAsync(ct);
            }
            return result;
        }
        finally { current = null; rollbackOnly = false; }
    }

    public async Task<Lease> OpenAsync(CancellationToken ct)
    {
        if (current is not null) return new Lease(current.Connection, current.Transaction, false);
        var connection = await dataSource.OpenConnectionAsync(ct);
        try { return new Lease(connection, await connection.BeginTransactionAsync(ct), true); }
        catch { await connection.DisposeAsync(); throw; }
    }

    public sealed class Lease(NpgsqlConnection connection, NpgsqlTransaction transaction, bool owns) : IAsyncDisposable
    {
        public NpgsqlConnection Connection => connection;
        public NpgsqlTransaction Transaction => transaction;
        public Task CommitAsync(CancellationToken ct) => owns ? transaction.CommitAsync(ct) : Task.CompletedTask;
        public async ValueTask DisposeAsync()
        {
            if (!owns) return;
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}

