using Society.Observability;
using Society.ReceiptWorker;

var builder=WebApplication.CreateBuilder(args);
builder.AddSocietyTelemetry("Society.ReceiptWorker",web:true);
builder.Services.AddHttpClient("accounting",c=>c.BaseAddress=new Uri(builder.Configuration["Accounting:BaseUrl"] ?? "http://localhost:5100/"));
builder.Services.AddHttpClient("identity");
builder.Services.AddHttpClient("ollama",c=> { c.BaseAddress=new Uri(builder.Configuration["Ollama:BaseUrl"] ?? "http://localhost:11434/"); c.Timeout=TimeSpan.FromMinutes(3); });
builder.Services.AddSingleton<Society.Application.Receipts.IReceiptExtractor,OllamaReceiptExtractor>();
builder.Services.AddHostedService<ReceiptConsumer>();
var app=builder.Build();
app.MapGet("/health/live",()=>Results.Ok(new { status="Healthy" }));
app.Run();
