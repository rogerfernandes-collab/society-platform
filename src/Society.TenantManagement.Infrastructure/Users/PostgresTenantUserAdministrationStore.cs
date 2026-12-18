using Society.Observability;
using Society.TenantManagement.Infrastructure.Persistence;
using Society.TenantManagement.Infrastructure.Identity;
using Society.TenantManagement.Infrastructure.Provisioning;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Society.TenantManagement.Application.Users;
using Society.TenantManagement.Domain.Users;

namespace Society.TenantManagement.Infrastructure.Users;

public static class TenantUserAdministrationServiceCollectionExtensions
{
    public static IServiceCollection AddTenantUserAdministration(this IServiceCollection services)
    {
        services.AddSingleton<InitialPasswordProtector>();
        services.AddHostedService<IdentityProvisioningPublisher>();
        services.AddScoped<ITenantUserAdministrationStore, PostgresTenantUserAdministrationStore>();
        services.AddScoped<TenantUserAdministrationService>();
        return services;
    }
}

internal sealed class PostgresTenantUserAdministrationStore(NpgsqlDataSource dataSource, InitialPasswordProtector protector, PostgresUnitOfWork? unitOfWork = null) : ITenantUserAdministrationStore
{
    private readonly PostgresUnitOfWork work = unitOfWork ?? new(dataSource);

