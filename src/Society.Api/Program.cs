var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();

var app = builder.Build();

app.UseExceptionHandler();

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

app.Run();

public partial class Program { }
