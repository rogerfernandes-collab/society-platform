using Society.TenantManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Society.TenantManagement.Infrastructure.Directory;
using Npgsql;
using Society.TenantManagement.Domain.Tenants;
using Society.TenantManagement.Application.Provisioning;

namespace Society.TenantManagement.Infrastructure.Provisioning;

internal sealed class PostgresProvisioningStore(NpgsqlDataSource dataSource, PostgresUnitOfWork? unitOfWork = null) : IProvisioningStore
{
    private readonly PostgresUnitOfWork work = unitOfWork ?? new(dataSource);

    public async Task<bool> IsDeadLetterAsync(Guid messageId, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT EXISTS(SELECT 1 FROM provisioning_outbox o JOIN tenants t USING(tenant_id)
              WHERE o.message_id=@id AND o.dispatched_at IS NULL AND t.accounting_provisioning_state=3)
            """);
        command.Parameters.AddWithValue("id", messageId);
        return (bool)(await command.ExecuteScalarAsync(ct) ?? false);
    }

    public async Task<IProvisioningLease?> ClaimAsync(Guid messageId, CancellationToken ct)
    {
        var execution = await MessageExecutionLock.TryAcquireAsync(dataSource, messageId, 201, ct)
            ?? throw new InvalidOperationException("Could not acquire message lock.");
        try
        {
            await using var command = dataSource.CreateCommand("""
                SELECT o.message_id, o.tenant_id, o.attempts, t.name, et.code
                FROM provisioning_outbox o JOIN tenants t USING (tenant_id)
                JOIN tenant_statuses ts USING (tenant_status_id)
                JOIN tenant_entity_types et USING (entity_type_id)
                WHERE o.message_id=@message AND o.dispatched_at IS NULL AND o.next_attempt_at <= now()
                  AND t.accounting_provisioning_state = 1 AND ts.code <> 'disabled'
                  AND NOT EXISTS(SELECT 1 FROM processed_messages WHERE message_id=o.message_id)
                """);
            command.Parameters.AddWithValue("message", messageId);
            await using var reader = await command.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                return new Lease(work, execution, reader.GetGuid(0), reader.GetGuid(1), reader.GetInt32(2), reader.GetString(3), reader.GetString(4));
            }
            await reader.DisposeAsync();
            await execution.DisposeAsync();
            return null;
        }
        catch
        {
            await execution.DisposeAsync();
            throw;
        }
    }

    public async Task<bool> SetDisabledAsync(Guid tenantId, bool disabled, uint version, CancellationToken ct)
    {
        await using var lease = await work.OpenAsync(ct);
        var connection = lease.Connection;
        var transaction = lease.Transaction;
        await using var db = new TenantDbContext(connection);
        await db.Database.UseTransactionAsync(transaction, ct);
        var row = await db.Tenants.SingleOrDefaultAsync(t => t.TenantId == tenantId, ct);
        if (row is null || row.Version != version) return false;
        var tenant = Tenant.Restore(row.TenantId, (TenantStatus)row.TenantStatusId, (TenantProvisioningStatus)row.AccountingProvisioningState, row.Version);
        try { tenant.SetDisabled(disabled); }
        catch (TenantTransitionException) { return false; }
        db.Entry(row).Property(t => t.Version).OriginalValue = version;
        row.TenantStatusId = (short)tenant.Status;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return false; }
        if (!disabled)
        {
            await using var reset = new NpgsqlCommand("""
                UPDATE provisioning_outbox SET published_at=NULL WHERE tenant_id=@tenant AND dispatched_at IS NULL;
                UPDATE identity_provisioning_outbox SET published_at=NULL WHERE tenant_id=@tenant AND completed_at IS NULL AND failed_at IS NULL
                """, connection, transaction);
            reset.Parameters.AddWithValue("tenant", tenantId);
            await reset.ExecuteNonQueryAsync(ct);
        }
        await lease.CommitAsync(ct);
        return true;
    }

    public async Task<bool> RetryAsync(Guid tenantId, uint version, CancellationToken ct)
    {
        await using var lease = await work.OpenAsync(ct);
        var connection = lease.Connection;
        var transaction = lease.Transaction;
        await using var db = new TenantDbContext(connection);
        await db.Database.UseTransactionAsync(transaction, ct);
        var row = await db.Tenants.SingleOrDefaultAsync(t => t.TenantId == tenantId, ct);
        if (row is null || row.Version != version) return false;
        var tenant = Tenant.Restore(row.TenantId, (TenantStatus)row.TenantStatusId, (TenantProvisioningStatus)row.AccountingProvisioningState, row.Version);
        try { tenant.RetryProvisioning(); }
        catch (TenantTransitionException) { return false; }
        db.Entry(row).Property(t => t.Version).OriginalValue = version;
        row.AccountingProvisioningState = (short)tenant.Provisioning;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return false; }
        await using var reset = new NpgsqlCommand("""
            UPDATE provisioning_outbox SET attempts=0, next_attempt_at=now(), last_error=NULL, published_at=NULL
            WHERE tenant_id=@tenant AND dispatched_at IS NULL
            """, connection, transaction);
        reset.Parameters.AddWithValue("tenant", tenantId);
        if (await reset.ExecuteNonQueryAsync(ct) == 0) return false;
        await lease.CommitAsync(ct);
        return true;
    }

    private sealed class Lease(PostgresUnitOfWork work, MessageExecutionLock execution, Guid messageId, Guid tenantId, int attempts, string name, string entityType) : IProvisioningLease
    {
        public Guid TenantId => tenantId;
        public string Name => name;
        public string EntityType => entityType;
        public int Attempts => attempts;

        public async Task CompleteAsync(CancellationToken ct)
        {
            await using var database = await work.OpenAsync(ct);
            if (!await ProcessedMessageInbox.TryClaimAsync(database.Connection, database.Transaction, messageId, "tenant-provisioning", ct)) return;
            await using var command = new NpgsqlCommand("""
                UPDATE provisioning_outbox SET dispatched_at=now(), last_error=NULL WHERE message_id=@message;
                UPDATE tenants SET accounting_provisioning_state=2,
                  tenant_status_id=CASE WHEN tenant_status_id=3 THEN 3 ELSE 2 END
                WHERE tenant_id=@tenant;
                """, database.Connection, database.Transaction);
            command.Parameters.AddWithValue("message", messageId);
            command.Parameters.AddWithValue("tenant", tenantId);
            await command.ExecuteNonQueryAsync(ct);
            await database.CommitAsync(ct);
        }

        public async Task<bool> FailAsync(bool permanent, CancellationToken ct)
        {
            var dead = permanent || MessageRetryPolicy.Exhausted(attempts + 1);
            await using var database = await work.OpenAsync(ct);
            await using var command = new NpgsqlCommand("""
                UPDATE provisioning_outbox SET attempts=attempts+1, last_error=@error, published_at=NULL,
                  next_attempt_at=now() + @delay WHERE message_id=@message;
                UPDATE tenants SET accounting_provisioning_state=3
                  WHERE tenant_id=@tenant AND @dead;
                """, database.Connection, database.Transaction);
            command.Parameters.AddWithValue("message", messageId);
            command.Parameters.AddWithValue("tenant", tenantId);
            command.Parameters.AddWithValue("dead", dead);
            command.Parameters.AddWithValue("error", dead ? "Provisioning requires administrator review" : "Transient provisioning failure");
            command.Parameters.AddWithValue("delay", MessageRetryPolicy.DelayAfter(attempts + 1));
            await command.ExecuteNonQueryAsync(ct);
            await database.CommitAsync(ct);
            return dead;
        }

        public async ValueTask DisposeAsync()
        {
            await execution.DisposeAsync();
        }
    }
}
