namespace Elmahata.API.Dates;

internal static class UtcDateRegistration
{
    /// <summary>Every time the API reads or writes is in UTC.</summary>
    public static IMvcBuilder AddUtcDates(this IMvcBuilder builder) => builder
        .AddMvcOptions(options => options.ModelBinderProviders.Insert(0, new UtcDateTimeModelBinderProvider()))
        .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new UtcDateTimeJsonConverter()));
}
