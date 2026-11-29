namespace Elmahata.Application.Authorization;

/// <summary>The roles created by the system.</summary>
public static class SystemRoles
{
    /// <summary>One per scope. It always has every permission of its scope.</summary>
    public const string Owner = "Owner";

    /// <summary>A starting template that the owner can change.</summary>
    public const string Cashier = "Cashier";

    public static IReadOnlyList<string> CashierPermissions { get; } =
    [
        "Shifts.View",
        "Shifts.Open",
        "Shifts.Close",
        "Terminals.View",
        "Printing.Use",
        "Products.View",
        "Sales.View",
        "Sales.Create",
        "Sales.Print",
        "Customers.View",
        "Customers.Create",
    ];
}
