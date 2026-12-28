using Elmahata.IntegrationTests.Support;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class StartupTests : DatabaseTest
{
    [Fact]
    public void Production_cannot_start_without_an_explicit_protected_key_ring()
    {
        using var factory = Factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:Default"] = ApiFactory.TransportOnlyConnectionString }));
        });
        var exception = Should.Throw<OptionsValidationException>(() => factory.CreateClient());
        exception.Message.ShouldContain("DataProtection");
    }

    [Fact]
    public void Deployed_hosts_reject_insecure_sql_before_database_io()
    {
        foreach (var environment in new[] { "Production", "Staging" })
        foreach (var suffix in new[] { ";Encrypt=False", ";TrustServerCertificate=True", ";PersistSecurityInfo=True" })
        {
            using var factory = Factory.WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(environment);
                builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                    new Dictionary<string, string?> { ["ConnectionStrings:Default"] = ApiFactory.TransportOnlyConnectionString + suffix }));
            });
            var error = Should.Throw<OptionsValidationException>(() => factory.CreateClient());
            error.Message.ShouldContain("ConnectionStrings:Default");
            error.Message.ShouldNotContain("127.0.0.1");
        }
    }

    [Fact]
    public void Protected_key_ring_survives_restarting_the_host_and_isolates_application_names()
    {
        var folder = Directory.CreateTempSubdirectory("elmahata-c4-");
        try
        {
            var ring = folder.CreateSubdirectory("keys");
            var certificatePath = Path.Combine(folder.FullName, "test.pfx");
            var password = Guid.NewGuid().ToString("N");
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=Elmahata C4 test fixture", rsa,
                HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),
                DateTimeOffset.UtcNow.AddDays(1));
            File.WriteAllBytes(certificatePath, certificate.Export(X509ContentType.Pfx, password));

            Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Host(string name) =>
                Factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(configuration =>
                    configuration.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["DataProtection:KeyDirectory"] = ring.FullName,
                        ["DataProtection:ApplicationName"] = name,
                        ["DataProtection:CertificatePath"] = certificatePath,
                        ["DataProtection:CertificatePassword"] = password
                    })));

            const string fixture = "synthetic-review-code";
            string protectedCode;
            using (var first = Host("elmahata-c4-test"))
            {
                protectedCode = first.Services.GetRequiredService<IDataProtectionProvider>()
                    .CreateProtector("Elmahata.WebOrderPhoneCode.v1").Protect(fixture);
            }
            ring.GetFiles("key-*.xml").ShouldNotBeEmpty();
            foreach (var key in ring.GetFiles("key-*.xml"))
                File.ReadAllText(key.FullName).ShouldContain("encryptedSecret");

            using var restarted = Host("elmahata-c4-test");
            restarted.Services.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("Elmahata.WebOrderPhoneCode.v1").Unprotect(protectedCode).ShouldBe(fixture);
            using var isolated = Host("elmahata-c4-other");
            Should.Throw<CryptographicException>(() => isolated.Services.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("Elmahata.WebOrderPhoneCode.v1").Unprotect(protectedCode));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    public StartupTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public void Application_does_not_start_with_a_short_signing_key()
    {
        using var factory = Factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Jwt:SigningKey"] = "short" })));

        var exception = Should.Throw<OptionsValidationException>(() => factory.CreateClient());

        exception.Message.ShouldContain("Jwt:SigningKey");
    }

    [Fact]
    public void Application_does_not_start_with_a_short_pii_key()
    {
        using var factory = Factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Security:PiiEncryptionKey"] = "short" })));
        var exception = Should.Throw<OptionsValidationException>(() => factory.CreateClient());
        exception.Message.ShouldContain("Security:PiiEncryptionKey");
    }

    [Fact]
    public void Application_rejects_invalid_provider_settings_without_echoing_them()
    {
        using var factory = Factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["WebContactDelivery:Endpoint"] = "http://gateway.example.test/?synthetic-fixture", ["WebContactDelivery:BearerToken"] = "fixture-value" })));
        var exception = Should.Throw<OptionsValidationException>(() => factory.CreateClient());
        exception.Message.ShouldContain("WebContactDelivery:Endpoint");
        exception.Message.ShouldNotContain("synthetic-fixture");
        exception.Message.ShouldNotContain("fixture-value");
    }

    [Fact]
    public void Application_rejects_invalid_sql_configuration_before_database_io()
    {
        using var factory = Factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:Default"] = "unsupported-fixture=value" })));
        var exception = Should.Throw<OptionsValidationException>(() => factory.CreateClient());
        exception.Message.ShouldContain("ConnectionStrings:Default");
        exception.Message.ShouldNotContain("unsupported-fixture");
    }
}
