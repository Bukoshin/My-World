using World.Net;
using Xunit;

namespace World.Tests;

public sealed class LanEndpointTests
{
    [Theory]
    [InlineData(" 192.168.1.20 ", "192.168.1.20", 7777)]
    [InlineData("host.local:9182", "host.local", 9182)]
    [InlineData("[::1]:17777", "::1", 17777)]
    [InlineData("::1", "::1", 7777)]
    public void AcceptsAddressesWithOptionalPort(string input, string host, int port)
    {
        Assert.True(LanEndpoint.TryParse(input, out var value));
        Assert.Equal(new LanEndpoint(host, port), value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("host:")]
    [InlineData("host:0")]
    [InlineData("host:65536")]
    [InlineData("host:+7777")]
    [InlineData("host:7777/")]
    [InlineData("http://host")]
    [InlineData("[::1")]
    [InlineData("[::1]garbage")]
    public void RejectsMalformedAddresses(string input) =>
        Assert.False(LanEndpoint.TryParse(input, out _));
}
