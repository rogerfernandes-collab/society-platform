using Society.Observability;
using Society.Shared;
using Npgsql;
using Society.TenantManagement.Api.Endpoints;
using Society.TenantManagement.Infrastructure.Directory;
using Society.TenantManagement.Infrastructure.Provisioning;
using Society.TenantManagement.Infrastructure.Users;

var builder = WebApplication.CreateBuilder(args);
builder.AddSocietyTelemetry("Society.TenantManagement.Api", web: true);
var connectionString = builder.Configuration.GetConnectionString("TenantManagement")
    ?? throw new InvalidOperationException("TenantManagement connection string is required.");

builder.Services.AddProblemDetails(ApiProblems.Configure);
builder.Services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddTenantDirectory();
builder.Services.AddTenantUserAdministration();
builder.Services.AddTenantProvisioning();
builder.Services.AddAuthentication("Bearer").AddJwtBearer("Bearer", options =>
{
    options.MapInboundClaims = false;
    options.Authority = builder.Configuration["Authentication:Authority"];
    options.Audience = builder.Configuration["Authentication:Audience"];
    options.RequireHttpsMetadata = builder.Configuration.GetValue("Authentication:RequireHttpsMetadata", true);
});
builder.Services.AddAuthorization();

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapGet("/health/live", () => Results.Ok(new { status = "Healthy" }));
app.MapGet("/health/ready", async (NpgsqlDataSource db, CancellationToken ct) =>
{
    await using var connection = await db.OpenConnectionAsync(ct);
    return Results.Ok(new { status = "Ready" });
});
app.MapTenantDirectoryEndpoints();
app.MapTenantUserAdministrationEndpoints();
app.MapTenantLifecycleEndpoints();

var dataSource = app.Services.GetRequiredService<NpgsqlDataSource>();
var schema = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "schema.sql"));
await TenantDirectoryRegistration.InitializeTenantManagementAsync(dataSource, schema, builder.Configuration["Bootstrap:ProductAdminSubject"], CancellationToken.None);
await app.RunAsync();
