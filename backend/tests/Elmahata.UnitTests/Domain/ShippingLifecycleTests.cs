using Elmahata.Domain.Shipping;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class ShippingLifecycleTests
{
    private static readonly (ShippingStatus From, ShippingAction Action, ShippingStatus To)[] Allowed =
    [
        (ShippingStatus.None, ShippingAction.Create, ShippingStatus.Ready),
        (ShippingStatus.Ready, ShippingAction.Dispatch, ShippingStatus.Dispatched),
        (ShippingStatus.Ready, ShippingAction.Cancel, ShippingStatus.Cancelled),
        (ShippingStatus.Dispatched, ShippingAction.ConfirmDelivery, ShippingStatus.Delivered),
        (ShippingStatus.Dispatched, ShippingAction.Refuse, ShippingStatus.ReturnInTransit),
        (ShippingStatus.ReturnInTransit, ShippingAction.ReceiveReturn, ShippingStatus.Inspecting),
        (ShippingStatus.Inspecting, ShippingAction.ConfirmReturn, ShippingStatus.Returned),
    ];

    [Fact]
    public void Only_the_documented_transitions_are_allowed()
    {
        foreach (var status in Enum.GetValues<ShippingStatus>())
        {
            foreach (var action in Enum.GetValues<ShippingAction>())
            {
                var allowed = Allowed.Where(transition => transition.From == status && transition.Action == action).ToArray();
                if (allowed.Length == 0)
                {
                    Should.Throw<InvalidOperationException>(() => ShippingLifecycle.Transition(status, action));
                }
                else
                {
                    ShippingLifecycle.Transition(status, action).ShouldBe(allowed.Single().To);
                }
            }
        }
    }

    [Fact]
    public void Unknown_status_and_action_are_rejected()
    {
        Should.Throw<InvalidOperationException>(() => ShippingLifecycle.Transition((ShippingStatus)255, ShippingAction.Create));
        Should.Throw<InvalidOperationException>(() => ShippingLifecycle.Transition(ShippingStatus.Dispatched, (ShippingAction)255));
    }
}
