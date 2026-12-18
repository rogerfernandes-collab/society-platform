using Society.Observability;
using Society.Shared;
var builder = WebApplication.CreateBuilder(args);
builder.AddSocietyTelemetry("Society.Gateway", web: true);
builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));
builder.Services.AddProblemDetails(ApiProblems.Configure);
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddPolicy("spa", policy =>
    policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors("spa");
app.MapGet("/health/live", () => Results.Ok(new { status = "Healthy" }));
app.MapReverseProxy();
await app.RunAsync();
