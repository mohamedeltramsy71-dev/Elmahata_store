using System.Net;
using System.Net.Http.Headers;
using Elmahata.API.Security;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Security;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

public partial class PlatformQualityTests
{
    private static IEnumerable<string> DescribeMethods(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods
            .Select(method => $"{method} {endpoint.RoutePattern.RawText!.ToLowerInvariant()}");

    // Route constraints must be satisfied. A 401 from fallback authorization on
    // an unmatched URL does not prove the requested action is protected.
    private static IEnumerable<string> ProbePaths(RouteEndpoint endpoint)
    {
        var route = endpoint.RoutePattern.RawText!;
        var formats = route.Contains("regex(^(xlsx|pdf)$)", StringComparison.Ordinal)
            ? new[] { "xlsx", "pdf" } : new[] { "xlsx" };
        foreach (var format in formats)
        {
            yield return "/" + RouteParameter().Replace(route, match =>
            {
                var parameter = match.Value;
                if (parameter.Contains(":guid}", StringComparison.Ordinal))
                    return "11111111-1111-1111-1111-111111111111";
                if (parameter.Contains(":regex(^(xlsx|pdf)$)}", StringComparison.Ordinal)) return format;
                if (parameter.Contains(":regex(^print$)}", StringComparison.Ordinal)) return "print";
                if (parameter.Contains(':') &&
                    !parameter.EndsWith(":int}", StringComparison.Ordinal) &&
                    !parameter.EndsWith(":long}", StringComparison.Ordinal) &&
                    !parameter.EndsWith(":int:min(1)}", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Unreviewed route constraint: {parameter}");
                return "1";
            });
        }
    }

    [Fact]
    public async Task Every_mapped_api_route_has_the_expected_effective_authorization()
    {
        var provider = Factory.Services.GetRequiredService<IAuthorizationPolicyProvider>();
        var rows = new List<string>();
        var endpoints = Endpoints();
        endpoints.ShouldNotBeEmpty();
        foreach (var endpoint in endpoints)
        {
            var action = endpoint.Metadata.GetMetadata<ControllerActionDescriptor>().ShouldNotBeNull();
            var controller = action.ControllerTypeInfo.Name;
            var name = $"{controller}.{action.MethodInfo.Name}";
            var route = endpoint.RoutePattern.RawText!;
            var anonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            var data = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();
            var permissions = endpoint.Metadata.GetOrderedMetadata<HasPermissionAttribute>()
                .Select(x => x.Policy![HasPermissionAttribute.PolicyPrefix.Length..]).Distinct().Order().ToArray();
            var customer = endpoint.Metadata.GetMetadata<CustomerSessionRequiredAttribute>() is not null;
            var owner = data.Any(x => x.Policy == SecurityRegistration.WebStoreOwner);
            string rule;
            if (anonymous)
            {
                data.ShouldBeEmpty($"Anonymous action {name} must not override authorization.");
                endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>().ShouldBeEmpty();
                rule = AnonymousReason(route);
            }
            else
            {
                var effective = (await AuthorizationPolicy.CombineAsync(provider, data,
                    endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>())).ShouldNotBeNull();
                effective.Requirements.OfType<DenyAnonymousAuthorizationRequirement>().ShouldNotBeEmpty(name);
                effective.AuthenticationSchemes.Distinct().Order().ToArray().ShouldBe(
                    new[] { customer ? CustomerSessionAuthentication.SchemeName : JwtBearerDefaults.AuthenticationScheme });
                effective.Requirements.OfType<PermissionRequirement>().Select(x => x.PermissionCode)
                    .Distinct().Order().ToArray().ShouldBe(permissions);
                if (customer)
                {
                    permissions.ShouldBeEmpty(name);
                    owner.ShouldBeFalse(name);
                    rule = "Customer session; object ownership in service";
                }
                else
                {
                    effective.Requirements.OfType<PasswordChangedRequirement>().ShouldNotBeEmpty(name);
                    owner.ShouldBe(controller is "WebStaffController" or "WebStoreSettingsController", name);
                    var ownerClaim = effective.Requirements.OfType<ClaimsAuthorizationRequirement>().Any(r =>
                        r.ClaimType == TokenClaims.UserType && r.AllowedValues is not null &&
                        r.AllowedValues.SequenceEqual(new[] { nameof(UserType.Owner) }));
                    ownerClaim.ShouldBe(owner, name);
                    if (permissions.Length == 0) SignedInOnlyActions.ShouldContain(name);
                    var beforePassword = endpoint.Metadata.GetMetadata<AllowBeforePasswordChangeAttribute>() is not null;
                    beforePassword.ShouldBe(SignedInOnlyActions.Contains(name), name);
                    rule = (owner ? "Owner + " : "") + (permissions.Length == 0
                        ? "Staff self-service; temporary password allowed"
                        : "Staff: " + string.Join(", ", permissions));
                }
            }
            if (route.StartsWith("api/v1/web-admin/", StringComparison.OrdinalIgnoreCase))
            {
                anonymous.ShouldBeFalse(name);
                customer.ShouldBeFalse(name);
                permissions.ShouldNotBeEmpty(name);
            }
            foreach (var method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods)
                rows.Add($"| {method} | `{route.Replace("|", "\\|")}` | `{name}` | {rule} |");
        }
        rows.Count.ShouldBe(rows.Distinct().Count());
        // Only the local readiness runner sets this path; CI normally runs the same
        // assertions without exporting an artifact.
        var reportPath = Environment.GetEnvironmentVariable("ELMAHATA_D1_ROUTE_REPORT");
        if (!string.IsNullOrWhiteSpace(reportPath))
        {
            File.WriteAllLines(reportPath, new[]
            {
                "| Method | Route template | Action | Effective authorization / anonymous reason |",
                "|---|---|---|---|"
            }.Concat(rows.Order(StringComparer.Ordinal)));
        }
    }

    private static string AnonymousReason(string route)
    {
        var path = route.ToLowerInvariant();
        if (path == "api/v1/app/info") return "Public app compatibility metadata";
        if (path.StartsWith("api/v1/auth/") || path.StartsWith("api/v1/store/auth/"))
            return "Authentication bootstrap / credential or proof flow";
        if (path.StartsWith("api/v1/store/orders") || path.StartsWith("api/v1/store/cart") ||
            path.StartsWith("api/v1/store/checkout"))
            return "Guest/customer ownership or order-grant/proof flow; D2+ review";
        if (path == "api/v1/store/contact/{id:guid}") return "Contact receipt capability; D2+ review";
        return "Public published storefront content or contact submission";
    }

    [Theory]
    [InlineData(UserType.DesktopStaff)]
    [InlineData(UserType.WebStaff)]
    public async Task Staff_without_permissions_cannot_execute_any_privileged_route(UserType userType)
    {
        await SeedAsync();
        var staff = await AddStaffAsync(userType);
        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            StaffTestSession.Issue(Factory.Services, staff).Value);
        using var self = await client.GetAsync("/api/v1/auth/me", Token);
        self.StatusCode.ShouldBe(HttpStatusCode.OK);
        var denied = new List<string>();
        foreach (var endpoint in Endpoints().Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is null))
        {
            var customer = endpoint.Metadata.GetMetadata<CustomerSessionRequiredAttribute>() is not null;
            if (!customer && endpoint.Metadata.GetMetadata<HasPermissionAttribute>() is null) continue;
            var expected = customer ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden;
            foreach (var method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods)
            foreach (var path in ProbePaths(endpoint))
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), path);
                using var response = await client.SendAsync(request, Token);
                if (response.StatusCode != expected)
                    denied.Add($"{method} {path}: expected {(int)expected}, got {(int)response.StatusCode}");
            }
        }
        denied.ShouldBeEmpty();
    }

    [Fact]
    public async Task Valid_customer_session_cannot_open_any_staff_route()
    {
        await SeedAsync();
        string access;
        await using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var tokens = scope.ServiceProvider.GetRequiredService<IRefreshTokenGenerator>();
            var customer = new Customer
            {
                FullName = "D1 Fixture", SearchName = "D1 FIXTURE",
                Phone = "+201012345678", NormalizedPhone = "+201012345678"
            };
            db.Customers.Add(customer);
            await db.SaveChangesAsync(Token);
            access = tokens.Create();
            var now = Factory.Clock.UtcNow;
            db.RefreshTokens.Add(new RefreshToken
            {
                CustomerAccount = new CustomerAccount { CustomerId = customer.Id, Email = "d1@example.test" },
                TokenHash = tokens.Hash(tokens.Create()), AccessTokenHash = tokens.Hash(access),
                CreatedAtUtc = now, ExpiresAtUtc = now.AddHours(2), AccessExpiresAtUtc = now.AddHours(1),
            });
            await db.SaveChangesAsync(Token);
        }
        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        using var self = await client.GetAsync("/api/v1/store/me/addresses", Token);
        self.StatusCode.ShouldBe(HttpStatusCode.OK);
        var denied = new List<string>();
        foreach (var endpoint in Endpoints().Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is null &&
                     e.Metadata.GetMetadata<CustomerSessionRequiredAttribute>() is null))
        {
            foreach (var method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods)
            foreach (var path in ProbePaths(endpoint))
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), path);
                using var response = await client.SendAsync(request, Token);
                if (response.StatusCode != HttpStatusCode.Unauthorized)
                    denied.Add($"{method} {path}: {(int)response.StatusCode}");
            }
        }
        denied.ShouldBeEmpty();
    }
}
