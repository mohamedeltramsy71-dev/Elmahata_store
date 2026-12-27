using Elmahata.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace Elmahata.UnitTests.Security;

public class StartupConfigurationPolicyTests
{
    private const string Section = "WebCustomerProof:Email";

    [Fact]
    public void Optional_integrations_can_be_disabled()
    {
        StartupConfigurationPolicy.GetErrors(Config()).ShouldBeEmpty();
    }

    [Fact]
    public void Https_gateway_with_or_without_credential_is_valid()
    {
        foreach (var credential in new string?[] { null, "fixture.value-123" })
        {
            var config = Config((Section + ":Endpoint", "https://gateway.example.test/send"), (Section + ":AllowedHost", "gateway.example.test"), (Section + ":BearerToken", credential));
            StartupConfigurationPolicy.GetErrors(config).ShouldBeEmpty();
            StartupConfigurationPolicy.TryGetDeliveryConfiguration(config.GetSection(Section), out var endpoint, out var actual).ShouldBeTrue();
            endpoint.Host.ShouldBe("gateway.example.test");
            actual.ShouldBe(credential);
        }
    }

    [Fact]
    public void Unsafe_endpoint_is_rejected_for_every_gateway()
    {
        foreach (var section in new[] { Section, "WebCustomerProof:Phone", "WebContactDelivery" })
        foreach (var value in new[] { "http://gateway.example.test/send", "/send", "https://user:fixture@gateway.example.test/", "https://gateway.example.test/?fixture=1", "https://gateway.example.test/#fragment", " https://gateway.example.test/", "https://gateway.example.test/with space" })
        {
            var config = Config((section + ":Endpoint", value), (section + ":AllowedHost", "gateway.example.test"));
            StartupConfigurationPolicy.GetErrors(config).Single().ShouldContain(section + ":Endpoint");
            StartupConfigurationPolicy.TryGetDeliveryConfiguration(config.GetSection(section), out _, out _).ShouldBeFalse();
        }
    }

    [Fact]
    public void Credential_without_endpoint_is_rejected_and_redacted()
    {
        var config = Config((Section + ":BearerToken", "synthetic-fixture-value"));
        var error = StartupConfigurationPolicy.GetErrors(config).Single();
        error.ShouldContain(Section + ":Endpoint");
        error.ShouldNotContain("synthetic-fixture-value");
    }

    [Fact]
    public void Invalid_bearer_credentials_are_rejected_without_exposure()
    {
        foreach (var value in new[] { "fixture has spaces", "fixture\r\nsecond-line", " ", "fixture:invalid" })
        {
            var config = Config((Section + ":Endpoint", "https://gateway.example.test/send"), (Section + ":AllowedHost", "gateway.example.test"), (Section + ":BearerToken", value));
            var error = StartupConfigurationPolicy.GetErrors(config).Single();
            error.ShouldContain(Section + ":BearerToken");
            error.ShouldNotContain("fixture");
            StartupConfigurationPolicy.TryGetDeliveryConfiguration(config.GetSection(Section), out _, out _).ShouldBeFalse();
        }
    }

    [Fact]
    public void Google_client_identifier_is_optional_but_must_have_valid_shape()
    {
        StartupConfigurationPolicy.GetErrors(Config(("WebGoogle:ClientId", "123-fixture.apps.googleusercontent.com"))).ShouldBeEmpty();
        foreach (var value in new[] { " ", "wrong", "https://accounts.google.com", "fixture.apps.googleusercontent.com " })
            StartupConfigurationPolicy.GetErrors(Config(("WebGoogle:ClientId", value))).Single().ShouldContain("WebGoogle:ClientId");
    }

    [Fact]
    public void Sql_config_requires_server_database_and_disabled_mars()
    {
        foreach (var value in new string?[] { null, "", "Server=fixture;", "Database=fixture;", "Server=fixture;Database=fixture;MultipleActiveResultSets=True", "unexpected-fixture=value" })
        {
            var error = StartupConfigurationPolicy.GetErrors(Config(("ConnectionStrings:Default", value))).Single();
            error.ShouldContain("ConnectionStrings:Default");
            error.ShouldNotContain("unexpected-fixture");
        }
    }

    [Fact]
    public void Invalid_configuration_after_reload_does_not_return_a_credential()
    {
        var config = Config((Section + ":Endpoint", "https://gateway.example.test/send"), (Section + ":AllowedHost", "gateway.example.test"), (Section + ":BearerToken", "fixture-value"));
        StartupConfigurationPolicy.TryGetDeliveryConfiguration(config.GetSection(Section), out _, out _).ShouldBeTrue();
        config[Section + ":Endpoint"] = "http://gateway.example.test/send";
        StartupConfigurationPolicy.TryGetDeliveryConfiguration(config.GetSection(Section), out _, out var credential).ShouldBeFalse();
        credential.ShouldBeNull();
    }

    private static IConfigurationRoot Config(params (string Key, string? Value)[] values)
    {
        var settings = new Dictionary<string, string?> { ["ConnectionStrings:Default"] = "Server=unused;Database=unused;Trusted_Connection=True" };
        foreach (var (key, value) in values)
            settings[key] = value;
        return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    }
}
