using Society.Application.Receipts;

namespace Society.Api.Endpoints;

public static class ReceiptWorkEndpoints
{
    public static void MapReceiptWorkEndpoints(this IEndpointRouteBuilder app)
    {
        const string path="/internal/receipts/{tenant:guid}/{id:guid}/{message:guid}";
        static bool Allowed(HttpContext ctx,IConfiguration config)=>!string.IsNullOrWhiteSpace(config["ReceiptWorker:ClientId"])
            && ctx.User.FindFirst("azp")?.Value==config["ReceiptWorker:ClientId"];
        app.MapGet(path,async(Guid tenant,Guid id,Guid message,HttpContext ctx,IConfiguration config,Society.Infrastructure.Receipts.PostgresReceiptStore store,CancellationToken ct)=>
        {
            if(!Allowed(ctx,config)) return Results.StatusCode(403);
            ctx.Response.Headers.CacheControl="no-store";
            var item=await store.GetBoundWorkAsync(tenant,id,message,ct); return item is null?Results.NotFound():Results.Ok(item);
        }).RequireAuthorization();
        app.MapPost(path+"/complete",async(Guid tenant,Guid id,Guid message,ReceiptCompletion result,HttpContext ctx,IConfiguration config,IReceiptWorkerStore store,CancellationToken ct)=>
        {
            if(!Allowed(ctx,config)) return Results.StatusCode(403);
            await store.CompleteAsync(tenant,id,message,result.Fields,result.Error,ct);
            return Results.NoContent();
        }).RequireAuthorization();
    }
    public sealed record ReceiptCompletion(ReceiptFields? Fields,string? Error);
}
