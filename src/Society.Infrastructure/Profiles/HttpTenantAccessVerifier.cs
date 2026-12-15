using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Society.Application.Profiles;

namespace Society.Infrastructure.Profiles;

public sealed class HttpTenantAccessVerifier(HttpClient http) : ITenantAccessVerifier
{
    public async Task<TenantPermission?> VerifyAsync(Guid tenantId, string authorization, CancellationToken ct)
    {
        if (!AuthenticationHeaderValue.TryParse(authorization, out var header) || header.Scheme != "Bearer") return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v1/me/tenants/{tenantId}/access");
        request.Headers.Authorization = header;
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<TenantPermission>(cancellationToken: ct);
    }
}
