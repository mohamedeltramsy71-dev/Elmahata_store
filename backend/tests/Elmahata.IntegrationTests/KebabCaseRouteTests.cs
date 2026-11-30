using Elmahata.API.Common;
using Shouldly;

namespace Elmahata.IntegrationTests;

public class KebabCaseRouteTests
{
    [Theory]
    [InlineData("App", "app")]
    [InlineData("Auth", "auth")]
    [InlineData("ActivityLogs", "activity-logs")]
    public void Controller_name_becomes_a_route_segment(string controller, string segment)
    {
        new KebabCaseParameterTransformer().TransformOutbound(controller).ShouldBe(segment);
    }
}
