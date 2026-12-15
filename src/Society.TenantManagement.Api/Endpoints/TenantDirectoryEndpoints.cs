using System.Security.Claims;
using Society.TenantManagement.Application.Directory;

namespace Society.TenantManagement.Api.Endpoints;

public static class TenantDirectoryEndpoints
{
    public static void MapTenantDirectoryEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/admin/tenants", async (ClaimsPrincipal user, TenantDirectoryService service, CancellationToken ct) =>
        {
            var subject = Subject(user); if (subject is null) return Results.Unauthorized();
            try { return Results.Ok(await service.ListAsync(subject, ct)); }
            catch (UnauthorizedAccessException) { return Results.Forbid(); }
        }).RequireAuthorization();

        app.MapPost("/api/v1/admin/tenants", async (CreateTenantRequest request, ClaimsPrincipal user, TenantDirectoryService service, CancellationToken ct) =>
        {
            var subject = Subject(user); if (subject is null) return Results.Unauthorized();
            try
            {
                var tenant = await service.CreateAsync(request, subject, ct);
                return Results.Created($"/api/v1/admin/tenants/{tenant.TenantId}", tenant);
            }
            catch (UnauthorizedAccessException) { return Results.Forbid(); }
            catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = [ex.Message] }); }
        }).RequireAuthorization();

        app.MapGet("/api/v1/auth/me", async (HttpContext context, TenantDirectoryService service, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var subject = Subject(context.User);
            var isProductAdmin = subject is not null && await service.IsProductAdminAsync(subject, ct);
            return Results.Ok(new { subject, username = context.User.FindFirstValue("preferred_username"), issuer = context.User.FindFirstValue("iss"), isProductAdmin });
        }).RequireAuthorization();

        app.MapGet("/api/v1/me/tenants", async (HttpContext context, TenantDirectoryService service, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var subject = Subject(context.User); if (subject is null) return Results.Unauthorized();
            return Results.Ok(await service.ListMembershipsAsync(subject, ct));
        }).RequireAuthorization();

        app.MapPost("/api/v1/me/invitations/accept", async (ClaimsPrincipal user, TenantDirectoryService service, CancellationToken ct) =>
        {
            var subject = Subject(user); if (subject is null) return Results.Unauthorized();
            var email = user.FindFirstValue("email")?.Trim();
            if (!bool.TryParse(user.FindFirstValue("email_verified"), out var verified) || !verified || string.IsNullOrWhiteSpace(email))
                return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "A verified email address is required to accept an invitation.");
            return Results.Ok(new { acceptedTenantIds = await service.AcceptInvitationsAsync(subject, email, ct) });
        }).RequireAuthorization();

        app.MapGet("/api/v1/me/tenants/{tenantId:guid}/access", async (Guid tenantId, HttpContext context, TenantDirectoryService service, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var subject = Subject(context.User); if (subject is null) return Results.Unauthorized();
            var access = await service.GetAccessAsync(tenantId, subject, ct);
            return access is null ? Results.Forbid() : Results.Ok(access);
        }).RequireAuthorization();
    }

    private static string? Subject(ClaimsPrincipal user)
    {
        var subject = user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
        return string.IsNullOrWhiteSpace(subject) ? null : subject;
    }
}
