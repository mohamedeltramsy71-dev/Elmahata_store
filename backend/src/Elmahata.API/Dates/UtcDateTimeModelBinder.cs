using Elmahata.Application.Common;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Elmahata.API.Dates;

/// <summary>
/// Reads the times of a query or a route in UTC. The framework's own binder would turn them
/// into the local time of the server.
/// </summary>
internal sealed class UtcDateTimeModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        ArgumentNullException.ThrowIfNull(bindingContext);

        var name = bindingContext.ModelName;
        var value = bindingContext.ValueProvider.GetValue(name);

        if (value == ValueProviderResult.None)
        {
            return Task.CompletedTask;
        }

        bindingContext.ModelState.SetModelValue(name, value);
        var text = value.FirstValue;

        // An empty filter means no filter.
        if (string.IsNullOrEmpty(text) && bindingContext.ModelMetadata.IsReferenceOrNullableType)
        {
            bindingContext.Result = ModelBindingResult.Success(null);
        }
        else if (UtcDateTimeText.TryParse(text, out var utc))
        {
            bindingContext.Result = ModelBindingResult.Success(utc);
        }
        else
        {
            bindingContext.ModelState.TryAddModelError(name, ValidationMessages.DateTimeWithZone);
        }

        return Task.CompletedTask;
    }
}
