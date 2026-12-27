using System.Net;
using Elmahata.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace Elmahata.UnitTests.Security;

public sealed class OutboundNetworkPolicyTests
{
    [Fact]
    public void Gateway_requires_an_exact_configured_dns_host_and_https_port()
    {
        foreach (var value in new[] { "https://gateway.example.test:444/send", "https://child.gateway.example.test/send",
            "https://gateway.example.test.other.test/send", "https://127.0.0.1/send", "https://[::1]/send" })
            OutboundNetworkPolicy.IsAllowedHost(new Uri(value), "gateway.example.test").ShouldBeFalse();
        OutboundNetworkPolicy.IsAllowedHost(new Uri("https://gateway.example.test/send"), null).ShouldBeFalse();
        OutboundNetworkPolicy.IsAllowedHost(new Uri("https://gateway.example.test/send"), "*.example.test").ShouldBeFalse();
        OutboundNetworkPolicy.IsAllowedHost(new Uri("https://gateway.example.test/send"), "GATEWAY.example.test").ShouldBeTrue();
    }

    [Fact]
    public void Missing_or_changed_host_fails_closed_on_every_gateway()
    {
        foreach (var name in new[] { "WebCustomerProof:Email", "WebCustomerProof:Phone", "WebContactDelivery" })
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Server=fixture;Database=fixture",
                [name + ":Endpoint"] = "https://gateway.example.test/send",
                [name + ":BearerToken"] = "fixture-value",
            }).Build();
            StartupConfigurationPolicy.GetErrors(config).Single().ShouldContain(name + ":Endpoint");
            config[name + ":AllowedHost"] = "gateway.example.test";
            StartupConfigurationPolicy.TryGetDeliveryConfiguration(config.GetSection(name), out _, out _).ShouldBeTrue();
            config[name + ":Endpoint"] = "https://other.example.test/send";
            StartupConfigurationPolicy.TryGetDeliveryConfiguration(config.GetSection(name), out _, out var secret).ShouldBeFalse();
            secret.ShouldBeNull();
        }
    }

    [Fact]
    public void Nonpublic_and_special_addresses_are_refused()
    {
        foreach (var value in new[] { "0.0.0.0", "10.0.0.1", "127.0.0.1", "100.64.1.1", "169.254.169.254",
            "172.16.0.1", "192.168.0.1", "192.0.2.1", "198.18.0.1", "198.51.100.1", "203.0.113.1",
            "224.0.0.1", "240.0.0.1", "168.63.129.16", "::", "::1", "::ffff:127.0.0.1",
            "fc00::1", "fe80::1", "ff02::1", "2001:db8::1", "2002::1", "64:ff9b::1", "3fff::1" })
            OutboundNetworkPolicy.IsPublicAddress(IPAddress.Parse(value)).ShouldBeFalse(value);
        OutboundNetworkPolicy.IsPublicAddress(IPAddress.Parse("8.8.8.8")).ShouldBeTrue();
        OutboundNetworkPolicy.IsPublicAddress(IPAddress.Parse("2606:4700::1111")).ShouldBeTrue();
    }

    [Fact]
    public void Empty_or_mixed_dns_answers_fail_closed()
    {
        OutboundNetworkPolicy.ArePublicAddresses([]).ShouldBeFalse();
        OutboundNetworkPolicy.ArePublicAddresses([IPAddress.Parse("8.8.8.8"), IPAddress.Loopback]).ShouldBeFalse();
        OutboundNetworkPolicy.ArePublicAddresses([IPAddress.Parse("8.8.8.8"), IPAddress.Parse("2606:4700::1111")]).ShouldBeTrue();
    }

    [Fact]
    public void Direct_handler_has_bounded_connections_no_redirects_and_no_proxy()
    {
        using var handler = OutboundNetworkPolicy.CreateHandler();
        handler.AllowAutoRedirect.ShouldBeFalse();
        handler.UseProxy.ShouldBeFalse();
        handler.UseCookies.ShouldBeFalse();
        handler.ConnectCallback.ShouldNotBeNull();
        handler.ConnectTimeout.ShouldBe(TimeSpan.FromSeconds(5));
        handler.MaxResponseHeadersLength.ShouldBe(16);
        handler.MaxResponseDrainSize.ShouldBe(0);
    }
}
