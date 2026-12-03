using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Terminals;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The printers of a terminal and the print configuration it reads.</summary>
[Collection(DatabaseTestGroup.Name)]
public class TerminalPrinterTests : PrintProfileTestBase
{
    private const string Terminals = "/api/v1/terminals";

    public TerminalPrinterTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Printer_is_set_listed_and_recorded()
    {
        using var owner = await OwnerClientAsync();
        var terminal = await AddTerminalAsync();

        using var response = await SetAsync(owner, terminal, "Receipt", "  Xprinter XP-80  ");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var printer = await BodyAsync(response);
        printer.GetProperty("kind").GetString().ShouldBe("Receipt");
        printer.GetProperty("printerName").GetString().ShouldBe("Xprinter XP-80");
        printer.GetProperty("printProfileId").ValueKind.ShouldBe(JsonValueKind.Null);
        var listed = await ListAsync(owner, terminal);
        listed.Count.ShouldBe(1);
        listed[0].GetProperty("printerName").GetString().ShouldBe("Xprinter XP-80");
        var record = (await RecordsAsync(ActivityActions.TerminalPrinterChanged)).ShouldHaveSingleItem();
        record.EntityType.ShouldBe(ActivityEntityTypes.Terminal);
        record.EntityId.ShouldBe(Text(terminal));
        record.NewValues.ShouldNotBeNull().ShouldContain("Xprinter XP-80");
    }

    [Fact]
    public async Task A_terminal_has_one_printer_of_each_kind()
    {
        using var owner = await OwnerClientAsync();
        var terminal = await AddTerminalAsync();

        using var receipt = await SetAsync(owner, terminal, "Receipt", "Receipt printer");
        using var label = await SetAsync(owner, terminal, "BarcodeLabel", "Label printer");
        using var replaced = await SetAsync(owner, terminal, "Receipt", "Other receipt printer");

        replaced.StatusCode.ShouldBe(HttpStatusCode.OK);
        var listed = await ListAsync(owner, terminal);
        listed.Count.ShouldBe(2);
        listed[0].GetProperty("kind").GetString().ShouldBe("BarcodeLabel");
        listed[1].GetProperty("kind").GetString().ShouldBe("Receipt");
        listed[1].GetProperty("printerName").GetString().ShouldBe("Other receipt printer");
        (await RecordsAsync(ActivityActions.TerminalPrinterChanged)).Count.ShouldBe(3);
    }

