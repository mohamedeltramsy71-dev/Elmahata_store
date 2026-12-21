using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.WebStore;
using Elmahata.Domain.Customers;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class WebCustomerTests(ApiFactory factory) : AccessTest(factory)
{
    private const string Password = "Customer92Password";
    private const string Email = "customer@example.test";
    private const string Phone = "01012345678";

    [Fact]
    public async Task Existing_customer_requires_both_proofs_and_existing_account_is_not_linked_by_email()
    {
        var provider = new TestProof();
        var google = new TestGoogle();
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customer = new Customer
        {
            FullName = "Original name", SearchName = "ORIGINAL NAME", Phone = Phone, NormalizedPhone = "+201012345678",
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync(Token);
        var service = Accounts(scope.ServiceProvider, provider, google);
        (await service.BeginSignupAsync(new() { Email = Email, Phone = Phone }, Token)).IsSuccess.ShouldBeTrue();
        var request = Registration(Email, provider);
        (await service.RegisterAsync(Registration(Email, provider, useWrongPhoneProof: true), Token)).IsFailure.ShouldBeTrue();
        var registered = await service.RegisterAsync(request, Token);
        registered.IsSuccess.ShouldBeTrue();
        var account = await db.CustomerAccounts.SingleAsync(Token);
        account.CustomerId.ShouldBe(customer.Id);
        customer.FullName.ShouldBe("Original name");
        (await service.RegisterAsync(request, Token)).IsFailure.ShouldBeTrue();
        (await service.GoogleAsync("verified", Token)).IsFailure.ShouldBeTrue();
        (await service.LinkGoogleAsync(account.Id, "verified", Token)).IsSuccess.ShouldBeTrue();
        (await service.GoogleAsync("verified", Token)).IsSuccess.ShouldBeTrue();
        (await db.Users.CountAsync(Token)).ShouldBe(0);
    }

    [Fact]
    public async Task Reset_is_single_use_and_revokes_the_preexisting_customer_sessions()
    {
        var provider = new TestProof();
        CustomerSession registered;
        await using (var scope = CreateScope())
        {
            var service = Accounts(scope.ServiceProvider, provider, new TestGoogle());
            await service.BeginSignupAsync(new() { Email = Email, Phone = Phone }, Token);
            registered = (await service.RegisterAsync(Registration(Email, provider), Token)).Value;
            await service.ForgotAsync(Email, Token);
        }

        await using (var scope = CreateScope())
        {
            var service = Accounts(scope.ServiceProvider, provider, new TestGoogle());
            (await service.ResetAsync(new() { Token = provider.Email, Password = "Replacement777" }, Token)).IsSuccess.ShouldBeTrue();
            (await service.ResetAsync(new() { Token = provider.Email, Password = "OtherPassword888" }, Token)).IsFailure.ShouldBeTrue();
            (await service.LoginAsync(new() { Email = Email, Password = Password }, Token)).IsFailure.ShouldBeTrue();
            (await service.LoginAsync(new() { Email = Email, Password = "Replacement777" }, Token)).IsSuccess.ShouldBeTrue();
            var sessions = scope.ServiceProvider.GetRequiredService<CustomerSessions>();
            (await sessions.ResolveAsync(registered.AccessToken, Token)).ShouldBeNull();
            (await sessions.RefreshAsync(registered.RefreshToken, Token)).IsFailure.ShouldBeTrue();
        }
    }

    [Fact]
    public async Task Customer_and_staff_tokens_are_isolated_and_addresses_are_account_owned()
    {
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        var first = await RegisterAsync(Email, Phone);
        var second = await RegisterAsync("second@example.test", "01123456789");
        using var client = Factory.CreateClient();
        const string route = "/api/v1/store/me/addresses";
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var governorate = await db.Governorates.Where(row => row.IsActive).Select(row => row.Id).FirstAsync(Token);
        var staffToken = scope.ServiceProvider.GetRequiredService<ITokenService>().CreateAccessToken(owner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staffToken.Value);
        (await client.GetAsync(route, Token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", first.AccessToken);
        (await client.GetAsync("/api/v1/auth/me", Token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var request = new WebAddressRequest
        {
            Label = "Home", RecipientName = "Recipient", Phone = Phone, WhatsApp = Phone,
            GovernorateId = governorate, City = "City", Address = "Address", IsDefault = true,
        };
        using var created = await client.PostAsJsonAsync(route, request, Token);
        created.StatusCode.ShouldBe(HttpStatusCode.OK);
        var item = (await created.Content.ReadFromJsonAsync<WebAddressDetails>(Token))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", second.AccessToken);
        (await client.GetFromJsonAsync<WebAddressDetails[]>(route, Token)).ShouldBeEmpty();
        (await client.DeleteAsync($"{route}/{item.Id}", Token)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.PutAsJsonAsync($"{route}/{item.Id}", new WebAddressRequest
            {
                Label = request.Label, RecipientName = request.RecipientName, Phone = request.Phone,
                WhatsApp = request.WhatsApp, GovernorateId = request.GovernorateId, City = request.City,
                Address = request.Address, IsDefault = request.IsDefault, RowVersion = item.RowVersion,
            }, Token))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private async Task<CustomerSession> RegisterAsync(string email, string phone)
    {
        await using var scope = CreateScope();
        var delivery = new TestProof();
        var service = Accounts(scope.ServiceProvider, delivery, new TestGoogle());
        await service.BeginSignupAsync(new() { Email = email, Phone = phone }, Token);
        return (await service.RegisterAsync(Registration(email, delivery), Token)).Value;
    }

    private static CustomerAccounts Accounts(IServiceProvider service, TestProof proof, TestGoogle google) =>
        ActivatorUtilities.CreateInstance<CustomerAccounts>(service, proof, google);

    private static CustomerRegistration Registration(string email, TestProof proof, bool useWrongPhoneProof = false) =>
        new()
        {
            Email = email, EmailProof = proof.Email, PhoneProof = useWrongPhoneProof ? proof.Email : proof.Phone,
            FullName = "New Name", Password = Password,
        };

    private sealed class TestProof : ICustomerProofDelivery
    {
        public string Email { get; private set; } = string.Empty;
        public string Phone { get; private set; } = string.Empty;

        public Task SendEmailAsync(string email, string purpose, string token, CancellationToken cancellationToken)
        {
            Email = token;
            return Task.CompletedTask;
        }

        public Task SendPhoneAsync(string phone, string token, CancellationToken cancellationToken)
        {
            Phone = token;
            return Task.CompletedTask;
        }
    }

    private sealed class TestGoogle : ICustomerGoogleVerifier
    {
        public Task<CustomerGoogleIdentity?> VerifyAsync(string token, CancellationToken cancellationToken) =>
            Task.FromResult<CustomerGoogleIdentity?>(token == "verified" ? new("test-google-subject", Email) : null);
    }
}
