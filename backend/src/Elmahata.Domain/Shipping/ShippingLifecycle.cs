namespace Elmahata.Domain.Shipping;

public enum ShippingStatus : byte
{
    None = 0,
    Ready = 1,
    Dispatched,
    Delivered,
    ReturnInTransit,
    Inspecting,
    Returned,
    Cancelled,
}

public enum ShippingAction : byte
{
    Create = 1,
    Dispatch,
    Cancel,
    ConfirmDelivery,
    Refuse,
    ReceiveReturn,
    ConfirmReturn,
}

public static class ShippingLifecycle
{
    public static ShippingStatus Transition(ShippingStatus status, ShippingAction action) => (status, action) switch
    {
        (ShippingStatus.None, ShippingAction.Create) => ShippingStatus.Ready,
        (ShippingStatus.Ready, ShippingAction.Dispatch) => ShippingStatus.Dispatched,
        (ShippingStatus.Ready, ShippingAction.Cancel) => ShippingStatus.Cancelled,
        (ShippingStatus.Dispatched, ShippingAction.ConfirmDelivery) => ShippingStatus.Delivered,
        (ShippingStatus.Dispatched, ShippingAction.Refuse) => ShippingStatus.ReturnInTransit,
        (ShippingStatus.ReturnInTransit, ShippingAction.ReceiveReturn) => ShippingStatus.Inspecting,
        (ShippingStatus.Inspecting, ShippingAction.ConfirmReturn) => ShippingStatus.Returned,
        _ => throw new InvalidOperationException($"Shipping action {action} is invalid in status {status}."),
    };
}
