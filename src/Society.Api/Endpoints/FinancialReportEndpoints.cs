using Society.Application.Profiles;
using Society.Application.Reporting;
using Society.Application.Ledger;
using Society.Shared;

namespace Society.Api.Endpoints;

public static class FinancialReportEndpoints
{
    public static void MapFinancialReportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/accounting/tenants/{tenantId:guid}/financial-reports/{kind}",
            async (Guid tenantId, string kind, DateOnly fiscalYearStart, DateOnly asOf,
                bool? comparePreviousYear, HttpContext context, ITenantAccessVerifier access,
                GetFinancialReportHandler handler, CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                if (await access.VerifyAsync(tenantId, context.Request.Headers.Authorization.ToString(), ct) is null)
                    return Results.StatusCode(403);
                var reportKind = kind switch
                {
                    "income-expense" => FinancialReportKind.IncomeExpense,
                    "balance-sheet" => FinancialReportKind.BalanceSheet,
                    _ => (FinancialReportKind?)null
                };
                if (reportKind is null) return Results.NotFound();
                try
                {
                    return Results.Ok(await handler.HandleAsync(new(tenantId, reportKind.Value, fiscalYearStart,
                        asOf, comparePreviousYear ?? true), ct));
                }
                catch (ArgumentException e) { return ApiProblems.BadRequest(e.Message); }
            }).RequireAuthorization();
    }
}
