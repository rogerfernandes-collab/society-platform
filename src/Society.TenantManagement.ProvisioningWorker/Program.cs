using Society.Observability;
using Society.TenantManagement.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Society.TenantManagement.Infrastructure.Provisioning;
using Society.TenantManagement.ProvisioningWorker;

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});
builder.AddSocietyTelemetry("Society.TenantManagement.ProvisioningWorker", web: false);
var connectionString = builder.Configuration.GetConnectionString("TenantManagement")
    ?? throw new InvalidOperationException("TenantManagement connection string is required.");
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddProvisioningProcessing();
builder.Services.AddSingleton<InitialPasswordProtector>();
builder.Services.AddHttpClient<KeycloakIdentityProvisioner>(client => client.Timeout = TimeSpan.FromSeconds(15)).RemoveAllLoggers();
builder.Services.AddHostedService<ProvisioningMessageConsumer>();
builder.Services.AddHostedService<IdentityProvisioningConsumer>();
await builder.Build().RunAsync();
