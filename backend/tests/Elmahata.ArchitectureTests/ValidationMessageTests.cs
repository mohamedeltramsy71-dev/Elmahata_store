using System.ComponentModel.DataAnnotations;
using Elmahata.API.Controllers;
using Elmahata.Application.Authentication;
using Shouldly;

namespace Elmahata.ArchitectureTests;

public class ValidationMessageTests
{
    [Fact]
    public void Every_validation_attribute_names_its_message()
    {
        var unnamed =
            from type in new[] { typeof(LoginRequest).Assembly, typeof(ApiControllerBase).Assembly }
                .SelectMany(assembly => assembly.GetTypes())
            from property in type.GetProperties()
            from attribute in property.GetCustomAttributes(typeof(ValidationAttribute), inherit: true)
                .Cast<ValidationAttribute>()
            where string.IsNullOrWhiteSpace(attribute.ErrorMessage)
            select $"{type.Name}.{property.Name}: {attribute.GetType().Name}";

        unnamed.ShouldBeEmpty();
    }
}