    [Fact]
    public async Task Saving_the_same_printer_again_records_nothing()
    {
        using var owner = await OwnerClientAsync();
        var terminal = await AddTerminalAsync();

        using var first = await SetAsync(owner, terminal, "Receipt", "Xprinter");
        using var again = await SetAsync(owner, terminal, "Receipt", "Xprinter");

        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RecordsAsync(ActivityActions.TerminalPrinterChanged)).ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("receipt")]
    [InlineData("RECEIPT")]
    [InlineData("barcodeLabel")]
    public async Task The_kind_is_a_name_in_any_letter_case(string kind)
    {
        using var owner = await OwnerClientAsync();
        var terminal = await AddTerminalAsync();

        using var response = await SetAsync(owner, terminal, kind, "Printer");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("paper")]
    [InlineData("1")]
    [InlineData("7")]
    public async Task An_unknown_kind_is_refused(string kind)
    {
        using var owner = await OwnerClientAsync();
        var terminal = await AddTerminalAsync();

        using var set = await SetAsync(owner, terminal, kind, "Printer");
        using var removed = await owner.DeleteAsync($"{Terminals}/{Text(terminal)}/printers/{kind}", Token);

        await ShouldRefuseFieldAsync(set, "kind");
        await ShouldRefuseFieldAsync(removed, "kind");
    }

    [Fact]
    public async Task The_printer_name_is_required_and_limited()
    {
        using var owner = await OwnerClientAsync();
        var terminal = await AddTerminalAsync();

        using var blank = await SetAsync(owner, terminal, "Receipt", "   ");
        using var tooLong = await SetAsync(owner, terminal, "Receipt", new string('x', 201));
        using var longest = await SetAsync(owner, terminal, "Receipt", new string('x', 200));

        await ShouldRefuseFieldAsync(blank, "printerName");
        await ShouldRefuseFieldAsync(tooLong, "printerName");
        longest.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_unknown_terminal_is_not_found()
    {
        using var owner = await OwnerClientAsync();

        using var listed = await owner.GetAsync($"{Terminals}/999999/printers", Token);
        using var set = await SetAsync(owner, 999_999, "Receipt", "Printer");
        using var removed = await owner.DeleteAsync($"{Terminals}/999999/printers/receipt", Token);
        using var config = await owner.GetAsync($"{Terminals}/999999/print-config", Token);

        listed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        set.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        removed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        config.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_stopped_terminal_is_not_changed_but_can_be_read()
    {
        using var owner = await OwnerClientAsync();
        var terminal = await AddTerminalAsync();
        using var set = await SetAsync(owner, terminal, "Receipt", "Printer");
        await StopTerminalAsync(terminal);

        using var changed = await SetAsync(owner, terminal, "Receipt", "Other");
        using var removed = await owner.DeleteAsync($"{Terminals}/{Text(terminal)}/printers/receipt", Token);
        using var read = await owner.GetAsync($"{Terminals}/{Text(terminal)}/printers", Token);

        changed.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(changed)).ShouldBe(ErrorCodes.TerminalInactive);
        removed.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(removed)).ShouldBe(ErrorCodes.TerminalInactive);
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(read)).GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task A_template_of_the_same_kind_and_branch_that_is_active_is_accepted()
    {
        using var owner = await OwnerClientAsync();
        var terminal = await AddTerminalAsync();
        var profile = await CreatedAsync(owner, ReceiptBody("Counter receipt"), "Receipt");

        using var response = await SetAsync(owner, terminal, "Receipt", "Printer", profile);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(response)).GetProperty("printProfileId").GetInt32().ShouldBe(profile);
    }

    [Fact]
    public async Task A_template_that_does_not_fit_is_refused()
    {
        using var owner = await OwnerClientAsync();
        var terminal = await AddTerminalAsync();
        var other = await AddBranchAsync("Damietta");
        var label = await CreatedAsync(owner, LabelBody("Small label"), "BarcodeLabel");
        var elsewhere = await CreatedAsync(owner, ReceiptBody("Elsewhere"), "Receipt", other);
        var stopped = await CreatedAsync(owner, ReceiptBody("Stopped"), "Receipt");
        using var stop = await PutAsync(owner, stopped, ReceiptBody("Stopped"), isActive: false);

        using var wrongKind = await SetAsync(owner, terminal, "Receipt", "Printer", label);
        using var wrongBranch = await SetAsync(owner, terminal, "Receipt", "Printer", elsewhere);
        using var inactive = await SetAsync(owner, terminal, "Receipt", "Printer", stopped);
        using var unknown = await SetAsync(owner, terminal, "Receipt", "Printer", 999_999);

        await ShouldRefuseFieldAsync(wrongKind, "printProfileId");
        await ShouldRefuseFieldAsync(wrongBranch, "printProfileId");
        await ShouldRefuseFieldAsync(inactive, "printProfileId");
        await ShouldRefuseFieldAsync(unknown, "printProfileId");
        (await ListAsync(owner, terminal)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Removing_a_printer_is_recorded_and_it_cannot_be_removed_twice()
    {
        using var owner = await OwnerClientAsync();
        var terminal = await AddTerminalAsync();
        using var set = await SetAsync(owner, terminal, "Receipt", "Printer");

        using var removed = await owner.DeleteAsync($"{Terminals}/{Text(terminal)}/printers/receipt", Token);
        using var again = await owner.DeleteAsync($"{Terminals}/{Text(terminal)}/printers/receipt", Token);

        removed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        again.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ListAsync(owner, terminal)).ShouldBeEmpty();
        var record = (await RecordsAsync(ActivityActions.TerminalPrinterRemoved)).ShouldHaveSingleItem();
        record.EntityId.ShouldBe(Text(terminal));
        record.OldValues.ShouldNotBeNull().ShouldContain("Printer");
    }

    [Fact]
    public async Task Printers_need_the_settings_permissions_and_the_config_needs_printing()
    {
        using var owner = await OwnerClientAsync();
        var terminal = await AddTerminalAsync();
        using var set = await SetAsync(owner, terminal, "Receipt", "Printer");

        // The cashier role grants printing but no settings.
        using var cashier = await StaffClientAsync(null);
        using var viewer = await StaffClientAsync(null, "Settings.View");

        using var cashierRead = await cashier.GetAsync($"{Terminals}/{Text(terminal)}/printers", Token);
        using var cashierSet = await SetAsync(cashier, terminal, "Receipt", "Other");
        using var cashierRemove = await cashier.DeleteAsync($"{Terminals}/{Text(terminal)}/printers/receipt", Token);
        using var cashierConfig = await cashier.GetAsync($"{Terminals}/{Text(terminal)}/print-config", Token);
        using var viewerRead = await viewer.GetAsync($"{Terminals}/{Text(terminal)}/printers", Token);
        using var viewerSet = await SetAsync(viewer, terminal, "Receipt", "Other");
        using var viewerRemove = await viewer.DeleteAsync($"{Terminals}/{Text(terminal)}/printers/receipt", Token);

        cashierRead.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        cashierSet.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        cashierRemove.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        cashierConfig.StatusCode.ShouldBe(HttpStatusCode.OK);
        viewerRead.StatusCode.ShouldBe(HttpStatusCode.OK);
        viewerSet.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        viewerRemove.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Staff_reach_only_the_terminals_of_their_own_branch()
    {
        using var owner = await OwnerClientAsync();
        var other = await AddBranchAsync("Damietta");
        var foreign = await AddTerminalAsync(other);
        var own = await AddTerminalAsync();
        using var staff = await StaffClientAsync(
            null,
            "Settings.View",
            "Settings.Update",
            "Printing.Use");

        using var listed = await staff.GetAsync($"{Terminals}/{Text(foreign)}/printers", Token);
        using var changed = await SetAsync(staff, foreign, "Receipt", "Printer");
        using var config = await staff.GetAsync($"{Terminals}/{Text(foreign)}/print-config", Token);
        using var mine = await SetAsync(staff, own, "Receipt", "Printer");

        listed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        changed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        config.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        mine.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_terminal_without_printers_has_an_empty_config()
    {
        using var owner = await OwnerClientAsync();
        var terminal = await AddTerminalAsync();

        using var response = await owner.GetAsync($"{Terminals}/{Text(terminal)}/print-config", Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var config = await BodyAsync(response);
        config.GetProperty("terminalId").GetInt32().ShouldBe(terminal);
        config.GetProperty("branchId").GetInt32().ShouldBe(await MainBranchIdAsync());
        config.GetProperty("barcodeLabel").ValueKind.ShouldBe(JsonValueKind.Null);
        config.GetProperty("receipt").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_printer_without_a_template_prints_with_the_default_of_the_branch()
    {
        using var owner = await OwnerClientAsync();
        var terminal = await AddTerminalAsync();
        var main = await MainBranchIdAsync();
        using var receipt = await SetAsync(owner, terminal, "Receipt", "Xprinter XP-80");
        using var label = await SetAsync(owner, terminal, "BarcodeLabel", "Xprinter XP-370B");

        using var response = await owner.GetAsync($"{Terminals}/{Text(terminal)}/print-config", Token);

        var config = await BodyAsync(response);
        var receiptSetting = config.GetProperty("receipt");
        receiptSetting.GetProperty("printerName").GetString().ShouldBe("Xprinter XP-80");
        receiptSetting.GetProperty("printProfileId").ValueKind.ShouldBe(JsonValueKind.Null);
        var profile = receiptSetting.GetProperty("profile");
        profile.GetProperty("id").GetInt32().ShouldBe(await DefaultIdAsync(owner, "Receipt", main));
        profile.GetProperty("receipt").ValueKind.ShouldBe(JsonValueKind.Object);
        var labelProfile = config.GetProperty("barcodeLabel").GetProperty("profile");
        labelProfile.GetProperty("id").GetInt32().ShouldBe(await DefaultIdAsync(owner, "BarcodeLabel", main));
        labelProfile.GetProperty("barcodeLabel").ValueKind.ShouldBe(JsonValueKind.Object);
    }

    [Fact]
    public async Task A_chosen_template_is_the_one_in_the_config_with_its_settings()
    {
        using var owner = await OwnerClientAsync();
        var terminal = await AddTerminalAsync();
        var profile = await CreatedAsync(owner, ReceiptBody("Counter receipt", footerNote: "Come again"), "Receipt");
        using var set = await SetAsync(owner, terminal, "Receipt", "Printer", profile);

        using var response = await owner.GetAsync($"{Terminals}/{Text(terminal)}/print-config", Token);

        var setting = (await BodyAsync(response)).GetProperty("receipt");
        setting.GetProperty("printProfileId").GetInt32().ShouldBe(profile);
        var template = setting.GetProperty("profile");
        template.GetProperty("id").GetInt32().ShouldBe(profile);
        template.GetProperty("name").GetString().ShouldBe("Counter receipt");
        template.GetProperty("receipt").GetProperty("footerNote").GetString().ShouldBe("Come again");
    }

    [Fact]
    public async Task A_template_stopped_after_it_was_chosen_falls_back_to_the_default()
    {
        using var owner = await OwnerClientAsync();
        var terminal = await AddTerminalAsync();
        var main = await MainBranchIdAsync();
        var profile = await CreatedAsync(owner, ReceiptBody("Counter receipt"), "Receipt");
        using var set = await SetAsync(owner, terminal, "Receipt", "Printer", profile);
        using var stop = await PutAsync(owner, profile, ReceiptBody("Counter receipt"), isActive: false);

        using var response = await owner.GetAsync($"{Terminals}/{Text(terminal)}/print-config", Token);

        var setting = (await BodyAsync(response)).GetProperty("receipt");
        setting.GetProperty("printProfileId").GetInt32().ShouldBe(profile);
        setting.GetProperty("profile").GetProperty("id").GetInt32()
            .ShouldBe(await DefaultIdAsync(owner, "Receipt", main));
    }

    [Fact]
    public async Task A_template_a_terminal_uses_cannot_be_deleted()
    {
        using var owner = await OwnerClientAsync();
        var terminal = await AddTerminalAsync();
        var profile = await CreatedAsync(owner, ReceiptBody("Counter receipt"), "Receipt");
        using var set = await SetAsync(owner, terminal, "Receipt", "Printer", profile);

        using var refused = await owner.DeleteAsync($"{Profiles}/{Text(profile)}", Token);
        using var cleared = await SetAsync(owner, terminal, "Receipt", "Printer");
        using var deleted = await owner.DeleteAsync($"{Profiles}/{Text(profile)}", Token);

        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(refused)).ShouldBe(ErrorCodes.PrintProfileInUse);
        cleared.StatusCode.ShouldBe(HttpStatusCode.OK);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private static Task<HttpResponseMessage> SetAsync(
        HttpClient client,
        int terminal,
        string kind,
        string printerName,
        int? profile = null) =>
        client.PutAsJsonAsync(
            $"{Terminals}/{Text(terminal)}/printers/{kind}",
            new { printerName, printProfileId = profile },
            Token);

    private static async Task<List<JsonElement>> ListAsync(HttpClient client, int terminal)
    {
        using var response = await client.GetAsync($"{Terminals}/{Text(terminal)}/printers", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return (await BodyAsync(response)).EnumerateArray().ToList();
    }

    private async Task<int> AddTerminalAsync(int? branchId = null)
    {
        await SeedAsync();
        var target = branchId ?? await MainBranchIdAsync();

        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var terminal = new Terminal
        {
            BranchId = target,
            Name = "Counter",
            MachineKey = Guid.NewGuid().ToString("N"),
            IsActive = true,
        };
        context.Terminals.Add(terminal);
        await context.SaveChangesAsync(Token);

        return terminal.Id;
    }

    private async Task StopTerminalAsync(int id)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var terminal = await context.Terminals.IgnoreQueryFilters().SingleAsync(item => item.Id == id, Token);
        terminal.IsActive = false;
        await context.SaveChangesAsync(Token);
    }
}
