using Society.Shared;
using System.Security.Claims;
using Society.Application.Profiles;
using Society.Domain.Profiles;

namespace Society.Api.Endpoints;

public static class TenantProfileEndpoints
{
    public static IEndpointRouteBuilder MapTenantProfileEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/accounting/tenants/{tenantId:guid}/profile", async (
            Guid tenantId, HttpContext context, TenantProfileService service, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var result = await service.GetAsync(tenantId, context.Request.Headers.Authorization.ToString(), ct);
            return result.Result switch
            {
                ProfileResult.Success => Results.Ok(result.Profile),
                ProfileResult.Forbidden => Results.Forbid(),
                _ => Results.NotFound()
            };
        }).RequireAuthorization();

        endpoints.MapPut("/api/v1/accounting/tenants/{tenantId:guid}/profile", async (
            Guid tenantId, ProfileUpdate input, HttpContext context, TenantProfileService service, CancellationToken ct) =>
        {
            var result = await service.SaveAsync(tenantId, context.Request.Headers.Authorization.ToString(), input, ct);
            return result switch
            {
                ProfileResult.Success => Results.Ok(),
                ProfileResult.Forbidden => Results.Forbid(),
                ProfileResult.Conflict => Results.Problem(statusCode: 409, title: "Profile changed", detail: "Reload the profile and retry with its current version."),
                _ => Results.ValidationProblem(new Dictionary<string, string[]> { ["profile"] = ["Provide valid organisation, address, contact and registration details."] })
            };
        }).RequireAuthorization();

        endpoints.MapPut("/internal/tenants/{tenantId:guid}/provision", async (
            Guid tenantId, ProvisionTenantRequest request, ClaimsPrincipal user, IConfiguration config, TenantProfileService service, CancellationToken ct) =>
        {
            var clientId = config["Provisioning:AllowedClientId"];
            if (string.IsNullOrWhiteSpace(clientId) || user.FindFirstValue("azp") != clientId) return Results.Forbid();
            if (request.MessageId == Guid.Empty || !TenantProfilePolicy.IsValidIdentity(request.Name, request.EntityType)) return ApiProblems.BadRequest("The request is invalid.");
            await service.ProvisionAsync(request.MessageId, tenantId, request.Name.Trim(), request.EntityType.Trim().ToLowerInvariant(), ct);
            return Results.NoContent();
        }).RequireAuthorization();
        return endpoints;
    }

    public sealed record ProvisionTenantRequest(Guid MessageId, string Name, string EntityType);
}
