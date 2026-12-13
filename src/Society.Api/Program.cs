var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services
    .AddAuthentication("Bearer")
    .AddJwtBearer("Bearer", options =>
    {
        options.Authority = builder.Configuration["Authentication:Authority"];
        options.Audience = builder.Configuration["Authentication:Audience"];
        options.RequireHttpsMetadata = builder.Configuration.GetValue(
            "Authentication:RequireHttpsMetadata",
            true);
    });
builder.Services.AddAuthorization();

var app = builder.Build();

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health/live", () => Results.Ok(new { status = "Healthy" }))
    .WithName("Liveness");

app.MapGet("/health/ready", () => Results.Ok(new { status = "Ready" }))
    .WithName("Readiness");

app.MapGet("/api/v1", () => Results.Ok(new
{
    name = "Society Platform API",
    version = "v1",
    status = "Scaffolded"
}));

app.MapGet("/api/v1/auth/me", (HttpContext context) =>
    {
        context.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new
        {
            subject = context.User.FindFirst("sub")?.Value,
            username = context.User.FindFirst("preferred_username")?.Value,
            issuer = context.User.FindFirst("iss")?.Value
        });
    })
    .RequireAuthorization()
    .WithName("CurrentAuthenticatedPrincipal");

app.Run();

public partial class Program { }
