using System.Security.Claims;
using Society.TenantManagement.Application.Users;

namespace Society.TenantManagement.Api.Endpoints;

public static class TenantUserAdministrationEndpoints
{
    public static void MapTenantUserAdministrationEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/tenants/{tenantId:guid}").RequireAuthorization();
        group.MapGet("/users", async (Guid tenantId, HttpContext context, ClaimsPrincipal user, TenantUserAdministrationService service, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var actor = Subject(user); if (actor is null) return Results.Unauthorized();
            try { return Results.Ok(await service.ListUsersAsync(tenantId, actor, ct)); }
            catch (TenantUserAccessDeniedException) { return Results.Forbid(); }
        });
        group.MapGet("/invitations", async (Guid tenantId, HttpContext context, ClaimsPrincipal user, TenantUserAdministrationService service, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var actor = Subject(user); if (actor is null) return Results.Unauthorized();
            try { return Results.Ok(await service.ListInvitationsAsync(tenantId, actor, ct)); }
            catch (TenantUserAccessDeniedException) { return Results.Forbid(); }
        });
        group.MapPost("/invitations", async (Guid tenantId, InvitationInput input, ClaimsPrincipal user, TenantUserAdministrationService service, CancellationToken ct) =>
        {
            var actor = Subject(user); if (actor is null) return Results.Unauthorized();
            var result = await service.CreateInvitationAsync(tenantId, actor, input, ct);
            return ToHttp(result, value => Results.Created($"/api/v1/tenants/{tenantId}/invitations/{((TenantInvitationSummary)value!).InvitationId}", value));
        });
        group.MapPost("/invitations/{invitationId:guid}/revoke", async (Guid tenantId, Guid invitationId, ClaimsPrincipal user, TenantUserAdministrationService service, CancellationToken ct) =>
        {
            var actor = Subject(user); if (actor is null) return Results.Unauthorized();
            return ToHttp(await service.RevokeInvitationAsync(tenantId, invitationId, actor, ct), _ => Results.NoContent());
        });
        group.MapPut("/users/{identitySubject}", async (Guid tenantId, string identitySubject, MembershipInput input, ClaimsPrincipal user, TenantUserAdministrationService service, CancellationToken ct) =>
        {
            var actor = Subject(user); if (actor is null) return Results.Unauthorized();
            return ToHttp(await service.UpdateMembershipAsync(tenantId, identitySubject, actor, input, ct), _ => Results.NoContent());
        });
        group.MapPost("/users/{identitySubject}/deactivate", async (Guid tenantId, string identitySubject, ClaimsPrincipal user, TenantUserAdministrationService service, CancellationToken ct) =>
        {
            var actor = Subject(user); if (actor is null) return Results.Unauthorized();
            return ToHttp(await service.DeactivateMembershipAsync(tenantId, identitySubject, actor, ct), _ => Results.NoContent());
        });
        group.MapPost("/users/{identitySubject}/reactivate", async (Guid tenantId, string identitySubject, ClaimsPrincipal user, TenantUserAdministrationService service, CancellationToken ct) =>
        {
            var actor = Subject(user); if (actor is null) return Results.Unauthorized();
            return ToHttp(await service.ReactivateMembershipAsync(tenantId, identitySubject, actor, ct), _ => Results.NoContent());
        });
    }

    private static string? Subject(ClaimsPrincipal user) => user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier);

    private static IResult ToHttp(OperationResult result, Func<object?, IResult> success) =>
        result.Succeeded ? success(result.Value) : result.Error switch
        {
            "forbidden" => Results.Forbid(),
            "invalid_identity" => Results.ValidationProblem(new Dictionary<string, string[]> { ["identity"] = ["Provide first name, last name and a temporary password of 16–128 characters."] }),
            "invalid_invitation" => Results.ValidationProblem(new Dictionary<string, string[]> { ["invitation"] = ["Provide a valid email and access level of read-only or write."] }),
            "invalid_access_level" => Results.ValidationProblem(new Dictionary<string, string[]> { ["accessLevel"] = ["Choose read-only or write."] }),
            "active_member" => Results.Conflict(new { message = "This email already has active access to the organisation." }),
            "duplicate_invitation" => Results.Conflict(new { message = "A pending invitation already exists for this email." }),
            "last_tenant_admin" => Results.Conflict(new { message = "The organisation must retain at least one active Tenant Admin." }),
            _ => Results.NotFound()
        };
}
