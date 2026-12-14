using Society.TenantManagement.Api.Endpoints;
using Society.TenantManagement.Infrastructure.Users;
using System.Security.Claims;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("TenantManagement")
    ?? throw new InvalidOperationException("TenantManagement connection string is required.");

builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddTenantUserAdministration();
builder.Services
    .AddAuthentication("Bearer")
    .AddJwtBearer("Bearer", options =>
    {
        options.MapInboundClaims = false;
        options.Authority = builder.Configuration["Authentication:Authority"];
        options.Audience = builder.Configuration["Authentication:Audience"];
        options.RequireHttpsMetadata = builder.Configuration.GetValue("Authentication:RequireHttpsMetadata", true);
    });
builder.Services.AddAuthorization();

var app = builder.Build();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapGet("/health/live", () => Results.Ok(new { status = "Healthy" }));
app.MapGet("/health/ready", async (NpgsqlDataSource db, CancellationToken cancellationToken) =>
{
    await using var command = db.CreateCommand("SELECT 1");
    await command.ExecuteScalarAsync(cancellationToken);
    return Results.Ok(new { status = "Ready" });
});

app.MapGet("/api/v1/admin/tenants", async (ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken cancellationToken) =>
{
    if (!await IsProductAdminAsync(user, db, cancellationToken)) return Results.Forbid();

    const string sql = """
        SELECT t.tenant_id, t.name, et.code, ts.code
        FROM tenants t
        JOIN tenant_entity_types et USING (entity_type_id)
        JOIN tenant_statuses ts USING (tenant_status_id)
        ORDER BY t.created_at DESC
        """;
    await using var command = db.CreateCommand(sql);
    await using var reader = await command.ExecuteReaderAsync(cancellationToken);
    var tenants = new List<TenantSummary>();
    while (await reader.ReadAsync(cancellationToken))
    {
        tenants.Add(new TenantSummary(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
    }
    return Results.Ok(tenants);
}).RequireAuthorization();

app.MapPost("/api/v1/admin/tenants", async (CreateTenantRequest request, ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken cancellationToken) =>
{
    if (!await IsProductAdminAsync(user, db, cancellationToken)) return Results.Forbid();

    var name = request.Name?.Trim();
    var email = request.InitialAdminEmail?.Trim();
    var entityType = request.EntityType?.Trim().ToLowerInvariant();
    if (string.IsNullOrWhiteSpace(name) || name.Length > 160 ||
        string.IsNullOrWhiteSpace(email) || email.Length > 254 || !email.Contains('@') ||
        entityType is not ("trust" or "society"))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["request"] = ["Provide a tenant name, Trust/Society type, and valid initial administrator email."]
        });
    }

    var subject = GetSubject(user);
    if (string.IsNullOrWhiteSpace(subject)) return Results.Unauthorized();

    var tenantId = Guid.NewGuid();
    var invitationId = Guid.NewGuid();
    var messageId = Guid.NewGuid();
    var createdAt = DateTimeOffset.UtcNow;
    await using var connection = await db.OpenConnectionAsync(cancellationToken);
    await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
    await using (var command = new NpgsqlCommand("""
        INSERT INTO tenants (tenant_id, name, entity_type_id, tenant_status_id, created_at, created_by_subject, initial_admin_email)
        SELECT @tenant_id, @name, entity_type_id, 1, @created_at, @created_by, @email
        FROM tenant_entity_types WHERE code = @entity_type
        """, connection, transaction))
    {
        command.Parameters.AddWithValue("tenant_id", tenantId);
        command.Parameters.AddWithValue("name", name);
        command.Parameters.AddWithValue("created_at", createdAt);
        command.Parameters.AddWithValue("created_by", subject);
        command.Parameters.AddWithValue("email", email);
        command.Parameters.AddWithValue("entity_type", entityType);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
    await using (var command = new NpgsqlCommand("INSERT INTO tenant_invitations (invitation_id, tenant_id, email) VALUES (@id, @tenant, @email)", connection, transaction))
    {
        command.Parameters.AddWithValue("id", invitationId);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("email", email);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
    await using (var command = new NpgsqlCommand("INSERT INTO provisioning_outbox (message_id, tenant_id, event_type) VALUES (@id, @tenant, 1)", connection, transaction))
    {
        command.Parameters.AddWithValue("id", messageId);
        command.Parameters.AddWithValue("tenant", tenantId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
    await transaction.CommitAsync(cancellationToken);

    return Results.Created($"/api/v1/admin/tenants/{tenantId}",
        new TenantSummary(tenantId, name, entityType, "pending"));
}).RequireAuthorization();

app.MapGet("/api/v1/auth/me", async (HttpContext context, NpgsqlDataSource db, ILogger<Program> logger) =>
{
    context.Response.Headers.CacheControl = "no-store";
    var isProductAdmin = await IsProductAdminAsync(context.User, db, context.RequestAborted);
    if (app.Environment.IsDevelopment())
    {
        logger.LogInformation("Authenticated profile evaluated. Has subject: {HasSubject}; Product Admin: {IsProductAdmin}",
            !string.IsNullOrWhiteSpace(GetSubject(context.User)), isProductAdmin);
        logger.LogInformation("Authentication claim types: {ClaimTypes}", string.Join(",", context.User.Claims.Select(claim => claim.Type)));
    }
    return Results.Ok(new
    {
        subject = GetSubject(context.User),
        username = context.User.FindFirstValue("preferred_username"),
        issuer = context.User.FindFirstValue("iss"),
        isProductAdmin
    });
}).RequireAuthorization();

app.MapGet("/api/v1/me/tenants", async (HttpContext context, ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken cancellationToken) =>
{
    context.Response.Headers.CacheControl = "no-store";
    var subject = GetSubject(user);
    if (string.IsNullOrWhiteSpace(subject)) return Results.Unauthorized();
    const string sql = """
        SELECT t.tenant_id, t.name, et.code, ts.code, al.code, m.tenant_admin
        FROM tenant_memberships m
        JOIN tenants t USING (tenant_id)
        JOIN tenant_entity_types et USING (entity_type_id)
        JOIN tenant_statuses ts USING (tenant_status_id)
        JOIN tenant_access_levels al USING (access_level_id)
        JOIN membership_statuses ms USING (membership_status_id)
        WHERE m.identity_subject = @subject AND ms.grants_access AND ts.code <> 'disabled'
        ORDER BY t.name
        """;
    await using var command = db.CreateCommand(sql);
    command.Parameters.AddWithValue("subject", subject);
    await using var reader = await command.ExecuteReaderAsync(cancellationToken);
    var memberships = new List<TenantMembershipSummary>();
    while (await reader.ReadAsync(cancellationToken))
        memberships.Add(new TenantMembershipSummary(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetBoolean(5)));
    return Results.Ok(memberships);
}).RequireAuthorization();

app.MapPost("/api/v1/me/invitations/accept", async (ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken cancellationToken) =>
{
    var subject = GetSubject(user);
    var email = user.FindFirstValue("email")?.Trim();
    var emailVerified = bool.TryParse(user.FindFirstValue("email_verified"), out var verified) && verified;
    if (string.IsNullOrWhiteSpace(subject)) return Results.Unauthorized();
    if (!emailVerified || string.IsNullOrWhiteSpace(email))
        return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "A verified email address is required to accept an invitation.");

    await using var connection = await db.OpenConnectionAsync(cancellationToken);
    await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
    const string acceptSql = """
        WITH accepted AS (
            UPDATE tenant_invitations i SET invitation_state = 2, accepted_by_subject = @subject, accepted_at = now()
            FROM tenants t JOIN tenant_statuses ts USING (tenant_status_id)
            WHERE i.tenant_id = t.tenant_id AND ts.code <> 'disabled'
              AND i.invitation_state = 1 AND lower(i.email) = lower(@email)
            RETURNING i.tenant_id, i.email, i.access_level_id, i.tenant_admin
        )
        INSERT INTO tenant_memberships(tenant_id, identity_subject, email, access_level_id, tenant_admin)
        SELECT tenant_id, @subject, email, access_level_id, tenant_admin FROM accepted
        ON CONFLICT (tenant_id, identity_subject) DO UPDATE
            SET email = EXCLUDED.email,
                access_level_id = EXCLUDED.access_level_id,
                tenant_admin = EXCLUDED.tenant_admin,
                membership_status_id = (SELECT membership_status_id FROM membership_statuses WHERE code = 'active'),
                disabled_at = NULL,
                disabled_by_subject = NULL,
                updated_at = now()
        RETURNING tenant_id
        """;
    var acceptedTenantIds = new List<Guid>();
    await using (var command = new NpgsqlCommand(acceptSql, connection, transaction))
    {
        command.Parameters.AddWithValue("email", email);
        command.Parameters.AddWithValue("subject", subject);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) acceptedTenantIds.Add(reader.GetGuid(0));
    }
    await transaction.CommitAsync(cancellationToken);
    return Results.Ok(new { acceptedTenantIds });
}).RequireAuthorization();

app.MapGet("/api/v1/me/tenants/{tenantId:guid}/access", async (Guid tenantId, HttpContext context, ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken cancellationToken) =>
{
    context.Response.Headers.CacheControl = "no-store";
    var subject = GetSubject(user);
    if (string.IsNullOrWhiteSpace(subject)) return Results.Unauthorized();
    const string sql = """
        SELECT al.code, m.tenant_admin
        FROM tenant_memberships m
        JOIN tenants t USING (tenant_id)
        JOIN tenant_statuses ts USING (tenant_status_id)
        JOIN tenant_access_levels al USING (access_level_id)
        JOIN membership_statuses ms USING (membership_status_id)
        WHERE m.tenant_id = @tenant_id AND m.identity_subject = @subject
          AND ms.grants_access AND ts.code <> 'disabled'
        """;
    await using var command = db.CreateCommand(sql);
    command.Parameters.AddWithValue("tenant_id", tenantId);
    command.Parameters.AddWithValue("subject", subject);
    await using var reader = await command.ExecuteReaderAsync(cancellationToken);
    if (!await reader.ReadAsync(cancellationToken)) return Results.Forbid();
    return Results.Ok(new TenantAccess(reader.GetString(0), reader.GetBoolean(1)));
}).RequireAuthorization();

app.MapTenantUserAdministrationEndpoints();

var dataSource = app.Services.GetRequiredService<NpgsqlDataSource>();
var schema = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "schema.sql"));
await using (var command = dataSource.CreateCommand(schema)) await command.ExecuteNonQueryAsync();
var bootstrapSubject = builder.Configuration["Bootstrap:ProductAdminSubject"];
if (!string.IsNullOrWhiteSpace(bootstrapSubject))
{
    await using var command = dataSource.CreateCommand("INSERT INTO product_admin_assignments(identity_subject) VALUES (@subject) ON CONFLICT DO NOTHING");
    command.Parameters.AddWithValue("subject", bootstrapSubject);
    await command.ExecuteNonQueryAsync();
}

await app.RunAsync();

static async Task<bool> IsProductAdminAsync(ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken cancellationToken)
{
    var subject = GetSubject(user);
    if (string.IsNullOrWhiteSpace(subject)) return false;
    await using var command = db.CreateCommand("SELECT EXISTS (SELECT 1 FROM product_admin_assignments WHERE identity_subject = @subject AND is_enabled)");
    command.Parameters.AddWithValue("subject", subject);
    return (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
}

static string? GetSubject(ClaimsPrincipal user) =>
    user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier);

internal sealed record CreateTenantRequest(string? Name, string? EntityType, string? InitialAdminEmail);
internal sealed record TenantSummary(Guid TenantId, string Name, string EntityType, string Status);
internal sealed record TenantMembershipSummary(Guid TenantId, string Name, string EntityType, string Status, string AccessLevel, bool IsTenantAdmin);
internal sealed record TenantAccess(string AccessLevel, bool IsTenantAdmin);
