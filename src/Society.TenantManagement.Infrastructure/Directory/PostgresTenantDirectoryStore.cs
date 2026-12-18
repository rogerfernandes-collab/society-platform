using Society.TenantManagement.Infrastructure.Persistence;
using Npgsql;
using Society.TenantManagement.Application.Directory;
using Society.Observability;

namespace Society.TenantManagement.Infrastructure.Directory;

internal sealed class PostgresTenantDirectoryStore(NpgsqlDataSource dataSource, PostgresUnitOfWork? unitOfWork = null) : ITenantDirectoryStore
{
    private readonly PostgresUnitOfWork work = unitOfWork ?? new(dataSource);

    public async Task<IReadOnlyList<TenantSummary>> ListAsync(CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT t.tenant_id,t.name,et.code,ts.code,ps.code,t.xmin FROM tenants t
            JOIN tenant_entity_types et USING(entity_type_id) JOIN tenant_statuses ts USING(tenant_status_id)
            JOIN tenant_provisioning_states ps ON ps.provisioning_state_id=t.accounting_provisioning_state
            ORDER BY t.created_at DESC
            """);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<TenantSummary>();
        while (await reader.ReadAsync(ct)) rows.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetFieldValue<uint>(5)));
        return rows;
    }

    public async Task<TenantSummary> CreateAsync(string name, string entityType, string email, string actor, CancellationToken ct)
    {
        var tenant = Guid.NewGuid();
        await using var lease = await work.OpenAsync(ct);
        var connection = lease.Connection;
        var transaction = lease.Transaction;
        await using (var command = new NpgsqlCommand("""
            INSERT INTO tenants(tenant_id,name,entity_type_id,tenant_status_id,created_at,created_by_subject,initial_admin_email)
            SELECT @tenant,@name,entity_type_id,1,now(),@actor,@email FROM tenant_entity_types WHERE code=@type
            """, connection, transaction))
        {
            command.Parameters.AddWithValue("tenant", tenant); command.Parameters.AddWithValue("name", name);
            command.Parameters.AddWithValue("actor", actor); command.Parameters.AddWithValue("email", email); command.Parameters.AddWithValue("type", entityType);
            if (await command.ExecuteNonQueryAsync(ct) != 1) throw new InvalidOperationException("Tenant type is not configured.");
        }
        await using (var command = new NpgsqlCommand("INSERT INTO tenant_invitations(invitation_id,tenant_id,email,created_by_subject) VALUES (@id,@tenant,@email,@actor)", connection, transaction))
        {
            command.Parameters.AddWithValue("id", Guid.NewGuid()); command.Parameters.AddWithValue("tenant", tenant);
            command.Parameters.AddWithValue("email", email); command.Parameters.AddWithValue("actor", actor);
            await command.ExecuteNonQueryAsync(ct);
        }
        await using (var command = new NpgsqlCommand("INSERT INTO provisioning_outbox(message_id,tenant_id,event_type,traceparent) VALUES (@id,@tenant,1,@trace)", connection, transaction))
        {
            command.Parameters.AddWithValue("id", Guid.NewGuid()); command.Parameters.AddWithValue("tenant", tenant);
            command.Parameters.Add("trace", NpgsqlTypes.NpgsqlDbType.Text).Value = (object?)MessagingTelemetry.CurrentTraceParent ?? DBNull.Value;
            await command.ExecuteNonQueryAsync(ct);
        }
        await lease.CommitAsync(ct);
        return new(tenant, name, entityType, "pending", "pending");
    }

    public async Task<IReadOnlyList<TenantMembershipSummary>> ListMembershipsAsync(string subject, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT t.tenant_id,t.name,et.code,ts.code,al.code,m.tenant_admin
            FROM tenant_memberships m JOIN tenants t USING(tenant_id) JOIN tenant_entity_types et USING(entity_type_id)
            JOIN tenant_statuses ts USING(tenant_status_id) JOIN tenant_access_levels al USING(access_level_id)
            JOIN membership_statuses ms USING(membership_status_id)
            WHERE m.identity_subject=@subject AND ms.grants_access AND ts.code <> 'disabled' ORDER BY t.name
            """);
        command.Parameters.AddWithValue("subject", subject);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<TenantMembershipSummary>();
        while (await reader.ReadAsync(ct)) rows.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetBoolean(5)));
        return rows;
    }

    public async Task<IReadOnlyList<Guid>> AcceptInvitationsAsync(string subject, string? email, CancellationToken ct)
    {
        await using var lease = await work.OpenAsync(ct);
        var connection = lease.Connection;
        var transaction = lease.Transaction;
        await using var command = new NpgsqlCommand("""
            WITH accepted AS (
                UPDATE tenant_invitations i SET invitation_state=2, accepted_by_subject=@subject, accepted_at=now()
                FROM tenants t JOIN tenant_statuses ts USING(tenant_status_id)
                WHERE i.tenant_id=t.tenant_id AND ts.code <> 'disabled'
                  AND i.invitation_state=1 AND (i.provisioned_subject=@subject OR
                    (i.provisioned_subject IS NULL AND @email IS NOT NULL AND lower(i.email)=lower(@email)
                     AND NOT EXISTS (SELECT 1 FROM identity_provisioning_outbox j WHERE j.invitation_id=i.invitation_id)))
                RETURNING i.tenant_id,i.email,i.access_level_id,i.tenant_admin
            )
            INSERT INTO tenant_memberships(tenant_id,identity_subject,email,access_level_id,tenant_admin)
            SELECT tenant_id,@subject,email,access_level_id,tenant_admin FROM accepted
            ON CONFLICT(tenant_id,identity_subject) DO UPDATE SET email=EXCLUDED.email,
              access_level_id=EXCLUDED.access_level_id, tenant_admin=EXCLUDED.tenant_admin,
              membership_status_id=(SELECT membership_status_id FROM membership_statuses WHERE code='active'),
              disabled_at=NULL, disabled_by_subject=NULL, updated_at=now()
            RETURNING tenant_id
            """, connection, transaction);
        command.Parameters.AddWithValue("subject", subject); command.Parameters.Add("email", NpgsqlTypes.NpgsqlDbType.Text).Value = (object?)email ?? DBNull.Value;
        var tenants = new List<Guid>();
        await using (var reader = await command.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct)) tenants.Add(reader.GetGuid(0));
        await lease.CommitAsync(ct);
        return tenants;
    }

    public async Task<TenantAccess?> GetAccessAsync(Guid tenantId, string subject, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT al.code,m.tenant_admin FROM tenant_memberships m JOIN tenants t USING(tenant_id)
            JOIN tenant_statuses ts USING(tenant_status_id) JOIN tenant_access_levels al USING(access_level_id)
            JOIN membership_statuses ms USING(membership_status_id)
            WHERE m.tenant_id=@tenant AND m.identity_subject=@subject AND ms.grants_access
              AND ts.code='active' AND t.accounting_provisioning_state=2
            """);
        command.Parameters.AddWithValue("tenant", tenantId); command.Parameters.AddWithValue("subject", subject);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new(reader.GetString(0), reader.GetBoolean(1)) : null;
    }
}
