using Elmahata.API.Controllers;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace Elmahata.ArchitectureTests;

public class ControllerConventionTests
{
    [Fact]
    public void Every_controller_derives_from_the_api_base_class()
    {
        var unversioned = typeof(ApiControllerBase).Assembly.GetTypes()
            .Where(type => !type.IsAbstract
                && typeof(ControllerBase).IsAssignableFrom(type)
                && !typeof(ApiControllerBase).IsAssignableFrom(type))
            .Select(type => type.FullName);

        unversioned.ShouldBeEmpty();
    }
}
