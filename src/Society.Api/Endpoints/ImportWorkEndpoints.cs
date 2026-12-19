using Society.Application.Imports;

namespace Society.Api.Endpoints;

public static class ImportWorkEndpoints
{
    public static void MapImportWorkEndpoints(this IEndpointRouteBuilder app)
    {
        const string path="/internal/import/{tenant:guid}/{batch:guid}/{message:guid}";
        static bool Allowed(HttpContext ctx, IConfiguration config) =>
            !string.IsNullOrWhiteSpace(config["ImportWorker:ClientId"]) &&
            ctx.User.FindFirst("azp")?.Value == config["ImportWorker:ClientId"];
        app.MapGet(path, async (Guid tenant, Guid batch, Guid message, HttpContext ctx, IConfiguration config,
            IImportFileStore store, CancellationToken ct) =>
        {
            if (!Allowed(ctx,config)) return Results.StatusCode(403);
            ctx.Response.Headers.CacheControl="no-store";
            var item=await store.GetWorkAsync(tenant,batch,ct);
            return item is null ? Results.NotFound() : Results.Ok(item);
        }).RequireAuthorization();
        app.MapPost(path+"/complete", async (Guid tenant, Guid batch, Guid message, ImportStagingResult result,
            HttpContext ctx, IConfiguration config, IImportFileStore store, CancellationToken ct) =>
        {
            if (!Allowed(ctx,config)) return Results.StatusCode(403);
            await store.CompleteWorkAsync(tenant,batch,message,result,ct);
            return Results.NoContent();
        }).RequireAuthorization();
    }
}
