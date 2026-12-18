using Society.Application.OpeningBalances;

namespace Society.Api.Endpoints;

public static class OpeningBalanceEndpoints
{
    private static IResult Failure(OpeningResult result) => result switch
    {
        OpeningResult.Forbidden => Results.StatusCode(StatusCodes.Status403Forbidden),
        OpeningResult.NotFound => Results.NotFound(),
        OpeningResult.Conflict => Results.Conflict(new { message = "Opening balances already posted or financial-year settings changed. Reload to review." }),
        _ => Results.BadRequest(new { message = "Use eligible balance-sheet accounts with balanced amounts at the tenant precision, or confirm zero balances." })
    };

    public static void MapOpeningBalanceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        const string path = "/api/v1/accounting/tenants/{tenantId:guid}/opening-balances";
        endpoints.MapGet(path, async (Guid tenantId, HttpContext ctx, OpeningBalanceService service, CancellationToken ct) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            var result = await service.GetAsync(tenantId,ctx.Request.Headers.Authorization.ToString(),ct);
            return result.Result == OpeningResult.Success ? Results.Ok(result.View) : Failure(result.Result);
        }).RequireAuthorization();
        endpoints.MapPost(path, async (Guid tenantId, OpeningRequest input, HttpContext ctx, OpeningBalanceService service, CancellationToken ct) =>
        {
            var result = await service.PostAsync(tenantId,ctx.Request.Headers.Authorization.ToString(),input,ct);
            return result.Result == OpeningResult.Success ? Results.Ok(result.Journal) : Failure(result.Result);
        }).RequireAuthorization();
    }
}
