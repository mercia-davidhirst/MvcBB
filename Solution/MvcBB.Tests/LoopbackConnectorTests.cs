using MvcBB.Shared.Services;
using System.Net;
using Microsoft.Extensions.Logging.Abstractions;

namespace MvcBB.Tests;

public class LoopbackConnectorTests
{
    private static LoopbackConnector Make(IPAddress? ip = null) =>
        new("api.example.com", ip ?? IPAddress.Loopback, NullLogger.Instance);

    [Fact]
    public void MatchingHost_IsRedirectedToLoopbackOnSamePort()
    {
        var ep = Make().SelectEndpoint("API.example.com", 443);
        Assert.Equal(new IPEndPoint(IPAddress.Loopback, 443), ep);
    }

    [Fact]
    public void OtherHost_UsesNormalConnect() =>
        Assert.Null(Make().SelectEndpoint("other.example.com", 443));

    [Fact]
    public void CustomAddress_IsUsed() =>
        Assert.Equal(IPAddress.Parse("10.0.0.5"),
            Make(IPAddress.Parse("10.0.0.5")).SelectEndpoint("api.example.com", 8443)!.Address);

    [Fact]
    public void ParseAddress_DefaultsToLoopbackAndRejectsGarbage()
    {
        Assert.Equal(IPAddress.Loopback, LoopbackConnector.ParseAddress(null));
        Assert.Equal(IPAddress.Loopback, LoopbackConnector.ParseAddress("  "));
        Assert.Equal(IPAddress.Parse("10.1.2.3"), LoopbackConnector.ParseAddress("10.1.2.3"));
        Assert.Throws<InvalidOperationException>(() => LoopbackConnector.ParseAddress("nope"));
    }
}
