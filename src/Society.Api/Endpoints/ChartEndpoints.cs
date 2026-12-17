using Society.Application.ChartOfAccounts;

namespace Society.Api.Endpoints;

public sealed record ChartDefaultInput(Guid? AccountId);

public static class ChartEndpoints
{
    private static IResult Failure(ChartResult result) => result switch
    {
        ChartResult.Forbidden => Results.StatusCode(StatusCodes.Status403Forbidden),
        ChartResult.NotFound => Results.NotFound(),
        ChartResult.Conflict => Results.Conflict(new { message = "Account is protected, in use as a default, duplicated, or changed. Reload and review." }),
        _ => Results.BadRequest(new { message = "Invalid account classification, report group or transaction default." })
    };

    public static void MapChartEndpoints(this IEndpointRouteBuilder endpoints)
    {
        const string path = "/api/v1/accounting/tenants/{tenantId:guid}/chart";
        endpoints.MapGet(path, async (Guid tenantId, HttpContext ctx, ChartService service, CancellationToken ct) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            var result = await service.GetAsync(tenantId, ctx.Request.Headers.Authorization.ToString(), ct);
            return result.Result == ChartResult.Success ? Results.Ok(result.Chart) : Failure(result.Result);
        }).RequireAuthorization();

        endpoints.MapPost(path + "/accounts", async (Guid tenantId, AccountInput input, HttpContext ctx, ChartService service, CancellationToken ct) =>
        {
            var result = await service.SaveAsync(tenantId, null, ctx.Request.Headers.Authorization.ToString(), input, ct);
            return result.Result == ChartResult.Success ? Results.Ok(result.Account) : Failure(result.Result);
        }).RequireAuthorization();

        endpoints.MapPut(path + "/accounts/{id:guid}", async (Guid tenantId, Guid id, AccountInput input, HttpContext ctx, ChartService service, CancellationToken ct) =>
        {
            var result = await service.SaveAsync(tenantId, id, ctx.Request.Headers.Authorization.ToString(), input, ct);
            return result.Result == ChartResult.Success ? Results.Ok(result.Account) : Failure(result.Result);
        }).RequireAuthorization();

        endpoints.MapDelete(path + "/accounts/{id:guid}", async (Guid tenantId, Guid id, long version, HttpContext ctx, ChartService service, CancellationToken ct) =>
        {
            var result = await service.DeleteAsync(tenantId, id, ctx.Request.Headers.Authorization.ToString(), version, ct);
            return result == ChartResult.Success ? Results.NoContent() : Failure(result);
        }).RequireAuthorization();

        endpoints.MapPut(path + "/defaults/{type}/{role}", async (Guid tenantId, string type, string role, ChartDefaultInput input, HttpContext ctx, ChartService service, CancellationToken ct) =>
        {
            var result = await service.SaveDefaultAsync(tenantId, type, role, ctx.Request.Headers.Authorization.ToString(), input.AccountId, ct);
            return result == ChartResult.Success ? Results.NoContent() : Failure(result);
        }).RequireAuthorization();
    }
}
