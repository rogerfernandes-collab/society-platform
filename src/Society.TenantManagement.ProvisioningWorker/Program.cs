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
var connectionString = builder.Configuration.GetConnectionString("TenantManagement")
    ?? throw new InvalidOperationException("TenantManagement connection string is required.");
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddProvisioningProcessing();
builder.Services.AddHostedService<ProvisioningMessageConsumer>();
await builder.Build().RunAsync();
