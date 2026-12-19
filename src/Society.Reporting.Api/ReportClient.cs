using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Society.Application.Reporting;
using Society.Shared;

namespace Society.Reporting.Api;

public static class ReportClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        { Converters = { new JsonStringEnumConverter() } };

    public static async Task<(FinancialReport? Report, IResult? Error)> FetchAsync(Guid tenant, string kind,
        DateOnly start, DateOnly end, bool compare, HttpContext context, IHttpClientFactory clients, CancellationToken ct)
    {
        if (kind is not ("income-expense" or "balance-sheet")) return (null, Results.NotFound());
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"api/v1/accounting/tenants/{tenant}/financial-reports/{kind}?fiscalYearStart={start:yyyy-MM-dd}&asOf={end:yyyy-MM-dd}&comparePreviousYear={compare}");
        if (!System.Net.Http.Headers.AuthenticationHeaderValue.TryParse(context.Request.Headers.Authorization.ToString(), out var auth)
            || auth.Scheme != "Bearer") return (null, Results.Unauthorized());
        request.Headers.Authorization = auth;
        using var client = clients.CreateClient("accounting");
        try
        {
            using var response = await client.SendAsync(request, ct);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
                return (null, Results.StatusCode((int)response.StatusCode));
            if (response.StatusCode == HttpStatusCode.BadRequest) return (null, ApiProblems.BadRequest("Invalid reporting period."));
            if (response.StatusCode == HttpStatusCode.NotFound) return (null, Results.NotFound());
            if (!response.IsSuccessStatusCode) return (null, Results.Problem(statusCode: 502, title: "Accounting service unavailable"));
            var report = await response.Content.ReadFromJsonAsync<FinancialReport>(Json, ct);
            return report is null ? (null, Results.Problem(statusCode: 502)) : (report, null);
        }
        catch (HttpRequestException) { return (null, Results.Problem(statusCode: 502, title: "Accounting service unavailable")); }
    }
}
