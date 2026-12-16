using Society.Application.AccountingSettings;

namespace Society.Api.Endpoints;

public static class AccountingSettingsEndpoints
{
    public static void MapAccountingSettingsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var path = "/api/v1/accounting/tenants/{tenantId:guid}/settings";
        endpoints.MapGet(path, async (Guid tenantId, HttpContext context, AccountingSettingsService service, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var result = await service.GetAsync(tenantId, context.Request.Headers.Authorization.ToString(), ct);
            return result.Result switch
            {
                SettingsResult.Success => Results.Ok(result.Settings),
                SettingsResult.Forbidden => Results.Forbid(),
                _ => Results.NotFound()
            };
        }).RequireAuthorization();

        endpoints.MapPut(path, async (Guid tenantId, AccountingSettingsUpdate input, HttpContext context, AccountingSettingsService service, CancellationToken ct) =>
        {
            var result = await service.SaveAsync(tenantId, context.Request.Headers.Authorization.ToString(), input, ct);
            return result.Result switch
            {
                SettingsResult.Success => Results.Ok(result.Settings),
                SettingsResult.Forbidden => Results.Forbid(),
                SettingsResult.NotFound => Results.NotFound(),
                SettingsResult.Locked => Results.Conflict(new { message = "Financial-year dates are locked." }),
                SettingsResult.Conflict => Results.Conflict(new { message = "Settings changed. Reload and try again." }),
                _ => Results.ValidationProblem(new Dictionary<string, string[]> { ["settings"] = ["Choose a valid annual start date and precision of 2 or 4."] })
            };
        }).RequireAuthorization();
    }
}
