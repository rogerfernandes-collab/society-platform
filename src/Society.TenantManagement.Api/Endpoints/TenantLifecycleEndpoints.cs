using System.Security.Claims;
using Society.TenantManagement.Application.Provisioning;

namespace Society.TenantManagement.Api.Endpoints;

public static class TenantLifecycleEndpoints
{
    public static void MapTenantLifecycleEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/admin/tenants/{tenantId:guid}").RequireAuthorization();
        group.MapPost("/disable", (Guid tenantId, ClaimsPrincipal user, IProductAdminAccess access, TenantLifecycleService service, CancellationToken ct) =>
            Change(tenantId, user, access, () => service.SetDisabledAsync(tenantId, true, ct), ct));
        group.MapPost("/reactivate", (Guid tenantId, ClaimsPrincipal user, IProductAdminAccess access, TenantLifecycleService service, CancellationToken ct) =>
            Change(tenantId, user, access, () => service.SetDisabledAsync(tenantId, false, ct), ct));
        group.MapPost("/retry-provisioning", (Guid tenantId, ClaimsPrincipal user, IProductAdminAccess access, TenantLifecycleService service, CancellationToken ct) =>
            Change(tenantId, user, access, () => service.RetryAsync(tenantId, ct), ct));
    }

    private static async Task<IResult> Change(Guid tenantId, ClaimsPrincipal user, IProductAdminAccess access, Func<Task<bool>> action, CancellationToken ct)
    {
        var subject = user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(subject)) return Results.Unauthorized();
        if (!await access.IsAllowedAsync(subject, ct)) return Results.Forbid();
        return await action() ? Results.NoContent() : Results.Conflict(new { message = "Tenant was not found or its current state does not allow this action." });
    }
}
