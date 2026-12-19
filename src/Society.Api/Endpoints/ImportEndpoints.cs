using Society.Application.Imports;
using Society.Application.ChartOfAccounts;
using Society.Application.Ledger;
using Society.Domain.Imports;
using Society.Shared;
using Society.Infrastructure.Imports;

namespace Society.Api.Endpoints;

public static class ImportEndpoints
{
    public static void MapImportEndpoints(this IEndpointRouteBuilder app)
    {
        const string path = "/api/v1/import/tenants/{tenantId:guid}/batches";
        app.MapGet(path + "/template.xlsx", async (Guid tenantId, HttpContext ctx, ChartService charts, CancellationToken ct) =>
        {
            var result = await charts.GetAsync(tenantId, ctx.Request.Headers.Authorization.ToString(), ct);
            if (result.Result != ChartResult.Success || result.Chart is null) return Results.StatusCode(403);
            ctx.Response.Headers.CacheControl = "no-store";
            return Results.File(ImportTemplateWorkbook.Create(result.Chart.Accounts),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "transaction-import-template.xlsx");
        }).RequireAuthorization();
        app.MapGet(path, (Guid tenantId, HttpContext ctx, ListImportsHandler handler, CancellationToken ct) =>
            Handle(async () =>
            {
                ctx.Response.Headers.CacheControl="no-store";
                return Results.Ok(await handler.HandleAsync(new(tenantId),ctx.Request.Headers.Authorization.ToString(),ct));
            })).RequireAuthorization();
        app.MapPost(path, async (Guid tenantId, HttpContext ctx, StageImportFileHandler handler, CancellationToken ct) =>
        {
            if (ctx.Request.ContentLength is null or > 2200000)
                return ApiProblems.BadRequest("Upload a file up to 2 MB.");
            if (!ctx.Request.HasFormContentType) return ApiProblems.BadRequest("A file is required.");
            var form = await ctx.Request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            if (file is null || file.Length > ImportFileParser.MaxBytes) return ApiProblems.BadRequest("Upload a file up to 2 MB.");
            ImportControlTotals? totals = null;
            if (form.TryGetValue("controls",out var controls) && !string.IsNullOrWhiteSpace(controls.ToString()))
            {
                try { totals = System.Text.Json.JsonSerializer.Deserialize<ImportControlTotals>(controls.ToString(),
                    new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)); }
                catch (System.Text.Json.JsonException) { return ApiProblems.BadRequest("Invalid control totals."); }
            }
            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer,ct);
            return await Handle(async () =>
            {
                var id = await handler.HandleAsync(new(tenantId,Path.GetFileName(file.FileName),file.ContentType,buffer.ToArray(),totals),
                    ctx.Request.Headers.Authorization.ToString(),ct);
                return Results.Accepted($"/api/v1/import/tenants/{tenantId}/batches/{id}",new { id });
            });
        }).RequireAuthorization().DisableAntiforgery();
        app.MapGet(path + "/{batchId:guid}", (Guid tenantId, Guid batchId, HttpContext ctx, GetImportHandler handler, CancellationToken ct) =>
            Handle(async () =>
            {
                ctx.Response.Headers.CacheControl = "no-store";
                var result = await handler.HandleAsync(new(tenantId,batchId),ctx.Request.Headers.Authorization.ToString(),ct);
                return result is null ? Results.NotFound() : Results.Ok(result);
            })).RequireAuthorization();
        app.MapPost(path + "/{batchId:guid}/confirm", (Guid tenantId, Guid batchId, HttpContext ctx, ConfirmImportHandler handler, CancellationToken ct) =>
            Handle(async () =>
            {
                var result = await handler.HandleAsync(new(tenantId,batchId),ctx.Request.Headers.Authorization.ToString(),ct);
                return result is null ? Results.NotFound() : Results.Ok(result);
            })).RequireAuthorization();
        app.MapGet(path + "/{batchId:guid}/errors", (Guid tenantId, Guid batchId, HttpContext ctx, GetImportHandler handler, CancellationToken ct) =>
            Handle(async () =>
            {
                var result = await handler.HandleAsync(new(tenantId,batchId),ctx.Request.Headers.Authorization.ToString(),ct);
                if (result is null) return Results.NotFound();
                static string Escape(string value)
                {
                    // Prefix spreadsheet formula markers before CSV quoting.
                    if (value.Length > 0 && ("'\t\r\n".Contains(value[0]) ||
                        "=+-@".Contains(value.TrimStart().FirstOrDefault())))
                        value = "'" + value;
                    return "\"" + value.Replace("\"","\"\"") + "\"";
                }
                var csv = "date,type,amount,description,settlementAccountId,destinationAccountId,allocations,error\r\n" +
                    string.Join("\r\n",result.Rows.Where(r=>r.Status == Society.Domain.Imports.ImportRowStatus.Invalid)
                    .Select(r=>string.Join(",",(r.SourceCells ?? Array.Empty<string>()).Concat(
                        Enumerable.Repeat("",7).Skip((r.SourceCells ?? Array.Empty<string>()).Count))
                        .Append(r.Error ?? "").Select(Escape))));
                ctx.Response.Headers.CacheControl = "no-store";
                return Results.File(System.Text.Encoding.UTF8.GetBytes(csv),"text/csv","import-errors.csv");
            })).RequireAuthorization();
    }
    private static async Task<IResult> Handle(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (LedgerAccessException) { return Results.StatusCode(403); }
        catch (ImportRuleException e) { return ApiProblems.BadRequest(e.Message); }
    }
}
