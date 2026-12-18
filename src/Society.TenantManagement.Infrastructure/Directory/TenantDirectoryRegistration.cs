using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Society.TenantManagement.Application.Directory;

namespace Society.TenantManagement.Infrastructure.Directory;

public static class TenantDirectoryRegistration
{
    public static IServiceCollection AddTenantDirectory(this IServiceCollection services)
    {
        services.TryAddScoped<Society.TenantManagement.Infrastructure.Persistence.PostgresUnitOfWork>();
        services.AddScoped<Society.TenantManagement.Application.IUnitOfWork>(sp => sp.GetRequiredService<Society.TenantManagement.Infrastructure.Persistence.PostgresUnitOfWork>());
        services.AddScoped<ITenantDirectoryStore, PostgresTenantDirectoryStore>();
        services.AddScoped<TenantDirectoryService>();
        return services;
    }

    public static async Task InitializeTenantManagementAsync(NpgsqlDataSource dataSource, string schema, string? bootstrapSubject, CancellationToken ct)
    {
        await using (var command = dataSource.CreateCommand(schema)) await command.ExecuteNonQueryAsync(ct);
        if (string.IsNullOrWhiteSpace(bootstrapSubject)) return;
        await using var bootstrap = dataSource.CreateCommand("INSERT INTO product_admin_assignments(identity_subject) VALUES (@subject) ON CONFLICT DO NOTHING");
        bootstrap.Parameters.AddWithValue("subject", bootstrapSubject);
        await bootstrap.ExecuteNonQueryAsync(ct);
    }
}
