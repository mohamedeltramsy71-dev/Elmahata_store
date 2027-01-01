using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Elmahata.Infrastructure.Time;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace Elmahata.API.Security;

internal static class DataProtectionRegistration
{
    public static void AddProtectedKeyRing(this WebApplicationBuilder builder)
    {
        // Configuration supplied by a host (including WebApplicationFactory)
        // may not be final until Build. Resolve it from DI, not from the early builder.
        builder.Services.AddSingleton<IDataProtectionProvider>(services =>
            CreateProvider(services.GetRequiredService<IConfiguration>(),
                services.GetRequiredService<IWebHostEnvironment>()));
    }

    private static IDataProtectionProvider CreateProvider(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var section = configuration.GetSection("DataProtection");
        var directory = section["KeyDirectory"];
        var application = section["ApplicationName"];
        var certificatePath = section["CertificatePath"];
        var password = section["CertificatePassword"];

        if (string.IsNullOrWhiteSpace(directory) && string.IsNullOrWhiteSpace(application) &&
            string.IsNullOrWhiteSpace(certificatePath) && string.IsNullOrEmpty(password) &&
            !environment.IsProduction())
        {
            if (environment.IsEnvironment("Testing"))
                return new EphemeralDataProtectionProvider();
            // Preserve the host content-root discriminator for the development provider.
            return DataProtectionProvider.Create(environment.ContentRootPath);
        }

        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory) ||
            !Directory.Exists(directory) || string.IsNullOrWhiteSpace(application) ||
            string.IsNullOrWhiteSpace(certificatePath) || !Path.IsPathFullyQualified(certificatePath) ||
            !File.Exists(certificatePath) || string.IsNullOrEmpty(password))
            throw InvalidConfiguration();

        X509Certificate2 certificate;
        try
        {
            certificate = LoadCertificate(certificatePath, password);
        }
        catch (CryptographicException)
        {
            throw InvalidConfiguration();
        }
        try
        {
            using var privateKey = certificate.GetRSAPrivateKey();
            var now = new SystemClock().UtcNow;
            if (privateKey is null || certificate.NotBefore.ToUniversalTime() > now ||
                certificate.NotAfter.ToUniversalTime() <= now)
                throw InvalidConfiguration();

            var provider = DataProtectionProvider.Create(new DirectoryInfo(directory),
                protection => protection.SetApplicationName(application)
                    .UnprotectKeysWithAnyCertificate(certificate), certificate);
            return new CertificateBackedProvider(provider, certificate);
        }
        catch
        {
            certificate.Dispose();
            throw;
        }
    }

    private static X509Certificate2 LoadCertificate(string path, string password)
    {
        try
        {
            return new X509Certificate2(path, password, X509KeyStorageFlags.EphemeralKeySet);
        }
        catch (CryptographicException exception) when (OperatingSystem.IsWindows() &&
            exception.HResult == unchecked((int)0x80070002))
        {
            // Some IIS application pools can import the PFX only with the machine key context.
            return new X509Certificate2(path, password,
                X509KeyStorageFlags.MachineKeySet | X509KeyStorageFlags.EphemeralKeySet);
        }
    }


    private sealed class CertificateBackedProvider(IDataProtectionProvider provider, X509Certificate2 certificate)
        : IDataProtectionProvider, IDisposable
    {
        public IDataProtector CreateProtector(string purpose) => provider.CreateProtector(purpose);
        public void Dispose() => certificate.Dispose();
    }

    private static OptionsValidationException InvalidConfiguration() => new(
        "DataProtection", typeof(DataProtectionRegistration),
        ["DataProtection requires an existing absolute KeyDirectory, ApplicationName, and a valid password-protected RSA CertificatePath with its CertificatePassword."]);
}
