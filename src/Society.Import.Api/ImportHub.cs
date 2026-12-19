using Microsoft.AspNetCore.SignalR;

namespace Society.Import.Api;

public sealed class ImportHub(IHttpClientFactory factory) : Hub
{
    public async Task Subscribe(Guid tenant, Guid batch)
    {
        var auth=Context.GetHttpContext()?.Request.Headers.Authorization.ToString();
        // Browser WebSocket tokens arrive in the query string.
        if (string.IsNullOrEmpty(auth)) auth="Bearer "+Context.GetHttpContext()?.Request.Query["access_token"];
        using var client=factory.CreateClient("accounting");
        using var req=new HttpRequestMessage(HttpMethod.Get,$"api/v1/import/tenants/{tenant}/batches/{batch}");
        req.Headers.TryAddWithoutValidation("Authorization",auth);
        using var response=await client.SendAsync(req,Context.ConnectionAborted);
        if (!response.IsSuccessStatusCode) throw new HubException("Access denied.");
        await Groups.AddToGroupAsync(Context.ConnectionId,$"{tenant}:{batch}",Context.ConnectionAborted);
    }
}
