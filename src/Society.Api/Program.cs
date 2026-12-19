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
using Society.Application.Ledger;
using Society.Infrastructure.Ledger;
using Society.Infrastructure.Persistence;

using Society.Application.Reporting;
using Society.Infrastructure.Reporting;

using Society.Application.Imports;
using Society.Infrastructure.Imports;
using Society.Infrastructure;
using Society.Application.Receipts;
using Society.Infrastructure.Receipts;
var migrateLedger = args.Contains("--migrate-ledger");
var builder = WebApplication.CreateBuilder(args.Where(a => a != "--migrate-ledger").ToArray());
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
builder.Services.AddHostedService<Society.Api.ImportOutboxPublisher>();
builder.Services.AddHostedService<Society.Api.ReceiptOutboxPublisher>();
builder.Services.AddScoped<PostgresReceiptStore>();
builder.Services.AddScoped<IReceiptStore>(sp=>sp.GetRequiredService<PostgresReceiptStore>());
builder.Services.AddScoped<IReceiptWorkerStore>(sp=>sp.GetRequiredService<PostgresReceiptStore>());
builder.Services.AddScoped<StageReceiptHandler>();
builder.Services.AddScoped<PreviewReceiptHandler>();
builder.Services.AddScoped<GetReceiptHandler>();
builder.Services.AddScoped<ListReceiptsHandler>();
builder.Services.AddScoped<CreateReceiptDraftHandler>();
builder.Services.AddScoped<PostgresImportStore>();
builder.Services.AddScoped<IImportFileStore>(sp => sp.GetRequiredService<PostgresImportStore>());
builder.Services.AddScoped<IImportStore>(sp => sp.GetRequiredService<PostgresImportStore>());
builder.Services.AddScoped<StageImportFileHandler>();
builder.Services.AddScoped<ListImportsHandler>();
builder.Services.AddScoped<GetImportHandler>();
builder.Services.AddScoped<ConfirmImportHandler>();
builder.Services.AddScoped<IFinancialReportReader, PostgresFinancialReportReader>();
builder.Services.AddScoped<GetFinancialReportHandler>();
builder.Services.AddScoped<ITransactionStore, PostgresTransactionStore>();
builder.Services.AddScoped<CreateTransactionDraftHandler>();
builder.Services.AddScoped<ReviseTransactionDraftHandler>();
builder.Services.AddScoped<ListTransactionsHandler>();
builder.Services.AddScoped<GetTransactionHandler>();
builder.Services.AddScoped<ILedgerPostingStore, PostgresLedgerPostingStore>();
builder.Services.AddScoped<PostTransactionHandler>();
builder.Services.AddScoped<ReverseTransactionHandler>();
builder.Services.AddScoped<GetFiscalYearHandler>();
builder.Services.AddScoped<CloseFiscalYearHandler>();
builder.Services.AddScoped<ReopenFiscalYearHandler>();
builder.Services.AddHttpClient<ITenantAccessVerifier, HttpTenantAccessVerifier>(client =>
    client.BaseAddress = new Uri(builder.Configuration["TenantManagement:BaseUrl"] ?? "http://localhost:5110/"));
builder.Services.AddProblemDetails(ApiProblems.Configure);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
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
app.MapImportWorkEndpoints();
app.MapReceiptWorkEndpoints();
app.MapReceiptEndpoints();
app.MapImportEndpoints();
app.MapFinancialReportEndpoints();
app.MapTransactionEndpoints();
app.MapLedgerPostingEndpoints();

var dataSource = app.Services.GetRequiredService<NpgsqlDataSource>();
if (app.Environment.IsDevelopment() || migrateLedger)
{
    // The existing base schema remains transitional. Ledger migrations have their own history.
    await using (var command = dataSource.CreateCommand(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "accounting-schema.sql"))))
        await command.ExecuteNonQueryAsync();
    await LedgerMigrationRunner.ApplyAsync(dataSource, Path.Combine(AppContext.BaseDirectory, "Migrations"));
}
else await LedgerMigrationRunner.VerifyAsync(dataSource);
if (migrateLedger) return;
await app.RunAsync();

public partial class Program { }
