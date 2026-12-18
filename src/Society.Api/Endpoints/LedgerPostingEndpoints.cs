using System.Globalization;
using Society.Application.Ledger;
using Society.Domain.Ledger;
using Society.Shared;

namespace Society.Api.Endpoints;

public sealed record ReverseRequest(DateOnly Date);

public static class LedgerPostingEndpoints
{
    private const string Base = "/api/v1/accounting/tenants/{tenantId:guid}";
    public static void MapLedgerPostingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Base + "/transactions/{id:guid}/post", (Guid tenantId, Guid id, HttpContext ctx,
            PostTransactionHandler handler, CancellationToken ct) => Handle(ctx, false, async version =>
        {
            await handler.HandleAsync(new(tenantId, id, version), Auth(ctx), ct);
            return Results.NoContent();
        })).RequireAuthorization();
        endpoints.MapPost(Base + "/transactions/{id:guid}/reverse", (Guid tenantId, Guid id, ReverseRequest input,
            HttpContext ctx, ReverseTransactionHandler handler, CancellationToken ct) => Handle(ctx, false, async version =>
        {
            await handler.HandleAsync(new(tenantId, id, version, input.Date), Auth(ctx), ct);
            return Results.NoContent();
        })).RequireAuthorization();
        endpoints.MapGet(Base + "/fiscal-years", async (Guid tenantId, DateOnly? date, HttpContext ctx,
            GetFiscalYearHandler handler, CancellationToken ct) =>
        {
            try
            {
                var year = await handler.HandleAsync(new(tenantId, date), Auth(ctx), ct);
                ctx.Response.Headers.CacheControl = "no-store";
                return year is null ? Results.NotFound() : Results.Ok(year);
            }
            catch (LedgerAccessException) { return Results.StatusCode(403); }
            catch (LedgerRuleException e) { return ApiProblems.BadRequest(e.Message); }
        }).RequireAuthorization();
        endpoints.MapPost(Base + "/fiscal-years/{start}/close", (Guid tenantId, DateOnly start, HttpContext ctx,
            CloseFiscalYearHandler handler, CancellationToken ct) => Handle(ctx, true, async version =>
        {
            await handler.HandleAsync(new(tenantId, start, version), Auth(ctx), ct);
            return Results.NoContent();
        })).RequireAuthorization();
        endpoints.MapPost(Base + "/fiscal-years/{start}/reopen", (Guid tenantId, DateOnly start, HttpContext ctx,
            ReopenFiscalYearHandler handler, CancellationToken ct) => Handle(ctx, true, async version =>
        {
            await handler.HandleAsync(new(tenantId, start, version), Auth(ctx), ct);
            return Results.NoContent();
        })).RequireAuthorization();
    }

    private static string Auth(HttpContext ctx) => ctx.Request.Headers.Authorization.ToString();

    private static async Task<IResult> Handle(HttpContext ctx, bool allowZero, Func<uint, Task<IResult>> operation)
    {
        var match = ctx.Request.Headers.IfMatch.ToString();
        if (string.IsNullOrEmpty(match)) return Results.Problem(statusCode: 428, title: "Precondition Required", detail: "Send the current version in If-Match.");
        if (match.Length < 3 || match[0] != '"' || match[^1] != '"' ||
            !uint.TryParse(match[1..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var version) || (!allowZero && version == 0))
            return ApiProblems.BadRequest("If-Match must contain the quoted current version.");
        try { return await operation(version); }
        catch (LedgerAccessException) { return Results.StatusCode(403); }
        catch (LedgerRuleException e) { return ApiProblems.BadRequest(e.Message); }
        catch (LedgerConflictException e) { return ApiProblems.Conflict(e.Message); }
    }
}
