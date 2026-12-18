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

    public async Task<IProvisioningLease?> ClaimAsync(Guid messageId, CancellationToken ct)
    {
        var connection = await dataSource.OpenConnectionAsync(ct);
        NpgsqlTransaction? transaction = null;
        try
        {
            transaction = await connection.BeginTransactionAsync(ct);
            await using var command = new NpgsqlCommand("""
                SELECT o.message_id, o.tenant_id, o.attempts, t.name, et.code
                FROM provisioning_outbox o JOIN tenants t USING (tenant_id)
                JOIN tenant_statuses ts USING (tenant_status_id)
                JOIN tenant_entity_types et USING (entity_type_id)
                WHERE o.message_id=@message AND o.dispatched_at IS NULL AND o.next_attempt_at <= now()
                  AND t.accounting_provisioning_state = 1 AND ts.code <> 'disabled'
                FOR UPDATE OF o, t
                """, connection, transaction);
            command.Parameters.AddWithValue("message", messageId);
            await using var reader = await command.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                var lease = new Lease(connection, transaction, reader.GetGuid(0), reader.GetGuid(1), reader.GetInt32(2), reader.GetString(3), reader.GetString(4));
                await reader.DisposeAsync();
                if (await ProcessedMessageInbox.TryClaimAsync(connection, transaction, messageId, "tenant-provisioning", ct)) return lease;
            }
            await reader.DisposeAsync();
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
            return null;
        }
        catch
        {
            if (transaction is not null) await transaction.DisposeAsync();
            await connection.DisposeAsync();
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

    private sealed class Lease(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid messageId, Guid tenantId, int attempts, string name, string entityType) : IProvisioningLease
    {
        public Guid TenantId => tenantId;
        public string Name => name;
        public string EntityType => entityType;
        public int Attempts => attempts;

        public async Task CompleteAsync(CancellationToken ct)
        {
            await using var command = new NpgsqlCommand("""
                UPDATE provisioning_outbox SET dispatched_at=now(), last_error=NULL WHERE message_id=@message;
                UPDATE tenants SET accounting_provisioning_state=2, tenant_status_id=2
                WHERE tenant_id=@tenant AND tenant_status_id <> 3;
                """, connection, transaction);
            command.Parameters.AddWithValue("message", messageId);
            command.Parameters.AddWithValue("tenant", tenantId);
            await command.ExecuteNonQueryAsync(ct);
            await transaction.CommitAsync(ct);
        }

        public async Task FailAsync(CancellationToken ct)
        {
            await ProcessedMessageInbox.ReleaseAsync(connection, transaction, messageId, ct);
            await using var command = new NpgsqlCommand("""
                UPDATE provisioning_outbox SET attempts=attempts+1, last_error='Accounting provisioning failed', published_at=NULL,
                  next_attempt_at=now() + interval '30 seconds' WHERE message_id=@message;
                UPDATE tenants SET accounting_provisioning_state=3
                  WHERE tenant_id=@tenant AND @attempts >= 5;
                """, connection, transaction);
            command.Parameters.AddWithValue("message", messageId);
            command.Parameters.AddWithValue("tenant", tenantId);
            command.Parameters.AddWithValue("attempts", attempts + 1);
            await command.ExecuteNonQueryAsync(ct);
            await transaction.CommitAsync(ct);
        }

        public async ValueTask DisposeAsync()
        {
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