    public async Task<bool> IsTenantAdminAsync(Guid tenantId, string subject, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT EXISTS (SELECT 1 FROM tenant_memberships m JOIN membership_statuses ms USING (membership_status_id)
            JOIN tenants t USING (tenant_id) JOIN tenant_statuses ts USING (tenant_status_id)
            WHERE m.tenant_id = @tenant_id AND m.identity_subject = @subject AND m.tenant_admin
              AND ms.code = 'active' AND ts.code <> 'disabled')
            """);
        command.Parameters.AddWithValue("tenant_id", tenantId); command.Parameters.AddWithValue("subject", subject);
        return (bool)(await command.ExecuteScalarAsync(ct) ?? false);
    }

    public async Task<IReadOnlyList<TenantUserSummary>> ListUsersAsync(Guid tenantId, CancellationToken ct)
    {
        const string sql = """
            SELECT m.identity_subject, m.email, al.code, m.tenant_admin, ms.code, m.created_at, m.updated_at, m.disabled_at
            FROM tenant_memberships m JOIN tenant_access_levels al USING (access_level_id) JOIN membership_statuses ms USING (membership_status_id)
            WHERE m.tenant_id = @tenant_id ORDER BY ms.grants_access DESC, lower(coalesce(m.email, m.identity_subject))
            """;
        await using var command = dataSource.CreateCommand(sql); command.Parameters.AddWithValue("tenant_id", tenantId);
        await using var reader = await command.ExecuteReaderAsync(ct); var rows = new List<TenantUserSummary>();
        while (await reader.ReadAsync(ct)) rows.Add(new(reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.GetString(2), reader.GetBoolean(3), reader.GetString(4), reader.GetFieldValue<DateTimeOffset>(5), reader.GetFieldValue<DateTimeOffset>(6), reader.IsDBNull(7) ? null : reader.GetFieldValue<DateTimeOffset>(7)));
        return rows;
    }

    public async Task<IReadOnlyList<TenantInvitationSummary>> ListInvitationsAsync(Guid tenantId, CancellationToken ct)
    {
        const string sql = """
            SELECT i.invitation_id, i.email, al.code, i.tenant_admin, st.code, i.created_at, i.accepted_at,
                   CASE WHEN j.completed_at IS NOT NULL AND j.identity_created THEN 'ready-new' WHEN j.completed_at IS NOT NULL THEN 'ready-existing' WHEN j.failed_at IS NOT NULL THEN 'failed' WHEN j.invitation_id IS NOT NULL THEN 'pending' END
            FROM tenant_invitations i LEFT JOIN identity_provisioning_outbox j USING(invitation_id) JOIN tenant_access_levels al USING (access_level_id) JOIN invitation_statuses st ON st.invitation_status_id = i.invitation_state
            WHERE i.tenant_id = @tenant_id ORDER BY i.created_at DESC LIMIT 100
            """;
        await using var command = dataSource.CreateCommand(sql); command.Parameters.AddWithValue("tenant_id", tenantId);
        await using var reader = await command.ExecuteReaderAsync(ct); var rows = new List<TenantInvitationSummary>();
        while (await reader.ReadAsync(ct)) rows.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetBoolean(3), reader.GetString(4), reader.GetFieldValue<DateTimeOffset>(5), reader.IsDBNull(6) ? null : reader.GetFieldValue<DateTimeOffset>(6), reader.IsDBNull(7) ? null : reader.GetString(7)));
        return rows;
    }

    public async Task<OperationResult> CreateInvitationAsync(Guid tenantId, string actor, InvitationInput input, CancellationToken ct)
    {
        await using var lease = await work.OpenAsync(ct); var c = lease.Connection; var tx = lease.Transaction; await Lock(c, tx, tenantId, ct);
        if (!await IsAdmin(c, tx, tenantId, actor, ct)) return OperationResult.Fail("forbidden");
        await using (var exists = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM tenant_memberships m JOIN membership_statuses ms USING (membership_status_id) WHERE m.tenant_id=@tenant_id AND lower(m.email)=@email AND ms.grants_access)", c, tx))
        { exists.Parameters.AddWithValue("tenant_id", tenantId); exists.Parameters.AddWithValue("email", input.Email!); if ((bool)(await exists.ExecuteScalarAsync(ct) ?? false)) return OperationResult.Fail("active_member"); }
        var id = Guid.NewGuid();
        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO tenant_invitations(invitation_id,tenant_id,email,access_level_id,tenant_admin,invitation_state,created_by_subject)
            SELECT @id,@tenant_id,@email,al.access_level_id,@admin,st.invitation_status_id,@actor FROM tenant_access_levels al CROSS JOIN invitation_statuses st
            WHERE al.code=@access AND st.code='pending' AND EXISTS(SELECT 1 FROM tenants t JOIN tenant_statuses ts USING(tenant_status_id) WHERE t.tenant_id=@tenant_id AND ts.code<>'disabled') ON CONFLICT DO NOTHING
            """, c, tx))
        { cmd.Parameters.AddWithValue("id", id); cmd.Parameters.AddWithValue("tenant_id", tenantId); cmd.Parameters.AddWithValue("email", input.Email!); cmd.Parameters.AddWithValue("admin", input.IsTenantAdmin); cmd.Parameters.AddWithValue("actor", actor); cmd.Parameters.AddWithValue("access", input.AccessLevel!); if (await cmd.ExecuteNonQueryAsync(ct) == 0) return OperationResult.Fail("duplicate_invitation"); }
        if (!input.IsTenantAdmin)
        {
            var encrypted = protector.Protect(id, input.InitialPassword!);
            await using var job = new NpgsqlCommand("""
                INSERT INTO identity_provisioning_outbox(invitation_id,tenant_id,first_name,last_name,encrypted_password,traceparent)
                VALUES (@id,@tenant,@first,@last,@password,@trace)
                """, c, tx);
            job.Parameters.AddWithValue("id", id); job.Parameters.AddWithValue("tenant", tenantId);
            job.Parameters.AddWithValue("first", input.FirstName!.Trim()); job.Parameters.AddWithValue("last", input.LastName!.Trim());
            job.Parameters.AddWithValue("password", encrypted);
            job.Parameters.Add("trace", NpgsqlTypes.NpgsqlDbType.Text).Value = (object?)MessagingTelemetry.CurrentTraceParent ?? DBNull.Value;
            await job.ExecuteNonQueryAsync(ct);
        }
        await lease.CommitAsync(ct); return OperationResult.Ok(new TenantInvitationSummary(id, input.Email!, input.AccessLevel!, input.IsTenantAdmin, "pending", DateTimeOffset.UtcNow, null, input.IsTenantAdmin ? null : "pending"));
    }

    public async Task<OperationResult> RevokeInvitationAsync(Guid tenantId, Guid invitationId, string actor, CancellationToken ct)
    {
        await using var lease = await work.OpenAsync(ct); var c = lease.Connection; var tx = lease.Transaction; await Lock(c, tx, tenantId, ct);
        if (!await IsAdmin(c, tx, tenantId, actor, ct)) return OperationResult.Fail("forbidden");
        await using var cmd = new NpgsqlCommand("UPDATE tenant_invitations SET invitation_state=(SELECT invitation_status_id FROM invitation_statuses WHERE code='revoked') WHERE tenant_id=@tenant_id AND invitation_id=@id AND invitation_state=(SELECT invitation_status_id FROM invitation_statuses WHERE code='pending')", c, tx);
        cmd.Parameters.AddWithValue("tenant_id", tenantId); cmd.Parameters.AddWithValue("id", invitationId); if (await cmd.ExecuteNonQueryAsync(ct) == 0) return OperationResult.Fail("not_found");
        await using (var clear = new NpgsqlCommand("UPDATE identity_provisioning_outbox SET encrypted_password=NULL, failed_at=now() WHERE invitation_id=@id", c, tx))
        { clear.Parameters.AddWithValue("id", invitationId); await clear.ExecuteNonQueryAsync(ct); }
        await lease.CommitAsync(ct); return OperationResult.Ok();
    }

    public Task<OperationResult> UpdateMembershipAsync(Guid tenantId, string identitySubject, string actor, MembershipInput input, CancellationToken ct) => ChangeMembership(tenantId, identitySubject, actor, input, false, false, ct);
    public Task<OperationResult> DeactivateMembershipAsync(Guid tenantId, string identitySubject, string actor, CancellationToken ct) => ChangeMembership(tenantId, identitySubject, actor, null, true, false, ct);
    public Task<OperationResult> ReactivateMembershipAsync(Guid tenantId, string identitySubject, string actor, CancellationToken ct) => ChangeMembership(tenantId, identitySubject, actor, null, false, true, ct);

    private async Task<OperationResult> ChangeMembership(Guid tenantId, string target, string actor, MembershipInput? input, bool deactivate, bool reactivate, CancellationToken ct)
    {
        await using var lease = await work.OpenAsync(ct); var c = lease.Connection; var tx = lease.Transaction; await Lock(c, tx, tenantId, ct);
        if (!await IsAdmin(c, tx, tenantId, actor, ct)) return OperationResult.Fail("forbidden");
        bool isAdmin;
        await using (var cmd = new NpgsqlCommand("SELECT m.tenant_admin FROM tenant_memberships m JOIN membership_statuses ms USING(membership_status_id) WHERE m.tenant_id=@tenant_id AND m.identity_subject=@target AND ms.code=@status", c, tx))
        { cmd.Parameters.AddWithValue("tenant_id", tenantId); cmd.Parameters.AddWithValue("target", target); cmd.Parameters.AddWithValue("status", reactivate ? "disabled" : "active"); var value = await cmd.ExecuteScalarAsync(ct); if (value is null) return OperationResult.Fail("not_found"); isAdmin = (bool)value; }
        if ((deactivate || (input is { IsTenantAdmin: false })) && !TenantUserPolicies.CanRemoveTenantAdmin(isAdmin, await CountAdmins(c, tx, tenantId, ct))) return OperationResult.Fail("last_tenant_admin");
        string sql = deactivate
            ? "UPDATE tenant_memberships SET membership_status_id=(SELECT membership_status_id FROM membership_statuses WHERE code='disabled'), disabled_at=now(), disabled_by_subject=@actor, updated_at=now() WHERE tenant_id=@tenant_id AND identity_subject=@target"
            : reactivate
                ? "UPDATE tenant_memberships SET membership_status_id=(SELECT membership_status_id FROM membership_statuses WHERE code='active'), disabled_at=NULL, disabled_by_subject=NULL, updated_at=now() WHERE tenant_id=@tenant_id AND identity_subject=@target"
                : "UPDATE tenant_memberships m SET access_level_id=al.access_level_id, tenant_admin=@admin, updated_at=now() FROM tenant_access_levels al WHERE m.tenant_id=@tenant_id AND m.identity_subject=@target AND al.code=@access";
        await using (var cmd = new NpgsqlCommand(sql, c, tx))
        { cmd.Parameters.AddWithValue("tenant_id", tenantId); cmd.Parameters.AddWithValue("target", target); if (deactivate) cmd.Parameters.AddWithValue("actor", actor); if (input is not null) { cmd.Parameters.AddWithValue("admin", input.IsTenantAdmin); cmd.Parameters.AddWithValue("access", input.AccessLevel!); } await cmd.ExecuteNonQueryAsync(ct); }
        await lease.CommitAsync(ct); return OperationResult.Ok();
    }

    private static async Task<int> CountAdmins(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenant, CancellationToken ct)
    { await using var cmd = new NpgsqlCommand("SELECT count(*) FROM tenant_memberships m JOIN membership_statuses ms USING(membership_status_id) WHERE m.tenant_id=@tenant_id AND m.tenant_admin AND ms.code='active'", c, tx); cmd.Parameters.AddWithValue("tenant_id", tenant); return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)); }
    private static async Task<bool> IsAdmin(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenant, string subject, CancellationToken ct)
    { await using var cmd = new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM tenant_memberships m JOIN membership_statuses ms USING(membership_status_id) JOIN tenants t USING(tenant_id) JOIN tenant_statuses ts USING(tenant_status_id) WHERE m.tenant_id=@tenant_id AND m.identity_subject=@subject AND m.tenant_admin AND ms.code='active' AND ts.code<>'disabled')", c, tx); cmd.Parameters.AddWithValue("tenant_id", tenant); cmd.Parameters.AddWithValue("subject", subject); return (bool)(await cmd.ExecuteScalarAsync(ct) ?? false); }
    private static async Task Lock(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenant, CancellationToken ct)
    { await using var cmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@tenant_id,0))", c, tx); cmd.Parameters.AddWithValue("tenant_id", tenant.ToString()); await cmd.ExecuteNonQueryAsync(ct); }
}
