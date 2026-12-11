using Elmahata.Domain.Common;

namespace Elmahata.Domain.Customers;

/// <summary>A company-wide customer identity with an optional website account.</summary>
public class Customer : AuditableEntity
{
    public int Id { get; init; }

    public string FullName { get; set; } = string.Empty;

    public string SearchName { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public string NormalizedPhone { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}
