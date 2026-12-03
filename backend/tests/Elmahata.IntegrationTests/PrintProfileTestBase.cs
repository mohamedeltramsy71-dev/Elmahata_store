using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Domain.Activity;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>What the tests of print templates share.</summary>
public abstract class PrintProfileTestBase : AccessTest
{
    protected const string Profiles = "/api/v1/print-profiles";

    protected PrintProfileTestBase(ApiFactory factory)
        : base(factory)
    {
    }

    protected static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    protected static async Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Token);

    protected static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await BodyAsync(response)).GetProperty("code").GetString();

    protected static async Task ShouldRefuseFieldAsync(HttpResponseMessage response, string field)
    {
        response.StatusCode.ShouldBe(System.Net.HttpStatusCode.BadRequest);
        (await BodyAsync(response)).GetProperty("errors")
            .TryGetProperty(field, out _).ShouldBeTrue();
    }

    // A receipt template that is valid, with the changes the test wants.
    protected static Dictionary<string, object?> ReceiptBody(
        string name = "Receipt A",
        bool showLogo = false,
        string? footerNote = "Thanks",
        byte copies = 1,
        bool? isActive = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["name"] = name,
            ["widthMm"] = 58,
            ["receipt"] = new
            {
                showLogo,
                showStoreName = true,
                showBranchAddress = true,
                showPhone = true,
                showCashierName = true,
                showCustomerName = false,
                showWarrantyTerms = false,
                footerNote,
                fontSize = 9,
                copies,
            },
        };

        if (isActive is not null)
        {
            body["isActive"] = isActive;
        }

        return body;
    }

    protected static Dictionary<string, object?> LabelBody(
        string name = "Label A",
        byte labelsPerRow = 1,
        bool? isActive = null,
        decimal width = 40,
        decimal? height = 30)
    {
        var body = new Dictionary<string, object?>
        {
            ["name"] = name,
            ["widthMm"] = width,
            ["heightMm"] = height,
            ["barcodeLabel"] = new
            {
                marginTopMm = 1,
                marginLeftMm = 1.5m,
                barcodeHeightMm = 12,
                symbology = "Code128",
                codeSource = "Barcode",
                showItemName = true,
                showItemCode = false,
                showPrice = true,
                showStoreName = true,
                storeNameText = "  ELmahata Store ",
                fontName = "Arial",
                titleFontSize = 7,
                itemNameFontSize = 6,
                codeFontSize = 6,
                priceFontSize = 8,
                labelsPerRow,
                doubleVertical = false,
                gapBetweenLabelsMm = 2,
                priceIncludesTax = false,
                itemNameTwoLines = true,
            },
        };

        if (isActive is not null)
        {
            body["isActive"] = isActive;
        }

        return body;
    }

    protected static Dictionary<string, object?> With(
        Dictionary<string, object?> body,
        string key,
        object? value)
    {
        body[key] = value;

        return body;
    }

    protected static Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        Dictionary<string, object?> body,
        string kind,
        int? branchId = null)
    {
        body["kind"] = kind;

        if (branchId is not null)
        {
            body["branchId"] = branchId;
        }

        return client.PostAsJsonAsync(Profiles, body, Token);
    }

    protected static Task<HttpResponseMessage> PutAsync(
        HttpClient client,
        int id,
        Dictionary<string, object?> body,
        bool isActive = true)
    {
        body["isActive"] = isActive;

        return client.PutAsJsonAsync($"{Profiles}/{Text(id)}", body, Token);
    }

    protected static async Task<int> CreatedAsync(
        HttpClient client,
        Dictionary<string, object?> body,
        string kind,
        int? branchId = null)
    {
        using var response = await PostAsync(client, body, kind, branchId);
        response.StatusCode.ShouldBe(System.Net.HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("id").GetInt32();
    }

    protected async Task<HttpClient> OwnerClientAsync()
    {
        await SeedAsync();

        return ClientOf(await ReadyOwnerAsync());
    }

    // A cashier application employee of the branch, with the permissions the test names.
    protected async Task<HttpClient> StaffClientAsync(int? branchId, params string[] permissions)
    {
        await SeedAsync();
        var added = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await context.Users.SingleAsync(item => item.Id == added.Id, Token);
            user.BranchId = branchId ?? await MainBranchIdAsync();
            await context.SaveChangesAsync(Token);
            added.BranchId = user.BranchId;
        }

        foreach (var permission in permissions)
        {
            await SetPermissionAsync(added.Id, permission, PermissionEffect.Allow);
        }

        return ClientOf(added);
    }

    protected HttpClient ClientOf(User user)
    {
        var token = Factory.Services.GetRequiredService<ITokenService>().CreateAccessToken(user);
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);

        return client;
    }

    protected async Task<int> MainBranchIdAsync()
    {
        await using var scope = CreateScope();
        var branch = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Branches.SingleAsync(item => item.IsMain, Token);

        return branch.Id;
    }

    protected async Task<int> AddBranchAsync(string name)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = name };
        context.Branches.Add(branch);
        await context.SaveChangesAsync(Token);

        return branch.Id;
    }

    // The id of the default template of a kind, read as the owner reads it.
    protected static async Task<int> DefaultIdAsync(HttpClient owner, string kind, int branchId)
    {
        using var response = await owner.GetAsync(
            $"{Profiles}?kind={kind}&branchId={Text(branchId)}",
            Token);
        var profiles = (await BodyAsync(response)).EnumerateArray().ToList();

        return profiles.Single(item => item.GetProperty("isDefault").GetBoolean())
            .GetProperty("id").GetInt32();
    }

    protected async Task<List<ActivityLog>> RecordsAsync(string action)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .ActivityLogs.IgnoreQueryFilters()
            .Where(record => record.Action == action)
            .ToListAsync(Token);
    }
}
