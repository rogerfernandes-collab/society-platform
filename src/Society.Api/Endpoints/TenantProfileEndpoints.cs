using System.Net.Http.Headers;
using Npgsql;

namespace Society.Api.Endpoints;

public static class TenantProfileEndpoints
{
    public static IEndpointRouteBuilder MapTenantProfileEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/accounting/tenants/{tenantId:guid}/profile", async (
            Guid tenantId, HttpContext context, NpgsqlDataSource db, IHttpClientFactory clients, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var access = await GetTenantAccessAsync(tenantId, context, clients, ct);
            if (access is null) return Results.Forbid();
            await using var connection = await db.OpenConnectionAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(ct);
            await SetTenantContextAsync(connection, transaction, tenantId, ct);

            ProfileResponse? profile;
            await using (var command = new NpgsqlCommand("SELECT display_name, entity_type FROM tenant_profiles WHERE tenant_id = @tenant", connection, transaction))
            {
                command.Parameters.AddWithValue("tenant", tenantId);
                await using var reader = await command.ExecuteReaderAsync(ct);
                profile = await reader.ReadAsync(ct) ? new ProfileResponse(tenantId, reader.GetString(0), reader.GetString(1), [], [], []) : null;
            }
            if (profile is null) return Results.NotFound();

            var addresses = new List<AddressResponse>();
            await using (var command = new NpgsqlCommand("SELECT address_kind, address_line_1, address_line_2, city, state, postal_code, country FROM tenant_addresses WHERE tenant_id = @tenant ORDER BY address_kind", connection, transaction))
            {
                command.Parameters.AddWithValue("tenant", tenantId);
                await using var reader = await command.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct)) addresses.Add(new(reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetString(6)));
            }
            var contacts = new List<ContactResponse>();
            await using (var command = new NpgsqlCommand("SELECT contact_kind, name, email, phone FROM tenant_contacts WHERE tenant_id = @tenant ORDER BY contact_kind", connection, transaction))
            {
                command.Parameters.AddWithValue("tenant", tenantId);
                await using var reader = await command.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct)) contacts.Add(new(reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3)));
            }
            var registrations = new List<RegistrationResponse>();
            await using (var command = new NpgsqlCommand("SELECT rt.code, rt.display_name, r.registration_number, r.registering_authority, r.registration_date FROM tenant_registrations r JOIN registration_types rt USING (registration_type_id) WHERE r.tenant_id = @tenant ORDER BY r.registration_date", connection, transaction))
            {
                command.Parameters.AddWithValue("tenant", tenantId);
                await using var reader = await command.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct)) registrations.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetFieldValue<DateOnly>(4)));
            }
            await transaction.CommitAsync(ct);
            return Results.Ok(profile with { Addresses = addresses, Contacts = contacts, Registrations = registrations });
        }).RequireAuthorization();

        endpoints.MapPut("/api/v1/accounting/tenants/{tenantId:guid}/profile", async (
            Guid tenantId, ProfileUpdate request, HttpContext context, NpgsqlDataSource db, IHttpClientFactory clients, CancellationToken ct) =>
        {
            var access = await GetTenantAccessAsync(tenantId, context, clients, ct);
            if (access is null) return Results.Forbid();
            if (!access.IsTenantAdmin)
                return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Tenant Admin permission is required to edit the organisation profile.");
            var name = request.DisplayName?.Trim();
            var entityType = request.EntityType?.Trim().ToLowerInvariant();
            var addresses = request.Addresses ?? [];
            var contacts = request.Contacts ?? [];
            var registrations = request.Registrations ?? [];
            if (string.IsNullOrWhiteSpace(name) || name.Length > 160 || entityType is not ("trust" or "society") ||
                addresses.Any(a => string.IsNullOrWhiteSpace(a.AddressKind) || string.IsNullOrWhiteSpace(a.AddressLine1) || string.IsNullOrWhiteSpace(a.City) || string.IsNullOrWhiteSpace(a.State) || string.IsNullOrWhiteSpace(a.PostalCode)) ||
                contacts.Any(c => string.IsNullOrWhiteSpace(c.ContactKind) || string.IsNullOrWhiteSpace(c.Name)) ||
                registrations.Any(r => string.IsNullOrWhiteSpace(r.RegistrationType) || string.IsNullOrWhiteSpace(r.RegistrationNumber) || string.IsNullOrWhiteSpace(r.RegisteringAuthority) || r.RegistrationDate == DateOnly.MinValue))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["profile"] = ["Provide a name, Trust/Society type, and complete address, contact, and registration details."] });

            await using var connection = await db.OpenConnectionAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(ct);
            await SetTenantContextAsync(connection, transaction, tenantId, ct);
            await using (var command = new NpgsqlCommand("INSERT INTO accounting_tenants(tenant_id) VALUES (@tenant) ON CONFLICT DO NOTHING", connection, transaction))
            {
                command.Parameters.AddWithValue("tenant", tenantId);
                await command.ExecuteNonQueryAsync(ct);
            }
            await using (var command = new NpgsqlCommand("INSERT INTO tenant_profiles(tenant_id, display_name, entity_type) VALUES (@tenant, @name, @type) ON CONFLICT(tenant_id) DO UPDATE SET display_name = EXCLUDED.display_name, entity_type = EXCLUDED.entity_type, updated_at = now()", connection, transaction))
            {
                command.Parameters.AddWithValue("tenant", tenantId); command.Parameters.AddWithValue("name", name); command.Parameters.AddWithValue("type", entityType);
                await command.ExecuteNonQueryAsync(ct);
            }
            foreach (var table in new[] { "tenant_addresses", "tenant_contacts", "tenant_registrations" })
            {
                await using var command = new NpgsqlCommand($"DELETE FROM {table} WHERE tenant_id = @tenant", connection, transaction);
                command.Parameters.AddWithValue("tenant", tenantId);
                await command.ExecuteNonQueryAsync(ct);
            }
            foreach (var address in addresses)
            {
                await using var command = new NpgsqlCommand("INSERT INTO tenant_addresses(tenant_id,address_id,address_kind,address_line_1,address_line_2,city,state,postal_code,country) VALUES (@tenant,@id,@kind,@line1,@line2,@city,@state,@postal,@country)", connection, transaction);
                command.Parameters.AddWithValue("tenant", tenantId); command.Parameters.AddWithValue("id", Guid.NewGuid()); command.Parameters.AddWithValue("kind", address.AddressKind.Trim()); command.Parameters.AddWithValue("line1", address.AddressLine1.Trim()); command.Parameters.AddWithValue("line2", (object?)address.AddressLine2?.Trim() ?? DBNull.Value); command.Parameters.AddWithValue("city", address.City.Trim()); command.Parameters.AddWithValue("state", address.State.Trim()); command.Parameters.AddWithValue("postal", address.PostalCode.Trim()); command.Parameters.AddWithValue("country", string.IsNullOrWhiteSpace(address.Country) ? "India" : address.Country.Trim());
                await command.ExecuteNonQueryAsync(ct);
            }
            foreach (var contact in contacts)
            {
                await using var command = new NpgsqlCommand("INSERT INTO tenant_contacts(tenant_id,contact_id,contact_kind,name,email,phone) VALUES (@tenant,@id,@kind,@name,@email,@phone)", connection, transaction);
                command.Parameters.AddWithValue("tenant", tenantId); command.Parameters.AddWithValue("id", Guid.NewGuid()); command.Parameters.AddWithValue("kind", contact.ContactKind.Trim()); command.Parameters.AddWithValue("name", contact.Name.Trim()); command.Parameters.AddWithValue("email", (object?)contact.Email?.Trim() ?? DBNull.Value); command.Parameters.AddWithValue("phone", (object?)contact.Phone?.Trim() ?? DBNull.Value);
                await command.ExecuteNonQueryAsync(ct);
            }
            foreach (var registration in registrations)
            {
                await using var command = new NpgsqlCommand("INSERT INTO tenant_registrations(tenant_id,registration_id,registration_type_id,registration_number,registering_authority,registration_date) SELECT @tenant,@id,registration_type_id,@number,@authority,@date FROM registration_types WHERE code=@code", connection, transaction);
                command.Parameters.AddWithValue("tenant", tenantId); command.Parameters.AddWithValue("id", Guid.NewGuid()); command.Parameters.AddWithValue("number", registration.RegistrationNumber.Trim()); command.Parameters.AddWithValue("authority", registration.RegisteringAuthority.Trim()); command.Parameters.AddWithValue("date", registration.RegistrationDate); command.Parameters.AddWithValue("code", registration.RegistrationType.Trim());
                if (await command.ExecuteNonQueryAsync(ct) == 0) return Results.ValidationProblem(new Dictionary<string, string[]> { ["registrations"] = [$"Unknown registration type '{registration.RegistrationType}'."] });
            }
            await transaction.CommitAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization();

        return endpoints;
    }

    private static async Task<TenantAccess?> GetTenantAccessAsync(Guid tenantId, HttpContext context, IHttpClientFactory factory, CancellationToken ct)
    {
        var token = context.Request.Headers.Authorization.ToString();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v1/me/tenants/{tenantId}/access");
        if (AuthenticationHeaderValue.TryParse(token, out var authorization)) request.Headers.Authorization = authorization;
        using var response = await factory.CreateClient("tenant-management").SendAsync(request, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Forbidden || response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        if (!response.IsSuccessStatusCode) throw new HttpRequestException("Tenant membership verification is temporarily unavailable.");
        return await response.Content.ReadFromJsonAsync<TenantAccess>(cancellationToken: ct);
    }

    private static async Task SetTenantContextAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid tenantId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, transaction);
        command.Parameters.AddWithValue("tenant", tenantId.ToString());
        await command.ExecuteScalarAsync(ct);
    }

    private sealed record TenantAccess(string AccessLevel, bool IsTenantAdmin);
    private sealed record ProfileUpdate(string? DisplayName, string? EntityType, List<AddressInput>? Addresses, List<ContactInput>? Contacts, List<RegistrationInput>? Registrations);
    private sealed record AddressInput(string AddressKind, string AddressLine1, string? AddressLine2, string City, string State, string PostalCode, string? Country);
    private sealed record ContactInput(string ContactKind, string Name, string? Email, string? Phone);
    private sealed record RegistrationInput(string RegistrationType, string RegistrationNumber, string RegisteringAuthority, DateOnly RegistrationDate);
    private sealed record AddressResponse(string AddressKind, string AddressLine1, string? AddressLine2, string City, string State, string PostalCode, string Country);
    private sealed record ContactResponse(string ContactKind, string Name, string? Email, string? Phone);
    private sealed record RegistrationResponse(string RegistrationType, string RegistrationTypeName, string RegistrationNumber, string RegisteringAuthority, DateOnly RegistrationDate);
    private sealed record ProfileResponse(Guid TenantId, string DisplayName, string EntityType, List<AddressResponse> Addresses, List<ContactResponse> Contacts, List<RegistrationResponse> Registrations);
}
