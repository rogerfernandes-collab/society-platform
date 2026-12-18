using Society.Observability;
using Society.Shared;
using Society.Application.AccountingSettings;
using Society.Application.ChartOfAccounts;
using Society.Application.OpeningBalances;
using Society.Infrastructure.ChartOfAccounts;
using Society.Infrastructure.OpeningBalances;
using Society.Infrastructure.AccountingSettings;
using Npgsql;
using Society.Api.Endpoints;
using Society.Application.Profiles;
using Society.Infrastructure.Profiles;

var builder = WebApplication.CreateBuilder(args);
builder.AddSocietyTelemetry("Society.Api", web: true);
var connectionString = builder.Configuration.GetConnectionString("Accounting")
    ?? throw new InvalidOperationException("Accounting connection string is required.");
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<Society.Infrastructure.Persistence.PostgresUnitOfWork>();
builder.Services.AddScoped<Society.Application.IUnitOfWork>(sp => sp.GetRequiredService<Society.Infrastructure.Persistence.PostgresUnitOfWork>());
builder.Services.AddScoped<IAccountingSettingsStore, PostgresAccountingSettingsStore>();
builder.Services.AddScoped<AccountingSettingsService>();
builder.Services.AddScoped<IChartStore, PostgresChartStore>();
builder.Services.AddScoped<ChartService>();
builder.Services.AddScoped<IOpeningBalanceStore, PostgresOpeningBalanceStore>();
builder.Services.AddScoped<OpeningBalanceService>();
builder.Services.AddScoped<ITenantProfileStore, PostgresTenantProfileStore>();
builder.Services.AddScoped<TenantProfileService>();
builder.Services.AddHttpClient<ITenantAccessVerifier, HttpTenantAccessVerifier>(client =>
    client.BaseAddress = new Uri(builder.Configuration["TenantManagement:BaseUrl"] ?? "http://localhost:5110/"));
builder.Services.AddProblemDetails(ApiProblems.Configure);
builder.Services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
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
if (app.Environment.IsDevelopment()) { app.UseSwagger(); app.UseSwaggerUI(); }

app.MapGet("/health/live", () => Results.Ok(new { status = "Healthy" }));
app.MapGet("/health/ready", async (NpgsqlDataSource db, CancellationToken ct) =>
{
    await using var command = db.CreateCommand("SELECT 1");
    await command.ExecuteScalarAsync(ct);
    return Results.Ok(new { status = "Ready" });
});

app.MapTenantProfileEndpoints();
app.MapAccountingSettingsEndpoints();
app.MapChartEndpoints();
app.MapOpeningBalanceEndpoints();

var dataSource = app.Services.GetRequiredService<NpgsqlDataSource>();
await using (var command = dataSource.CreateCommand(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "accounting-schema.sql"))))
    await command.ExecuteNonQueryAsync();
await app.RunAsync();

public partial class Program { }
