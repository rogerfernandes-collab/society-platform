using Npgsql;
using Society.TenantManagement.Application.Provisioning;

namespace Society.TenantManagement.Infrastructure.Provisioning;

internal sealed class PostgresProvisioningStore(NpgsqlDataSource dataSource) : IProvisioningStore
{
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
                return new Lease(connection, transaction, reader.GetGuid(0), reader.GetGuid(1), reader.GetInt32(2), reader.GetString(3), reader.GetString(4));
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

    public async Task<bool> SetDisabledAsync(Guid tenantId, bool disabled, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var command = new NpgsqlCommand("""
            UPDATE tenants SET tenant_status_id = CASE
              WHEN @disabled THEN (SELECT tenant_status_id FROM tenant_statuses WHERE code='disabled')
              WHEN accounting_provisioning_state = 2 THEN (SELECT tenant_status_id FROM tenant_statuses WHERE code='active')
              ELSE (SELECT tenant_status_id FROM tenant_statuses WHERE code='pending') END
            WHERE tenant_id=@tenant AND tenant_status_id IN (
              SELECT tenant_status_id FROM tenant_statuses
              WHERE (@disabled AND code IN ('active','pending')) OR (NOT @disabled AND code='disabled'))
            """, connection, transaction);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("disabled", disabled);
        var changed = await command.ExecuteNonQueryAsync(ct);
        if (changed != 0 && !disabled)
        {
            await using var reset = new NpgsqlCommand("""
                UPDATE provisioning_outbox SET published_at=NULL
                WHERE tenant_id=@tenant AND dispatched_at IS NULL
                """, connection, transaction);
            reset.Parameters.AddWithValue("tenant", tenantId);
            await reset.ExecuteNonQueryAsync(ct);
            await using var identityReset = new NpgsqlCommand("""
                UPDATE identity_provisioning_outbox SET published_at=NULL
                WHERE tenant_id=@tenant AND completed_at IS NULL AND failed_at IS NULL
                """, connection, transaction);
            identityReset.Parameters.AddWithValue("tenant", tenantId);
            await identityReset.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return changed != 0;
    }
    public async Task<bool> RetryAsync(Guid tenantId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var command = new NpgsqlCommand("""
            WITH reset AS (
              UPDATE tenants SET accounting_provisioning_state=1
              WHERE tenant_id=@tenant AND accounting_provisioning_state=3
                AND tenant_status_id <> (SELECT tenant_status_id FROM tenant_statuses WHERE code='disabled')
              RETURNING tenant_id
            )
            UPDATE provisioning_outbox SET attempts=0, next_attempt_at=now(), last_error=NULL, published_at=NULL
            WHERE tenant_id IN (SELECT tenant_id FROM reset) AND dispatched_at IS NULL
            """, connection, transaction);
        command.Parameters.AddWithValue("tenant", tenantId);
        var changed = await command.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
        return changed != 0;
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
