using System.Security.Cryptography;
using Elmahata.Infrastructure.Security;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Elmahata.UnitTests.Security;

public class PiiEncryptionTests
{
    private static readonly string ValidKey = new('a', 32);
    private static readonly string OtherKey = new('b', 32);

    [Fact]
    public void Validator_rejects_missing_or_short_key()
    {
        var validator = new PiiEncryptionSettingsValidator();

        validator.Validate(null, new PiiEncryptionSettings { PiiEncryptionKey = string.Empty }).Failed.ShouldBeTrue();
        validator.Validate(null, new PiiEncryptionSettings { PiiEncryptionKey = "short-key" }).Failed.ShouldBeTrue();
        validator.Validate(null, new PiiEncryptionSettings { PiiEncryptionKey = ValidKey }).Succeeded.ShouldBeTrue();
    }

    [Fact]
    public void ProtectText_encrypts_with_random_nonce_and_roundtrips()
    {
        var protector = CreateProtector(ValidKey);
        const string nationalId = "29505121234567";

        var first = protector.ProtectText(nationalId);
        var second = protector.ProtectText(nationalId);

        first.ShouldNotBe(nationalId);
        first.ShouldNotBe(second);
        protector.UnprotectText(first).ShouldBe(nationalId);
        protector.UnprotectText(second).ShouldBe(nationalId);
    }

    [Fact]
    public void ProtectBytes_rejects_tampered_ciphertext()
    {
        var protector = CreateProtector(ValidKey);
        var encrypted = protector.ProtectBytes([1, 2, 3, 4, 5]);
        encrypted[^1] ^= 0xFF;

        Should.Throw<CryptographicException>(() => protector.UnprotectBytes(encrypted));
    }

    [Fact]
    public void ComputeLookupHash_is_deterministic_64_hex_chars_and_keyed()
    {
        var protectorA = CreateProtector(ValidKey);
        var protectorB = CreateProtector(OtherKey);

        var hash1 = protectorA.ComputeLookupHash(" 29505121234567 ");
        var hash2 = protectorA.ComputeLookupHash("29505121234567");
        var hashOtherKey = protectorB.ComputeLookupHash("29505121234567");

        hash1.Length.ShouldBe(64);
        hash1.ShouldBe(hash2);
        hash1.ShouldNotBe(hashOtherKey);
    }

    private static AesGcmPiiProtector CreateProtector(string key) =>
        new(Options.Create(new PiiEncryptionSettings { PiiEncryptionKey = key }));
}
