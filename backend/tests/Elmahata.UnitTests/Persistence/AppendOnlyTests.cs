using Elmahata.Domain.Activity;
using Elmahata.Domain.Common;
using Shouldly;

namespace Elmahata.UnitTests.Persistence;

public class AppendOnlyTests
{
    [Fact]
    public void Rejection_names_the_entity()
    {
        using var context = TestDbContext.Create();
        var log = new ActivityLog { Id = 1 };
        context.Attach(log);
        context.Remove(log);

        var exception = Should.Throw<InvalidOperationException>(() => context.SaveChanges());

        exception.Message.ShouldBe("ActivityLog is append only and cannot be changed or deleted.");
    }

    [Fact]
    public void Only_the_expected_entities_are_append_only()
    {
        var names = AppendOnlyTypes().Select(type => type.Name).Order().ToArray();

        names.ShouldBe(new[]
        {
            "ActivityLog", "AdvanceDeduction", "BenefitEvent", "CarrierEntry", "CarrierSettlement", "CarrierSettlementAllocation",
            "CouponDistribution", "CouponRecipient", "CustomerEntry",
            "DiscountAllocation", "EmployeeAdvance", "Expense", "FinanceActivation", "MoneyEntry", "MoneyTransaction",
            "PayrollPayment", "PayrollRun", "PriceDocument", "PriceLine", "SalaryTerm",
            "ServiceDayClosureRevision", "ServiceOperation", "ServiceTopUp",
            "ShippingCustomerEffect", "ShippingEvent", "StockMovement", "SupplierEntry", "WebCorrection", "WebFulfillment", "WebFulfillmentLine", "WebFulfillmentUnit", "WebOrderEvent", "WebPaymentProofEvent", "WebPriceReturn", "WebReceipt", "WebRefundDue", "WebRefundPayment", "WebReturnLine", "WebReturnUnit",
        });
    }

    [Fact]
    public void Append_only_entity_is_never_updatable_or_soft_deletable()
    {
        var conflicting = AppendOnlyTypes()
            .Where(type => typeof(ISoftDelete).IsAssignableFrom(type)
                || typeof(AuditableEntity).IsAssignableFrom(type))
            .Select(type => type.Name)
            .ToArray();

        conflicting.ShouldBeEmpty();
    }

    private static IEnumerable<Type> AppendOnlyTypes() =>
        typeof(IAppendOnly).Assembly
            .GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false }
                && typeof(IAppendOnly).IsAssignableFrom(type));
}
