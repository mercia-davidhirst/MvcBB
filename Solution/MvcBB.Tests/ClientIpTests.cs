using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using MvcBB.App.Services;

namespace MvcBB.Tests;

public class ClientIpTests
{
    private static ClientIpResolver NewResolver(bool behindCloudflare)
    {
        var resolver = new ClientIpResolver(new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        resolver.Set(behindCloudflare);
        return resolver;
    }

    private static DefaultHttpContext Request(string? header)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("172.68.1.1");
        if (header != null)
        {
            context.Request.Headers[ClientIpResolver.HeaderName] = header;
        }
        return context;
    }

    [Fact]
    public void SwitchOff_IgnoresTheHeader() =>
        Assert.Equal("172.68.1.1", NewResolver(false).Resolve(Request("203.0.113.9"))!.ToString());

    [Fact]
    public void SwitchOn_UsesTheHeader() =>
        Assert.Equal("203.0.113.9", NewResolver(true).Resolve(Request("203.0.113.9"))!.ToString());

    [Fact]
    public void SwitchOn_AcceptsIpv6() =>
        Assert.Equal("2001:db8::1", NewResolver(true).Resolve(Request("2001:db8::1"))!.ToString());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-ip")]
    [InlineData("203.0.113.9, 198.51.100.1")]
    public void SwitchOn_FallsBackWhenMissingOrInvalid(string? header) =>
        Assert.Equal("172.68.1.1", NewResolver(true).Resolve(Request(header))!.ToString());

    [Fact]
    public void GetClientIp_FallsBackToTheConnectionWhenNotResolved() =>
        Assert.Equal("172.68.1.1", Request("203.0.113.9").GetClientIp()!.ToString());
}
