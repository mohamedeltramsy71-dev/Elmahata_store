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
