using System.Net.Http.Headers;
using System.Text.Json;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Society.TenantManagement.Application.Provisioning;

namespace Society.TenantManagement.Infrastructure.Provisioning;

public static class ProvisioningServices
{
    public static IServiceCollection AddTenantProvisioning(this IServiceCollection services)
    {
        services.TryAddScoped<Society.TenantManagement.Infrastructure.Persistence.PostgresUnitOfWork>();
        services.AddScoped<Society.TenantManagement.Application.IUnitOfWork>(sp => sp.GetRequiredService<Society.TenantManagement.Infrastructure.Persistence.PostgresUnitOfWork>());
        services.AddScoped<IProvisioningStore, PostgresProvisioningStore>();
        services.AddScoped<IProductAdminAccess, PostgresProductAdminAccess>();
        services.AddScoped<TenantLifecycleService>();
        services.AddHostedService<ProvisioningOutboxPublisher>();
        return services;
    }

    public static IServiceCollection AddProvisioningProcessing(this IServiceCollection services)
    {
        services.TryAddScoped<Society.TenantManagement.Infrastructure.Persistence.PostgresUnitOfWork>();
        services.AddScoped<Society.TenantManagement.Application.IUnitOfWork>(sp => sp.GetRequiredService<Society.TenantManagement.Infrastructure.Persistence.PostgresUnitOfWork>());
        services.AddScoped<IProvisioningStore, PostgresProvisioningStore>();
        services.AddScoped<TenantProvisioningService>();
        services.AddHttpClient<IAccountingTenantProvisioner, AccountingTenantProvisioner>(client =>
            client.Timeout = TimeSpan.FromSeconds(15));
        return services;
    }
}

internal sealed class PostgresProductAdminAccess(NpgsqlDataSource dataSource) : IProductAdminAccess
{
    public async Task<bool> IsAllowedAsync(string subject, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand("SELECT EXISTS(SELECT 1 FROM product_admin_assignments WHERE identity_subject=@subject AND is_enabled)");
        command.Parameters.AddWithValue("subject", subject);
        return (bool)(await command.ExecuteScalarAsync(ct) ?? false);
    }
}

internal sealed class AccountingTenantProvisioner(HttpClient http, Microsoft.Extensions.Configuration.IConfiguration config) : IAccountingTenantProvisioner
{
    public async Task ProvisionAsync(Guid messageId, Guid tenantId, string name, string entityType, CancellationToken ct)
    {
        var tokenUrl = config["Provisioning:TokenUrl"] ?? throw new InvalidOperationException("Provisioning token URL is required.");
        var clientId = config["Provisioning:ClientId"] ?? throw new InvalidOperationException("Provisioning client ID is required.");
        var secret = config["Provisioning:ClientSecret"] ?? throw new InvalidOperationException("Provisioning client secret is required.");
        var baseUrl = config["Provisioning:AccountingUrl"] ?? throw new InvalidOperationException("Accounting URL is required.");
        using var tokenResponse = await http.PostAsync(tokenUrl, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials", ["client_id"] = clientId, ["client_secret"] = secret
        }), ct);
        tokenResponse.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync(ct));
        var token = json.RootElement.GetProperty("access_token").GetString() ?? throw new InvalidOperationException("Missing service token.");
        using var request = new HttpRequestMessage(HttpMethod.Put, new Uri(new Uri(baseUrl), $"internal/tenants/{tenantId}/provision"));
        request.Content = JsonContent.Create(new { messageId, name, entityType });
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }
}
