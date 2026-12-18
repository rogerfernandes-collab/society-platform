using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Society.Api.Endpoints;
using Society.Application.Profiles;
using Society.Domain.Profiles;
using Society.Infrastructure.Profiles;
using Society.TenantManagement.Api.Endpoints;
using Society.TenantManagement.Application.Provisioning;
using Society.TenantManagement.Infrastructure.Provisioning;
using Xunit;
using static Society.TenantManagement.Tests.Infrastructure.PostgresBaselineTests;

namespace Society.TenantManagement.Tests.Infrastructure;

public sealed class P0HttpIntegrationTests
{
    private sealed class TestTenantAccess : ITenantAccessVerifier
    {
        public Task<TenantPermission?> VerifyAsync(Guid tenantId, string authorization, CancellationToken ct) =>
            Task.FromResult<TenantPermission?>(new(true));
    }

    private sealed class TestProductAdmin : IProductAdminAccess
    {
        public Task<bool> IsAllowedAsync(string subject, CancellationToken ct) => Task.FromResult(true);
    }

    private sealed class TestAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity([new Claim("sub", "integration-test")], "test");
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), "test")));
        }
    }

    private static async Task<WebApplication> StartAsync(Sandbox db)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "IntegrationTest" });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(db.Data);
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, TestAuth>("test", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddProblemDetails();
        builder.Services.AddScoped<ITenantProfileStore, PostgresTenantProfileStore>();
        builder.Services.AddScoped<ITenantAccessVerifier, TestTenantAccess>();
        builder.Services.AddScoped<Society.Infrastructure.Persistence.PostgresUnitOfWork>();
        builder.Services.AddScoped<Society.Application.IUnitOfWork>(sp => sp.GetRequiredService<Society.Infrastructure.Persistence.PostgresUnitOfWork>());
        builder.Services.AddScoped<TenantProfileService>();
        builder.Services.AddTenantProvisioning();
        builder.Services.RemoveAll<IHostedService>();
        builder.Services.RemoveAll<IProductAdminAccess>();
        builder.Services.AddSingleton<IProductAdminAccess, TestProductAdmin>();
        var app = builder.Build();
        app.UseStatusCodePages();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapTenantProfileEndpoints();
        app.MapTenantLifecycleEndpoints();
        await app.StartAsync();
        return app;
    }

    private static async Task<uint> SeedAsync(Sandbox db, Guid id, bool profile)
    {
        await using var cmd = db.Data.CreateCommand(profile
            ? "INSERT INTO tenant_profiles(tenant_id,display_name,entity_type) VALUES (@id,'Original','trust') RETURNING xmin"
            : "INSERT INTO tenants VALUES (@id,2,2) RETURNING xmin");
        cmd.Parameters.AddWithValue("id", id);
        return (uint)(await cmd.ExecuteScalarAsync())!;
    }

    [PostgresFact]
    public async Task Profile_put_simultaneous_versions_returns_200_and_409()
    {
        await using var db = await Sandbox.CreateAsync();
        var id = Guid.NewGuid();
        var version = await SeedAsync(db, id, true);
        await using var app = await StartAsync(db);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        ProfileUpdate Input(string name) => new(name, "trust", [], [],
            [new("maharashtra-public-trust", "123", "Authority", new DateOnly(2025, 1, 1))], version);
        var responses = await Task.WhenAll(
            client.PutAsJsonAsync($"/api/v1/accounting/tenants/{id}/profile", Input("First")),
            client.PutAsJsonAsync($"/api/v1/accounting/tenants/{id}/profile", Input("Second")));
        try
        {
            Assert.Single(responses.Where(r => r.StatusCode == HttpStatusCode.OK));
            Assert.Single(responses.Where(r => r.StatusCode == HttpStatusCode.Conflict));
            var conflict = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
            Assert.Equal("application/problem+json", conflict.Content.Headers.ContentType?.MediaType);
            var problem = await conflict.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>();
            Assert.Equal(409, problem?.Status);
            await using var count = db.Data.CreateCommand("SELECT count(*) FROM tenant_registrations WHERE tenant_id=@id");
            count.Parameters.AddWithValue("id", id);
            Assert.Equal(1L, await count.ExecuteScalarAsync());
        }
        finally { foreach (var response in responses) response.Dispose(); }
    }

    [PostgresFact]
    public async Task Invalid_lifecycle_version_returns_problem_details()
    {
        await using var db = await Sandbox.CreateAsync();
        await using var app = await StartAsync(db);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/tenants/{Guid.NewGuid()}/disable");
        request.Headers.TryAddWithoutValidation("If-Match", "invalid");
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>();
        Assert.Equal(400, problem?.Status);
    }

    [PostgresFact]
    public async Task Tenant_disable_simultaneous_versions_returns_200_and_409()
    {
        await using var db = await Sandbox.CreateAsync();
        var id = Guid.NewGuid();
        var version = await SeedAsync(db, id, false);
        await using var app = await StartAsync(db);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        async Task<HttpResponseMessage> Disable()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/tenants/{id}/disable");
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
            return await client.SendAsync(request);
        }
        var responses = await Task.WhenAll(Disable(), Disable());
        try
        {
            Assert.Single(responses.Where(r => r.StatusCode == HttpStatusCode.OK));
            Assert.Single(responses.Where(r => r.StatusCode == HttpStatusCode.Conflict));
        }
        finally { foreach (var response in responses) response.Dispose(); }
    }

    [PostgresFact]
    public async Task Profile_save_failure_after_child_write_rolls_back_all_tables()
    {
        await using var db = await Sandbox.CreateAsync();
        var id = Guid.NewGuid();
        var version = await SeedAsync(db, id, true);
        var store = new PostgresTenantProfileStore(db.Data);
        var profile = TenantProfile.Restore(id, "Changed", "trust", [],
            [new("primary", "Contact", null, null)],
            [new("unknown-type", "123", "Authority", new DateOnly(2025, 1, 1))], version);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(profile, default));
        await using var check = db.Data.CreateCommand("""
            SELECT display_name, xmin, (SELECT count(*) FROM tenant_contacts WHERE tenant_id=@id),
                (SELECT count(*) FROM tenant_registrations WHERE tenant_id=@id)
            FROM tenant_profiles WHERE tenant_id=@id
            """);
        check.Parameters.AddWithValue("id", id);
        await using var reader = await check.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("Original", reader.GetString(0));
        Assert.Equal(version, reader.GetFieldValue<uint>(1));
        Assert.Equal(0L, reader.GetInt64(2));
        Assert.Equal(0L, reader.GetInt64(3));
    }
}
