using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Security;
using Shouldly;

namespace Elmahata.UnitTests.Security;

public class TemporaryPasswordGeneratorTests
{
    private const int Samples = 500;

    private readonly TemporaryPasswordGenerator _generator = new();

    [Fact]
    public void Every_password_follows_the_rules_and_uses_only_clear_characters()
    {
        for (var sample = 0; sample < Samples; sample++)
        {
            var password = _generator.Create("cashier");

            password.Length.ShouldBe(TemporaryPasswordGenerator.Length);
            PasswordPolicy.Check(password, "cashier").ShouldBeEmpty();
            password.All(TemporaryPasswordGenerator.Characters.Contains).ShouldBeTrue();
        }
    }

    [Fact]
    public void Passwords_differ_from_each_other()
    {
        var passwords = Enumerable.Range(0, Samples)
            .Select(_ => _generator.Create("cashier"))
            .ToHashSet(StringComparer.Ordinal);

        passwords.Count.ShouldBe(Samples);
    }

    [Theory]
    [InlineData('0')]
    [InlineData('O')]
    [InlineData('1')]
    [InlineData('l')]
    [InlineData('I')]
    public void Confusing_characters_are_left_out(char confusing)
    {
        TemporaryPasswordGenerator.Characters.Contains(confusing).ShouldBeFalse();
    }
}
