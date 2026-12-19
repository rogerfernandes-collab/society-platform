using Society.Application.Receipts;
using Society.Application.Ledger;
using Society.Domain.Ledger;
using Society.Domain.Receipts;
using Society.Shared;

namespace Society.Api.Endpoints;

public static class ReceiptEndpoints
{
    public static void MapReceiptEndpoints(this IEndpointRouteBuilder app)
    {
        const string path="/api/v1/accounting/tenants/{tenant:guid}/receipts";
        static string Subject(HttpContext c)=>c.User.FindFirst("sub")?.Value ?? "";
        static string Auth(HttpContext c)=>c.Request.Headers.Authorization.ToString();
        app.MapPost(path,async(Guid tenant,HttpContext ctx,StageReceiptHandler handler,CancellationToken ct)=>
        {
            var subject=Subject(ctx);
            if(string.IsNullOrWhiteSpace(subject)) return Results.StatusCode(403);
            if(ctx.Request.ContentLength is null or > 2200000 || !ctx.Request.HasFormContentType) return ApiProblems.BadRequest("Upload a file up to 2 MB.");
            var form=await ctx.Request.ReadFormAsync(ct); var file=form.Files.GetFile("file");
            if(file is null || file.Length>2097152) return ApiProblems.BadRequest("Upload a file up to 2 MB.");
            using var buffer=new MemoryStream(); await file.CopyToAsync(buffer,ct);
            return await Handle(async()=>Results.Accepted(value:new {id=await handler.HandleAsync(new(tenant,Path.GetFileName(file.FileName),file.ContentType,buffer.ToArray(),subject),Auth(ctx),ct)}));
        }).RequireAuthorization().DisableAntiforgery();
        app.MapGet(path,(Guid tenant,HttpContext ctx,ListReceiptsHandler handler,CancellationToken ct)=>Handle(async()=>
            Results.Ok(await handler.HandleAsync(new(tenant),Auth(ctx),Subject(ctx),ct)))).RequireAuthorization();
        app.MapGet(path+"/{id:guid}",(Guid tenant,Guid id,HttpContext ctx,GetReceiptHandler handler,CancellationToken ct)=>Handle(async()=>
        {
            ctx.Response.Headers.CacheControl="no-store";
            var result=await handler.HandleAsync(new(tenant,id),Auth(ctx),Subject(ctx),ct);
            return result is null?Results.NotFound():Results.Ok(result);
        })).RequireAuthorization();
        app.MapGet(path+"/{id:guid}/file",(Guid tenant,Guid id,HttpContext ctx,PreviewReceiptHandler handler,CancellationToken ct)=>Handle(async()=>
        {
            ctx.Response.Headers.CacheControl="no-store";
            ctx.Response.Headers["X-Content-Type-Options"]="nosniff";
            ctx.Response.Headers["Content-Security-Policy"]="sandbox";
            var file=await handler.HandleAsync(new(tenant,id),Auth(ctx),Subject(ctx),ct);
            if(file is null) return Results.NotFound();
            return Results.Bytes(file.Content,file.ContentType);
        })).RequireAuthorization();
        app.MapPost(path+"/{id:guid}/draft",(Guid tenant,Guid id,TransactionRequest input,HttpContext ctx,CreateReceiptDraftHandler handler,CancellationToken ct)=>Handle(async()=>
        {
            var kind=input.Kind?.ToUpperInvariant() switch {
                "INCOME"=>TransactionKind.Income,"EXPENSE"=>TransactionKind.Expense,"TRANSFER"=>TransactionKind.Transfer,
                _=>throw new ReceiptRuleException("Choose a transaction type.") };
            if(input.Allocations is null || input.Allocations.Any(a=>a is null)) throw new ReceiptRuleException("Invalid allocations.");
            var details=new CreateTransactionDraft(tenant,input.Date,kind,input.Amount,input.Description,input.SettlementAccountId,
                input.DestinationAccountId,input.Allocations.Select(a=>new AllocationInput(a.AccountId,a.Amount)).ToArray());
            var draft=await handler.HandleAsync(new(tenant,id,details),Auth(ctx),Subject(ctx),ct);
            return draft.HasValue?Results.Ok(new {id=draft}):Results.NotFound();
        })).RequireAuthorization();
    }
    private static async Task<IResult> Handle(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch(LedgerAccessException) { return Results.StatusCode(403); }
        catch(ReceiptRuleException e) { return ApiProblems.BadRequest(e.Message); }
        catch(LedgerRuleException e) { return ApiProblems.BadRequest(e.Message); }
    }
}
