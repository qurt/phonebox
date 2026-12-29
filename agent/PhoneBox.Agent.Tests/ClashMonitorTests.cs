using System.Text.Json;
using PhoneBox.Agent;
using Xunit;

public sealed class ClashMonitorTests
{
    [Fact]
    public void PhoneCanReadOnlyTheExactClashRoute()
    {
        Assert.True(Lan.AllowedOverLan("/api/clash"));
        Assert.True(UsbLink.Allowed("GET", "/api/clash"));
        Assert.False(Lan.AllowedOverLan("/api/clash/configs"));
        Assert.False(Lan.AllowedOverLan("/api/clash-other"));
    }

    [Fact]
    public void ReadsOnlyNonemptySelectorsInStableOrder()
    {
        using var config = JsonDocument.Parse("""{"mode":"Rule","tun":{"enable":true}}""");
        using var proxies = JsonDocument.Parse("""
            {"proxies":{
                "Z":{"type":"Selector","all":["Proxy"],"now":"Proxy"},
                "Empty":{"type":"Selector","all":[]},
                "Auto":{"type":"URLTest","all":["Proxy"],"now":"Proxy"},
                "A":{"type":"selector","all":["DIRECT"],"now":"DIRECT"}
            }}
            """);
        var result = ClashMonitor.Parse(config.RootElement, proxies.RootElement);
        Assert.True(result.Online);
        Assert.True(result.Tun);
        Assert.Equal("rule", result.Mode);
        Assert.Equal(new[] { new ClashMonitor.Group("A", "DIRECT"), new ClashMonitor.Group("Z", "Proxy") }, result.Groups);
    }
}
