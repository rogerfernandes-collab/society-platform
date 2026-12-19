using System.Net.Http.Headers;
using Society.Observability;
using Society.Shared;
using Society.Import.Api;
using Microsoft.AspNetCore.SignalR;

var builder = WebApplication.CreateBuilder(args);
builder.AddSocietyTelemetry("Society.Import.Api",web:true);
builder.Services.AddProblemDetails(ApiProblems.Configure);
builder.Services.AddAuthentication("Bearer").AddJwtBearer("Bearer",o =>
{
    o.MapInboundClaims=false;
    o.Authority=builder.Configuration["Authentication:Authority"];
    o.Audience=builder.Configuration["Authentication:Audience"];
    o.RequireHttpsMetadata=builder.Configuration.GetValue("Authentication:RequireHttpsMetadata",true);
    o.Events = new() { OnMessageReceived = ctx =>
    {
        if (ctx.HttpContext.Request.Path.StartsWithSegments("/hubs/import")
            && ctx.Request.Query.TryGetValue("access_token",out var token)) ctx.Token=token;
        return Task.CompletedTask;
    }};
});
builder.Services.AddAuthorization();
builder.Services.AddSignalR();
builder.Services.AddHttpClient("accounting", c => c.BaseAddress=new Uri(builder.Configuration["Accounting:BaseUrl"] ?? "http://localhost:5100/"));
builder.Services.AddHttpClient("identity");
builder.Services.AddHostedService<ImportConsumer>();
var app=builder.Build();
app.UseExceptionHandler(); app.UseAuthentication(); app.UseAuthorization();
app.MapGet("/health/live",()=>Results.Ok(new {status="Healthy"}));
app.MapHub<ImportHub>("/hubs/import").RequireAuthorization();
app.MapMethods("/api/v1/import/tenants/{tenant:guid}/batches/{**rest}",["GET","POST"], Proxy).RequireAuthorization();
app.MapMethods("/api/v1/import/tenants/{tenant:guid}/batches",["GET","POST"], Proxy).RequireAuthorization();
app.Run();

static async Task<IResult> Proxy(Guid tenant, string? rest, HttpContext ctx, IHttpClientFactory factory, CancellationToken ct)
{
    if (ctx.Request.ContentLength > 2200000) return Results.StatusCode(413);
    var suffix=string.IsNullOrEmpty(rest)?"":"/"+string.Join("/",rest.Split('/').Select(Uri.EscapeDataString));
    using var request=new HttpRequestMessage(new HttpMethod(ctx.Request.Method),
        $"api/v1/import/tenants/{tenant}/batches{suffix}{ctx.Request.QueryString}");
    if (ctx.Request.Headers.Authorization.Count>0)
        request.Headers.TryAddWithoutValidation("Authorization",ctx.Request.Headers.Authorization.ToString());
    if (ctx.Request.ContentLength>0)
    {
        request.Content=new StreamContent(ctx.Request.Body);
        request.Content.Headers.ContentLength=ctx.Request.ContentLength;
        if (ctx.Request.ContentType is string type) request.Content.Headers.TryAddWithoutValidation("Content-Type",type);
    }
    using var client=factory.CreateClient("accounting");
    try
    {
        using var response=await client.SendAsync(request,ct);
        var bytes=await response.Content.ReadAsByteArrayAsync(ct);
        ctx.Response.Headers.CacheControl="no-store";
        if (response.Content.Headers.ContentDisposition is { } disposition) ctx.Response.Headers.ContentDisposition=disposition.ToString();
        return new ProxyResult(bytes,response.Content.Headers.ContentType?.ToString(),(int)response.StatusCode);
    }
    catch (HttpRequestException) { return Results.Problem(statusCode:502,title:"Accounting service unavailable"); }
}
public partial class Program { }
public sealed record ProxyResult(byte[] Bytes,string? ContentType,int StatusCode) : IResult
{
    public async Task ExecuteAsync(HttpContext context)
    {
        context.Response.StatusCode=StatusCode;
        if (ContentType is not null) context.Response.ContentType=ContentType;
        await context.Response.Body.WriteAsync(Bytes,context.RequestAborted);
    }
}
