using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Payments;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Payments;

/// <summary>Adding and updating payment methods while protecting the system Cash method.</summary>
public sealed class PaymentMethodService
{
    private readonly IAppDbContext _context;
    private readonly IActivityLogger _activity;

    public PaymentMethodService(IAppDbContext context, IActivityLogger activity)
    {
        _context = context;
        _activity = activity;
    }

    public async Task<Result<PaymentMethodDetails>> CreateAsync(
        CreatePaymentMethodRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var name = request.Name.Trim();

        if (await IsNameTakenAsync(name, exceptId: null, cancellationToken))
        {
            return Result<PaymentMethodDetails>.Failure(PaymentMethodErrors.NameTaken);
        }

        var method = new PaymentMethod
        {
            Name = name,
            Kind = request.Kind,
            IsSystem = false,
            DisplayOrder = request.DisplayOrder,
        };

        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            _context.PaymentMethods.Add(method);
            await _context.SaveChangesAsync(cancellationToken);
            Record(
                ActivityActions.PaymentMethodCreated,
                method.Id,
                oldValues: null,
                newValues: PaymentMethodSnapshot.Of(method));
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return Result<PaymentMethodDetails>.Success(PaymentMethodDetails.Of(method));
    }

    public async Task<Result<PaymentMethodDetails>> UpdateAsync(
        int id,
        UpdatePaymentMethodRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var method = await _context.PaymentMethods
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (method is null)
        {
            return Result<PaymentMethodDetails>.Failure(PaymentMethodErrors.NotFound);
        }

        var name = request.Name.Trim();
        var isActive = request.IsActive ?? method.IsActive;

        if (method.IsSystem
            && (!string.Equals(method.Name, name, StringComparison.Ordinal)
                || method.Kind != request.Kind
                || !isActive))
        {
            return Result<PaymentMethodDetails>.Failure(PaymentMethodErrors.SystemLocked);
        }

        if (await IsNameTakenAsync(name, exceptId: id, cancellationToken))
        {
            return Result<PaymentMethodDetails>.Failure(PaymentMethodErrors.NameTaken);
        }

        var before = PaymentMethodSnapshot.Of(method);

        method.Name = name;
        method.Kind = request.Kind;
        method.IsActive = isActive;
        method.DisplayOrder = request.DisplayOrder;

        var after = PaymentMethodSnapshot.Of(method);

        if (after != before)
        {
            Record(ActivityActions.PaymentMethodUpdated, id, before, after);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return Result<PaymentMethodDetails>.Success(PaymentMethodDetails.Of(method));
    }

    private Task<bool> IsNameTakenAsync(string name, int? exceptId, CancellationToken cancellationToken) =>
        _context.PaymentMethods.AnyAsync(
            item => item.Name == name && item.Id != exceptId,
            cancellationToken);

    private void Record(string action, int methodId, object? oldValues, object? newValues) =>
        _activity.Add(new ActivityEntry(
            action,
            ActivityEntityTypes.PaymentMethod,
            methodId.ToString(CultureInfo.InvariantCulture))
        {
            OldValues = oldValues,
            NewValues = newValues,
        });
}
