using System.Net;
using Society.TenantManagement.Application.Provisioning;
using Society.TenantManagement.Infrastructure.Provisioning;

namespace Society.TenantManagement.Tests.Provisioning;

public sealed class MessageRetryPolicyTests
{
    [Theory]
    [InlineData(HttpStatusCode.BadRequest, true)]
    [InlineData(HttpStatusCode.Forbidden, true)]
    [InlineData(HttpStatusCode.RequestTimeout, false)]
    [InlineData(HttpStatusCode.TooManyRequests, false)]
    [InlineData(HttpStatusCode.ServiceUnavailable, false)]
    public void Classifies_http_failures(HttpStatusCode status, bool permanent) =>
        Assert.Equal(permanent, ProvisioningFailure.IsPermanent(new HttpRequestException("failure", null, status)));

    [Fact]
    public void Retries_are_exponential_and_bounded()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), MessageRetryPolicy.DelayAfter(1));
        Assert.Equal(TimeSpan.FromSeconds(10), MessageRetryPolicy.DelayAfter(2));
        Assert.True(MessageRetryPolicy.DelayAfter(100) <= TimeSpan.FromMinutes(5));
        Assert.False(MessageRetryPolicy.Exhausted(4));
        Assert.True(MessageRetryPolicy.Exhausted(5));
    }

    [Fact]
    public void Invalid_payloads_are_permanent() =>
        Assert.True(ProvisioningFailure.IsPermanent(new System.Text.Json.JsonException()));
}
