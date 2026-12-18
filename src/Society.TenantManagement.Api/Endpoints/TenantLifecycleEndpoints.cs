using Society.Shared;
using System.Security.Claims;
using Society.TenantManagement.Application.Provisioning;

namespace Society.TenantManagement.Api.Endpoints;

public static class TenantLifecycleEndpoints
{
    public static void MapTenantLifecycleEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/admin/tenants/{tenantId:guid}").RequireAuthorization();
        group.MapPost("/disable", (Guid tenantId, HttpContext ctx, IProductAdminAccess access, TenantLifecycleService service, CancellationToken ct) =>
            Change(ctx, access, version => service.SetDisabledAsync(tenantId, true, version, ct), ct));
        group.MapPost("/reactivate", (Guid tenantId, HttpContext ctx, IProductAdminAccess access, TenantLifecycleService service, CancellationToken ct) =>
            Change(ctx, access, version => service.SetDisabledAsync(tenantId, false, version, ct), ct));
        group.MapPost("/retry-provisioning", (Guid tenantId, HttpContext ctx, IProductAdminAccess access, TenantLifecycleService service, CancellationToken ct) =>
            Change(ctx, access, version => service.RetryAsync(tenantId, version, ct), ct));
    }

    private static async Task<IResult> Change(HttpContext ctx, IProductAdminAccess access, Func<uint, Task<bool>> action, CancellationToken ct)
    {
        var user = ctx.User;
        var subject = user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(subject)) return Results.Unauthorized();
        if (!await access.IsAllowedAsync(subject, ct)) return Results.Forbid();
        var tag = ctx.Request.Headers.IfMatch.ToString();
        if (string.IsNullOrEmpty(tag)) return Results.Problem(statusCode: 428, title: "Tenant version required", detail: "Send the version from the tenant directory in If-Match.");
        if (!uint.TryParse(tag.Trim('"'), out var version) || version == 0) return ApiProblems.BadRequest("The request is invalid.");
        return await action(version) ? Results.Ok() : Results.Problem(statusCode: 409, title: "Tenant changed", detail: "Reload the tenant and retry if the action is still applicable.");
    }
}
