using Elmahata.Domain.Common;
using Elmahata.Domain.Identity;

namespace Elmahata.Domain.Customers;

/// <summary>A website sign in account. It has no roles and no staff permissions.</summary>
public class CustomerAccount : LoginAccount, ISoftDelete
{
    public int Id { get; set; }

    /// <summary>The customer identity linked to this website account.</summary>
    public int CustomerId { get; set; }

    public string Email { get; set; } = string.Empty;

    public bool IsDeleted { get; set; }

    public DateTime? DeletedAtUtc { get; set; }
}
