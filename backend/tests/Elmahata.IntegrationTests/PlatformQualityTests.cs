using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Elmahata.API.Controllers;
using Elmahata.API.Security;
using Elmahata.Application.Authorization;
using Elmahata.IntegrationTests.Support;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>
/// Gates for the whole API: every endpoint is protected, and every permission code that an
/// endpoint asks for exists in the catalog.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public partial class PlatformQualityTests : AccessTest
{
    // The only endpoints a client may call without signing in.
    private static readonly string[] AnonymousEndpoints =
    [
        "GET api/v1/app/info",
        "POST api/v1/auth/login",
        "POST api/v1/auth/refresh",
        "POST api/v1/auth/logout",
        "POST api/v1/store/auth/signup-proof",
        "POST api/v1/store/auth/register",
        "POST api/v1/store/auth/login",
        "POST api/v1/store/auth/google",
        "POST api/v1/store/auth/forgot-password",
        "POST api/v1/store/auth/reset-password",
        "POST api/v1/store/auth/refresh",
        "POST api/v1/store/auth/logout",
        "GET api/v1/store/categories",
        "GET api/v1/store/products",
        "GET api/v1/store/products/{slug}",
        "GET api/v1/store/products/{slug}/reviews",
        "GET api/v1/store/reviews",
        "GET api/v1/store/pages",
        "GET api/v1/store/pages/{slug}",
        "GET api/v1/store/videos",
        "GET api/v1/store/contact",
        "POST api/v1/store/contact",
        "GET api/v1/store/contact/{id:guid}",
        "GET api/v1/store/orders/{id:guid}/tracking",
        "GET api/v1/store/orders/{id:guid}/review-products",
        "POST api/v1/store/orders/{id:guid}/request-code",
        "POST api/v1/store/orders/{id:guid}/verify-code",
        "POST api/v1/store/orders/{id:guid}/tracking-grant",
        "POST api/v1/store/orders/{id:guid}/reviews",
        "GET api/v1/store/suggestions",
        "GET api/v1/store/products/{listingid:long}/images",
        "GET api/v1/store/images/{id:long}",
        "GET api/v1/store/images/{id:long}/variants/{width:int}",
        "GET api/v1/store/cart",
        "POST api/v1/store/checkout/quote",
        "POST api/v1/store/orders",
        "GET api/v1/store/orders/{id:guid}",
        "GET api/v1/store/orders/{id:guid}/payment-proofs",
        "GET api/v1/store/orders/{id:guid}/payment-wallets",
        "POST api/v1/store/orders/{id:guid}/payment-proofs",
        "POST api/v1/store/orders/{id:guid}/cancel",
        "POST api/v1/store/orders/{id:guid}/accept-quote",
        "POST api/v1/store/checkout/quote/{id:guid}/validate",
        "GET api/v1/store/cart/suggestions",
        "PUT api/v1/store/cart/items/{id:long}",
        "DELETE api/v1/store/cart/items/{id:long}",
    ];

    // The only endpoints that need no permission, just a signed-in user.
    private static readonly string[] SignedInOnlyActions =
    [
        "AuthController.ChangePassword",
        "AuthController.Me",
    ];

    public PlatformQualityTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public void Every_action_asks_for_a_permission_or_is_a_declared_exception()
    {
        var unprotected = new List<string>();

        foreach (var (type, method) in Actions())
        {
            var name = $"{type.Name}.{method.Name}";
            var anonymous = Has<AllowAnonymousAttribute>(type, method);
            var permission = Has<HasPermissionAttribute>(type, method);

            var customer = Has<CustomerSessionRequiredAttribute>(type, method);
            if ((anonymous && (permission || customer)) || (permission && customer))
            {
                unprotected.Add($"{name}: conflicting authorization models");
            }
            else if (anonymous)
            {
                // Checked against the route table in the next test.
            }
            else if (!permission && !customer && !SignedInOnlyActions.Contains(name))
            {
                unprotected.Add($"{name}: no permission");
            }
        }

        unprotected.ShouldBeEmpty();
    }

    [Fact]
    public void Signed_in_only_actions_are_the_declared_ones()
    {
        var found = Actions()
            .Where(action => !Has<AllowAnonymousAttribute>(action.Type, action.Method)
                && !Has<HasPermissionAttribute>(action.Type, action.Method)
                && !Has<CustomerSessionRequiredAttribute>(action.Type, action.Method))
            .Select(action => $"{action.Type.Name}.{action.Method.Name}")
            .Order()
            .ToList();

        found.ShouldBe(SignedInOnlyActions.Order().ToList());
    }

    [Fact]
    public void Every_permission_code_an_endpoint_asks_for_is_in_the_catalog()
    {
        var catalog = PermissionCatalog.All.Select(item => item.Code).ToHashSet(StringComparer.Ordinal);
        var unknown = new List<string>();

        foreach (var (type, method) in Actions())
        {
            foreach (var attribute in Attributes<HasPermissionAttribute>(type, method))
            {
                var code = attribute.Policy![HasPermissionAttribute.PolicyPrefix.Length..];

                if (!catalog.Contains(code))
                {
                    unknown.Add($"{type.Name}.{method.Name}: {code}");
                }
            }
        }

        unknown.ShouldBeEmpty();
    }

    [Fact]
    public void Anonymous_endpoints_are_exactly_the_declared_ones()
    {
        var anonymous = Endpoints()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .SelectMany(DescribeMethods)
            .Order()
            .ToList();

        anonymous.ShouldBe(AnonymousEndpoints.Order().ToList());
    }

    [Fact]
    public async Task Every_other_endpoint_refuses_a_request_without_a_token()
    {
        var protectedEndpoints = Endpoints()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .ToList();
        protectedEndpoints.ShouldNotBeEmpty();
        using var client = Factory.CreateClient();
        var answered = new List<string>();

        foreach (var endpoint in protectedEndpoints)
        {
            foreach (var method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods)
            foreach (var path in ProbePaths(endpoint))
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));
                using var response = await client.SendAsync(request, Token);
                if (response.StatusCode != HttpStatusCode.Unauthorized)
                    answered.Add($"{method} {path}: {(int)response.StatusCode}");
            }
        }

        answered.ShouldBeEmpty();
    }

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex RouteParameter();

    private static IEnumerable<(Type Type, MethodInfo Method)> Actions() =>
        typeof(ApiControllerBase).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(ControllerBase).IsAssignableFrom(type))
            .SelectMany(type => type
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(method => method.GetCustomAttributes<HttpMethodAttribute>(inherit: true).Any())
                .Select(method => (type, method)));

    private static bool Has<T>(Type type, MethodInfo method)
        where T : Attribute =>
        Attributes<T>(type, method).Any();

    private static IEnumerable<T> Attributes<T>(Type type, MethodInfo method)
        where T : Attribute =>
        method.GetCustomAttributes<T>(inherit: true)
            .Concat(type.GetCustomAttributes<T>(inherit: true));

    private List<RouteEndpoint> Endpoints() =>
        Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText!.StartsWith("api/", StringComparison.OrdinalIgnoreCase))
            .ToList();

    private static string Describe(RouteEndpoint endpoint) =>
        $"{endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.First()} "
        + endpoint.RoutePattern.RawText!.ToLowerInvariant();
}
