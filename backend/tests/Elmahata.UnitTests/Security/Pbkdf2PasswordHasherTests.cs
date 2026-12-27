using System.Security.Cryptography;
using Elmahata.Infrastructure.Security;
using Shouldly;

namespace Elmahata.UnitTests.Security;

public class Pbkdf2PasswordHasherTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new();
    private readonly string _password = Guid.NewGuid().ToString("N");

    [Fact]
    public void Correct_password_is_accepted()
    {
        var hash = _hasher.Hash(_password);

        _hasher.Verify(_password, hash).ShouldBeTrue();
    }

    [Fact]
    public void Wrong_password_is_rejected()
    {
        var hash = _hasher.Hash(_password);

        _hasher.Verify(_password + "x", hash).ShouldBeFalse();
    }

    [Fact]
    public void Same_password_gives_different_hashes()
    {
        _hasher.Hash(_password).ShouldNotBe(_hasher.Hash(_password));
    }

    [Fact]
    public void Hash_states_its_algorithm_and_iterations()
    {
        _hasher.Hash(_password).ShouldStartWith("pbkdf2-sha256.600000.");
    }

    [Fact]
    public void Existing_iteration_count_with_unicode_password_remains_verifiable()
    {
        const string fixture = "Fixture-\u0639\u0631\u0628\u064a-42";
        byte[] salt = Enumerable.Range(0, 16).Select(index => (byte)index).ToArray();
        var expected = Rfc2898DeriveBytes.Pbkdf2(fixture, salt, 120_000, HashAlgorithmName.SHA256, 32);
        var stored = $"pbkdf2-sha256.120000.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(expected)}";
        _hasher.Verify(fixture, stored).ShouldBeTrue();
        _hasher.Verify(fixture + "x", stored).ShouldBeFalse();
    }

    [Fact]
    public void New_hash_has_exact_salt_and_digest_sizes()
    {
        var parts = _hasher.Hash(_password).Split('.');
        parts.Length.ShouldBe(4);
        parts[1].ShouldBe("600000");
        Convert.FromBase64String(parts[2]).Length.ShouldBe(16);
        Convert.FromBase64String(parts[3]).Length.ShouldBe(32);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a hash")]
    [InlineData("pbkdf2-sha256.0.AAAA.AAAA")]
    [InlineData("pbkdf2-sha256.600000.not-base64.AAAA")]
    public void Damaged_hash_is_rejected(string hash)
    {
        _hasher.Verify(_password, hash).ShouldBeFalse();
    }
}
