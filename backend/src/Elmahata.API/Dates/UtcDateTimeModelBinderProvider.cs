using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Elmahata.API.Dates;

internal sealed class UtcDateTimeModelBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // A body is read as a whole by the JSON converter.
        var applies = context.Metadata.UnderlyingOrModelType == typeof(DateTime)
            && context.BindingInfo.BindingSource != BindingSource.Body;

        return applies ? new UtcDateTimeModelBinder() : null;
    }
}
