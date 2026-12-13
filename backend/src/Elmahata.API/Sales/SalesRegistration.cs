using Elmahata.Application.Customers;
using Elmahata.Application.Sales;

namespace Elmahata.API.Sales;

internal static class SalesRegistration
{
    public static IServiceCollection AddSales(this IServiceCollection services)
    {
        services.AddScoped<CustomerService>();
        services.AddScoped<CustomerLedgerWriter>();
        services.AddScoped<CustomerPaymentService>();
        services.AddScoped<CustomerStatementReader>();
        services.AddScoped<CashierStockReader>();
        services.AddScoped<CashierItemReader>();
        services.AddScoped<SalePreviewService>();
        services.AddScoped<CashierPromotionPricing>();
        services.AddScoped<SaleShiftResolver>();
        services.AddScoped<SaleStockReader>();
        services.AddScoped<SalePostingPayments>();
        services.AddScoped<SalePostingService>();
        services.AddScoped<SaleInvoiceReader>();
        services.AddScoped<SaleDocumentReader>();
        services.AddScoped<SaleMovementReader>();
        services.AddScoped<SaleCorrectionLocks>();
        services.AddScoped<SaleReturnPreparation>();
        services.AddScoped<SaleReturnStockWriter>();
        services.AddScoped<SaleRefundWriter>();
        services.AddScoped<SaleReturnService>();
        services.AddScoped<SaleCancellationService>();

        return services;
    }
}
