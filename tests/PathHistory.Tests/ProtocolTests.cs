using PathHistory.Contracts;
using Xunit;

namespace PathHistory.Tests;

public sealed class ProtocolTests
{
    [Fact]
    public void ReadsVersionedTypedPayload()
    {
        var request = Request.Parse("""{"version":1,"id":"request-1","command":"action","payload":{"id":3,"action":"copy"}}""");
        Assert.Equal(new LocationAction(3, "copy"), request.Get<LocationAction>());
    }

    [Theory]
    [InlineData("""{"version":2,"id":"r","command":"ready","payload":{}}""")]
    [InlineData("""{"version":1,"id":"<invalid>","command":"ready","payload":{}}""")]
    [InlineData("""{"version":1,"id":"r","command":"ready","payload":[]}""")]
    [InlineData("""{"version":1,"id":"r","command":"ready"}""")]
    public void RejectsMalformedRequests(string message) => Assert.Throws<ArgumentException>(() => Request.Parse(message));
}
