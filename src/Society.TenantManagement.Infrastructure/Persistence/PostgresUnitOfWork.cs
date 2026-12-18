using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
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
        if (current is not null) return new Lease(current.Connection, current.ContextTransaction, null);
        var connection = await dataSource.OpenConnectionAsync(ct);
        var context = new TransactionContext(connection);
        try
        {
            var transaction = await context.Database.BeginTransactionAsync(ct);
            return new Lease(connection, transaction, context);
        }
        catch
        {
            await context.DisposeAsync();
            await connection.DisposeAsync();
            throw;
        }
    }

    private sealed class TransactionContext(NpgsqlConnection connection) : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseNpgsql(connection);
    }

    public sealed class Lease(NpgsqlConnection connection, IDbContextTransaction transaction, DbContext? owner) : IAsyncDisposable
    {
        public NpgsqlConnection Connection => connection;
        public NpgsqlTransaction Transaction => (NpgsqlTransaction)transaction.GetDbTransaction();
        internal IDbContextTransaction ContextTransaction => transaction;
        public Task CommitAsync(CancellationToken ct) => owner is not null ? transaction.CommitAsync(ct) : Task.CompletedTask;
        public async ValueTask DisposeAsync()
        {
            if (owner is null) return;
            try
            {
                await transaction.DisposeAsync();
                await owner.DisposeAsync();
            }
            finally { await connection.DisposeAsync(); }
        }
    }
}