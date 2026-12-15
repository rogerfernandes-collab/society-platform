using System.Text;
using System.Text.Json;
using Society.TenantManagement.Infrastructure.Provisioning;

namespace Society.TenantManagement.Tests.Provisioning;

public sealed class ProvisioningMessageTests
{
    [Fact]
    public void Valid_message_round_trips()
    {
        var message = new ProvisioningMessage(Guid.NewGuid());
        var parsed = ProvisioningBroker.Parse(JsonSerializer.SerializeToUtf8Bytes(message));
        Assert.Equal(message, parsed);
    }

    [Theory]
    [InlineData("not-json")]
    [InlineData("{}")]
    [InlineData("{\"MessageId\":\"00000000-0000-0000-0000-000000000000\",\"Version\":1}")]
    [InlineData("{\"MessageId\":\"8ddcaa4e-36bd-46d2-922b-07cae9dc5260\",\"Version\":2}")]
    public void Invalid_or_unsupported_messages_are_rejected(string json)
    {
        Assert.Null(ProvisioningBroker.Parse(Encoding.UTF8.GetBytes(json)));
    }
}
