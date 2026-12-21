using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.ArchitectureTests;

public sealed class WebCustomerValidationTests
{
    [Fact]
    public void Mvc_validates_customer_requests_without_throwing()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddControllers();
        using var provider = services.BuildServiceProvider();
        var validator = provider.GetRequiredService<IObjectModelValidator>();
        var http = new DefaultHttpContext { RequestServices = provider };

        object[] invalidRequests =
        [
            new CustomerSignupRequest(), new CustomerRegistration(), new CustomerLogin(), new GoogleLogin(),
            new CustomerForgotPassword(), new CustomerResetPassword(), new WebAddressRequest(),
        ];
        foreach (var request in invalidRequests)
        {
            var context = new ActionContext(http, new RouteData(), new ActionDescriptor(), new ModelStateDictionary());
            validator.Validate(context, null, "", request);
            context.ModelState.IsValid.ShouldBeFalse(request.GetType().Name);
        }

        var valid = new ActionContext(http, new RouteData(), new ActionDescriptor(), new ModelStateDictionary());
        validator.Validate(valid, null, "", new WebAddressRequest
        {
            Label = "Home", RecipientName = "Recipient", Phone = "01012345678", WhatsApp = "01012345678",
            GovernorateId = 1, City = "City", Address = "Address", IsDefault = true,
        });
        valid.ModelState.IsValid.ShouldBeTrue();
    }
}
