using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Society.Application.Reporting;
using Society.Observability;
using Society.Shared;
using Society.Reporting.Api;

var builder = WebApplication.CreateBuilder(args);
builder.AddSocietyTelemetry("Society.Reporting.Api", web: true);
builder.Services.AddProblemDetails(ApiProblems.Configure);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddAuthentication("Bearer").AddJwtBearer("Bearer", o =>
{
    o.MapInboundClaims = false;
    o.Authority = builder.Configuration["Authentication:Authority"];
    o.Audience = builder.Configuration["Authentication:Audience"];
    o.RequireHttpsMetadata = builder.Configuration.GetValue("Authentication:RequireHttpsMetadata", true);
});
builder.Services.AddAuthorization();
builder.Services.AddHttpClient("accounting", c => c.BaseAddress = new Uri(
    builder.Configuration["Accounting:BaseUrl"] ?? "http://localhost:5100/"));
var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health/live", () => Results.Ok(new { status = "Healthy" }));
const string path = "/api/v1/reporting/tenants/{tenantId:guid}/reports/{kind}";
app.MapGet(path, async (Guid tenantId, string kind, DateOnly fiscalYearStart, DateOnly asOf,
    bool? comparePreviousYear, HttpContext context, IHttpClientFactory clients, CancellationToken ct) =>
    await Fetch(tenantId, kind, fiscalYearStart, asOf, comparePreviousYear ?? true, context, clients, ct))
    .RequireAuthorization();
app.MapGet(path + "/export", async (Guid tenantId, string kind, DateOnly fiscalYearStart, DateOnly asOf,
    bool? comparePreviousYear, string format, HttpContext context, IHttpClientFactory clients, CancellationToken ct) =>
{
    if (format is not ("pdf" or "xlsx")) return ApiProblems.BadRequest("Choose pdf or xlsx.");
    var (report, error) = await ReportClient.FetchAsync(tenantId, kind, fiscalYearStart, asOf,
        comparePreviousYear ?? true, context, clients, ct);
    if (error is not null) return error;
    var bytes = format == "pdf" ? ReportExports.Pdf(report!) : ReportExports.Excel(report!);
    context.Response.Headers.CacheControl = "no-store";
    return Results.File(bytes, format == "pdf" ? "application/pdf" :
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{kind}-{asOf:yyyy-MM-dd}.{format}");
}).RequireAuthorization();
app.Run();

static async Task<IResult> Fetch(Guid tenant, string kind, DateOnly start, DateOnly end, bool compare,
    HttpContext context, IHttpClientFactory clients, CancellationToken ct)
{
    var (report, error) = await ReportClient.FetchAsync(tenant, kind, start, end, compare, context, clients, ct);
    context.Response.Headers.CacheControl = "no-store";
    return error ?? Results.Ok(report);
}

public partial class Program { }
