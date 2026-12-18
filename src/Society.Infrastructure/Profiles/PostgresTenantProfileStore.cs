using Society.Infrastructure.Persistence;
using Npgsql;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Society.Application.Profiles;
using Society.Domain.Profiles;

namespace Society.Infrastructure.Profiles;

public sealed class PostgresTenantProfileStore(NpgsqlDataSource dataSource, PostgresUnitOfWork? unitOfWork = null) : ITenantProfileStore
{
    private readonly PostgresUnitOfWork work = unitOfWork ?? new(dataSource);

    public async Task ProvisionAsync(Guid messageId, Guid tenantId, string name, string entityType, CancellationToken ct)
    {
        await using var lease = await work.OpenAsync(ct);
        var connection = lease.Connection;
        var transaction = lease.Transaction;
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await using (var claim = new NpgsqlCommand("""
            INSERT INTO processed_messages(message_id,tenant_id,consumer_name) VALUES (@id,@tenant,'accounting-provisioning')
            ON CONFLICT (message_id) DO NOTHING
            """, connection, transaction))
        {
            claim.Parameters.AddWithValue("id", messageId); claim.Parameters.AddWithValue("tenant", tenantId);
            if (await claim.ExecuteNonQueryAsync(ct) == 0)
            {
                await using var verify = new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM processed_messages WHERE message_id=@id AND tenant_id=@tenant AND consumer_name='accounting-provisioning')", connection, transaction);
                verify.Parameters.AddWithValue("id", messageId); verify.Parameters.AddWithValue("tenant", tenantId);
                if (!(bool)(await verify.ExecuteScalarAsync(ct) ?? false)) throw new InvalidOperationException("Message identity conflict.");
                await lease.CommitAsync(ct); return;
            }
        }
        await using var command = new NpgsqlCommand("""
            INSERT INTO accounting_tenants(tenant_id) VALUES (@tenant) ON CONFLICT DO NOTHING;
            INSERT INTO tenant_profiles(tenant_id,display_name,entity_type) VALUES (@tenant,@name,@type) ON CONFLICT DO NOTHING;
            INSERT INTO tenant_accounting_settings(tenant_id) VALUES (@tenant) ON CONFLICT DO NOTHING;
            """, connection, transaction);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("name", name);
        command.Parameters.AddWithValue("type", entityType);
        await command.ExecuteNonQueryAsync(ct);
        await lease.CommitAsync(ct);
    }

    public async Task<TenantProfile?> GetAsync(Guid tenantId, CancellationToken ct)
    {
        await using var lease = await work.OpenAsync(ct);
        var connection = lease.Connection;
        var transaction = lease.Transaction;
        await SetTenantAsync(connection, transaction, tenantId, ct);
        string name, type; uint version;
        await using (var command = new NpgsqlCommand("SELECT display_name, entity_type, xmin FROM tenant_profiles WHERE tenant_id=@tenant", connection, transaction))
        {
            command.Parameters.AddWithValue("tenant", tenantId);
            await using var reader = await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) return null;
            name = reader.GetString(0); type = reader.GetString(1); version = reader.GetFieldValue<uint>(2);
        }
        var addresses = new List<ProfileAddress>();
        await using (var command = new NpgsqlCommand("SELECT address_kind,address_line_1,address_line_2,city,state,postal_code,country FROM tenant_addresses WHERE tenant_id=@tenant ORDER BY address_kind", connection, transaction))
        {
            command.Parameters.AddWithValue("tenant", tenantId);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) addresses.Add(new(reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetString(6)));
        }
        var contacts = new List<ProfileContact>();
        await using (var command = new NpgsqlCommand("SELECT contact_kind,name,email,phone FROM tenant_contacts WHERE tenant_id=@tenant ORDER BY contact_kind", connection, transaction))
        {
            command.Parameters.AddWithValue("tenant", tenantId);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) contacts.Add(new(reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3)));
        }
        var registrations = new List<ProfileRegistration>();
        await using (var command = new NpgsqlCommand("SELECT rt.code,r.registration_number,r.registering_authority,r.registration_date,rt.display_name FROM tenant_registrations r JOIN registration_types rt USING(registration_type_id) WHERE r.tenant_id=@tenant ORDER BY r.registration_date", connection, transaction))
        {
            command.Parameters.AddWithValue("tenant", tenantId);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) registrations.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetFieldValue<DateOnly>(3), reader.GetString(4)));
        }
        await lease.CommitAsync(ct);
        return TenantProfile.Restore(tenantId, name, type, addresses, contacts, registrations, version);
    }

    public async Task<bool> SaveAsync(TenantProfile profile, CancellationToken ct)
    {
        await using var lease = await work.OpenAsync(ct);
        var connection = lease.Connection;
        var transaction = lease.Transaction;
        await SetTenantAsync(connection, transaction, profile.TenantId, ct);
        await using (var db = new ProfileDbContext(connection))
        {
            await db.Database.UseTransactionAsync(transaction, ct);
            var row = await db.Profiles.SingleOrDefaultAsync(x => x.TenantId == profile.TenantId, ct);
            if (row is null) return false;
            db.Entry(row).Property(x => x.Version).OriginalValue = profile.Version;
            row.DisplayName = profile.DisplayName;
            row.EntityType = profile.EntityType;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return false; }
        }
        foreach (var table in new[] { "tenant_addresses", "tenant_contacts", "tenant_registrations" })
        {
            await using var command = new NpgsqlCommand($"DELETE FROM {table} WHERE tenant_id=@tenant", connection, transaction);
            command.Parameters.AddWithValue("tenant", profile.TenantId);
            await command.ExecuteNonQueryAsync(ct);
        }
        foreach (var address in profile.Addresses)
        {
            await using var command = new NpgsqlCommand("INSERT INTO tenant_addresses(tenant_id,address_id,address_kind,address_line_1,address_line_2,city,state,postal_code,country) VALUES (@tenant,@id,@kind,@line1,@line2,@city,@state,@postal,@country)", connection, transaction);
            command.Parameters.AddWithValue("tenant", profile.TenantId); command.Parameters.AddWithValue("id", Guid.NewGuid());
            command.Parameters.AddWithValue("kind", address.AddressKind.Trim()); command.Parameters.AddWithValue("line1", address.AddressLine1.Trim());
            command.Parameters.AddWithValue("line2", (object?)address.AddressLine2?.Trim() ?? DBNull.Value); command.Parameters.AddWithValue("city", address.City.Trim());
            command.Parameters.AddWithValue("state", address.State.Trim()); command.Parameters.AddWithValue("postal", address.PostalCode.Trim());
            command.Parameters.AddWithValue("country", string.IsNullOrWhiteSpace(address.Country) ? "India" : address.Country.Trim());
            await command.ExecuteNonQueryAsync(ct);
        }
        foreach (var contact in profile.Contacts)
        {
            await using var command = new NpgsqlCommand("INSERT INTO tenant_contacts(tenant_id,contact_id,contact_kind,name,email,phone) VALUES (@tenant,@id,@kind,@name,@email,@phone)", connection, transaction);
            command.Parameters.AddWithValue("tenant", profile.TenantId); command.Parameters.AddWithValue("id", Guid.NewGuid());
            command.Parameters.AddWithValue("kind", contact.ContactKind.Trim()); command.Parameters.AddWithValue("name", contact.Name.Trim());
            command.Parameters.AddWithValue("email", (object?)contact.Email?.Trim() ?? DBNull.Value); command.Parameters.AddWithValue("phone", (object?)contact.Phone?.Trim() ?? DBNull.Value);
            await command.ExecuteNonQueryAsync(ct);
        }
        foreach (var registration in profile.Registrations)
        {
            await using var command = new NpgsqlCommand("INSERT INTO tenant_registrations(tenant_id,registration_id,registration_type_id,registration_number,registering_authority,registration_date) SELECT @tenant,@id,registration_type_id,@number,@authority,@date FROM registration_types WHERE code=@code", connection, transaction);
            command.Parameters.AddWithValue("tenant", profile.TenantId); command.Parameters.AddWithValue("id", Guid.NewGuid());
            command.Parameters.AddWithValue("number", registration.RegistrationNumber.Trim()); command.Parameters.AddWithValue("authority", registration.RegisteringAuthority.Trim());
            command.Parameters.AddWithValue("date", registration.RegistrationDate); command.Parameters.AddWithValue("code", registration.RegistrationType);
            if (await command.ExecuteNonQueryAsync(ct) != 1) throw new InvalidOperationException("Registration type is not configured.");
        }
        await lease.CommitAsync(ct);
        return true;
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid tenantId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, transaction);
        command.Parameters.AddWithValue("tenant", tenantId.ToString());
        await command.ExecuteScalarAsync(ct);
    }
}
