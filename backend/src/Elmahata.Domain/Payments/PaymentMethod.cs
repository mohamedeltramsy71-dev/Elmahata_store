using Elmahata.Domain.Common;

namespace Elmahata.Domain.Payments;

/// <summary>Payment method used across purchases, sales, and expenses (cash, wallets, etc.).</summary>
public class PaymentMethod : AuditableEntity
{
    public int Id { get; init; }

    public string Name { get; set; } = null!;

    public PaymentMethodKind Kind { get; set; }

    /// <summary>System methods (Cash) cannot be deactivated or renamed.</summary>
    public bool IsSystem { get; init; }

    public bool IsActive { get; set; } = true;

    public int DisplayOrder { get; set; }
}
