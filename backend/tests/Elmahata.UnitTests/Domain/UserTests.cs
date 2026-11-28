using Elmahata.Domain.Identity;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class UserTests
{
    [Fact]
    public void User_name_is_trimmed_and_lower_cased()
    {
        var user = new User { UserName = "  Ahmed.Ali " };

        user.UserName.ShouldBe("ahmed.ali");
    }
}
