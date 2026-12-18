using System.Globalization;
using System.Text.Json.Serialization;
using Society.Application.Ledger;
using Society.Domain.Ledger;
using Society.Shared;

namespace Society.Api.Endpoints;

public sealed record AllocationRequest(Guid AccountId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] decimal Amount);
public sealed record TransactionRequest(DateOnly Date, string? Kind,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] decimal Amount,
    string? Description, Guid SettlementAccountId, Guid? DestinationAccountId, IReadOnlyList<AllocationRequest>? Allocations);

public static class TransactionEndpoints
{
    private const string Path = "/api/v1/accounting/tenants/{tenantId:guid}/transactions";

    public static void MapTransactionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Path, (Guid tenantId, TransactionRequest input, HttpContext context,
            CreateTransactionDraftHandler handler, CancellationToken ct) => Handle(async () =>
        {
            var id = await handler.HandleAsync(Command(tenantId, input), Authorization(context), ct);
            return Results.Created($"/api/v1/accounting/tenants/{tenantId}/transactions/{id}", new { id });
        })).RequireAuthorization();

        endpoints.MapGet(Path, (Guid tenantId, DateOnly? from, DateOnly? to, TransactionKind? kind,
            TransactionStatus? status, int? offset, int? limit, HttpContext context, ListTransactionsHandler handler,
            CancellationToken ct) => Handle(async () =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await handler.HandleAsync(new(tenantId, from, to, kind, status, offset ?? 0, limit ?? 50), Authorization(context), ct));
        })).RequireAuthorization();

        endpoints.MapGet(Path + "/{id:guid}", (Guid tenantId, Guid id, HttpContext context,
            GetTransactionHandler handler, CancellationToken ct) => Handle(async () =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var result = await handler.HandleAsync(tenantId, id, Authorization(context), ct);
            if (result is null) return Results.NotFound();
            context.Response.Headers.ETag = $"\"{result.Summary.Version}\"";
            return Results.Ok(result);
        })).RequireAuthorization();

        endpoints.MapPut(Path + "/{id:guid}", (Guid tenantId, Guid id, TransactionRequest input, HttpContext context,
            ReviseTransactionDraftHandler handler, CancellationToken ct) => Handle(async () =>
        {
            var match = context.Request.Headers.IfMatch.ToString();
            if (string.IsNullOrEmpty(match)) return Results.Problem(statusCode: 428, title: "Precondition Required", detail: "Send the draft version in If-Match.");
            if (match.Length < 3 || match[0] != '"' || match[^1] != '"' ||
                !uint.TryParse(match[1..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version == 0)
                return ApiProblems.BadRequest("If-Match must contain the quoted draft version.");
            await handler.HandleAsync(new(id, version, Command(tenantId, input)), Authorization(context), ct);
            return Results.NoContent();
        })).RequireAuthorization();
    }

    private static string Authorization(HttpContext context) => context.Request.Headers.Authorization.ToString();

    private static CreateTransactionDraft Command(Guid tenant, TransactionRequest input)
    {
        var kind = input.Kind?.ToUpperInvariant() switch
        {
            "INCOME" => TransactionKind.Income, "EXPENSE" => TransactionKind.Expense,
            "TRANSFER" => TransactionKind.Transfer, _ => throw new LedgerRuleException("Choose income, expense or transfer.")
        };
        if (input.Allocations is null || input.Allocations.Any(a => a is null))
            throw new LedgerRuleException("Provide allocations, or an empty list for a transfer.");
        return new(tenant, input.Date, kind, input.Amount, input.Description, input.SettlementAccountId,
            input.DestinationAccountId, input.Allocations.Select(a => new AllocationInput(a.AccountId, a.Amount)).ToArray());
    }

    private static async Task<IResult> Handle(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (LedgerAccessException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (LedgerRuleException error) { return ApiProblems.BadRequest(error.Message); }
        catch (LedgerConflictException error) { return ApiProblems.Conflict(error.Message); }
    }
}
