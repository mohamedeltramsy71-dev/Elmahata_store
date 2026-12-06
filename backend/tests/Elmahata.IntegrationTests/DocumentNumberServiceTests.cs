using Elmahata.Application.Numbering;
using Elmahata.Domain.Numbering;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Taking document numbers, one after the other and at the same time.</summary>
[Collection(DatabaseTestGroup.Name)]
public class DocumentNumberServiceTests : PrintProfileTestBase
{
    private const int Parallel = 50;

    public DocumentNumberServiceTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Parallel_transactions_get_consecutive_numbers_without_repeats()
    {
        await SeedAsync();
        var branch = await MainBranchIdAsync();
        var start = await LastNumberAsync(branch, DocumentType.SaleInvoice);

        var numbers = await Task.WhenAll(
            Enumerable.Range(0, Parallel).Select(_ => TakeAsync(branch, DocumentType.SaleInvoice)));

        numbers.Select(item => item.Number).Order()
            .ShouldBe(Enumerable.Range(1, Parallel).Select(offset => start + offset));
        numbers.Select(item => item.Text).ShouldBeUnique();
        (await LastNumberAsync(branch, DocumentType.SaleInvoice)).ShouldBe(start + Parallel);
    }

    [Fact]
    public async Task The_text_has_the_prefix_of_the_type_if_any_and_six_digits()
    {
        await SeedAsync();
        var branch = await MainBranchIdAsync();

        foreach (var (type, prefix) in DefaultDocumentSequences.Prefixes)
        {
            var start = await LastNumberAsync(branch, type);

            var number = await TakeAsync(branch, type);

            number.Number.ShouldBe(start + 1);
            number.Text.ShouldBe(DocumentNumberFormat.Format(prefix, 0, start + 1));

            if (prefix is null)
            {
                number.Text.ShouldAllBe(character => char.IsAsciiDigit(character));
            }
            else
            {
                number.Text.ShouldStartWith($"{prefix}-");
            }
        }
    }

    [Fact]
    public async Task Each_type_counts_on_its_own()
    {
        await SeedAsync();
        var branch = await MainBranchIdAsync();
        var sales = await LastNumberAsync(branch, DocumentType.SaleInvoice);
        var purchases = await LastNumberAsync(branch, DocumentType.PurchaseInvoice);

        var firstSale = await TakeAsync(branch, DocumentType.SaleInvoice);
        var purchase = await TakeAsync(branch, DocumentType.PurchaseInvoice);
        var secondSale = await TakeAsync(branch, DocumentType.SaleInvoice);

        firstSale.Number.ShouldBe(sales + 1);
        purchase.Number.ShouldBe(purchases + 1);
        secondSale.Number.ShouldBe(sales + 2);
    }

    [Fact]
    public async Task A_cancelled_transaction_gives_its_number_back()
    {
        await SeedAsync();
        var branch = await MainBranchIdAsync();
        var start = await LastNumberAsync(branch, DocumentType.SaleInvoice);

        var cancelled = await TakeAsync(branch, DocumentType.SaleInvoice, commit: false);
        var next = await TakeAsync(branch, DocumentType.SaleInvoice);

        cancelled.Number.ShouldBe(start + 1);
        next.Number.ShouldBe(start + 1);
        (await LastNumberAsync(branch, DocumentType.SaleInvoice)).ShouldBe(start + 1);
    }

    [Fact]
    public async Task A_number_is_never_given_outside_a_transaction()
    {
        await SeedAsync();
        var branch = await MainBranchIdAsync();
        var start = await LastNumberAsync(branch, DocumentType.SaleInvoice);
        await using var scope = CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IDocumentNumberService>();

        await Should.ThrowAsync<InvalidOperationException>(
            () => service.NextAsync(branch, DocumentType.SaleInvoice, Token));

        (await LastNumberAsync(branch, DocumentType.SaleInvoice)).ShouldBe(start);
    }

    [Fact]
    public async Task A_branch_without_numbering_is_a_failure_and_not_created_on_demand()
    {
        await SeedAsync();
        var branch = await AddBranchAsync("No numbering");

        await Should.ThrowAsync<InvalidOperationException>(
            () => TakeAsync(branch, DocumentType.SaleInvoice));

        await using var scope = CreateScope();
        var rows = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .DocumentSequences.CountAsync(item => item.BranchId == branch, Token);
        rows.ShouldBe(0);
    }

    // Takes a number in a transaction of its own, like a document that is saved with its number.
    private async Task<DocumentNumber> TakeAsync(int branchId, DocumentType type, bool commit = true)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IDocumentNumberService>();

        await using var transaction = await context.Database.BeginTransactionAsync(Token);
        var number = await service.NextAsync(branchId, type, Token);

        if (commit)
        {
            await transaction.CommitAsync(Token);
        }

        return number;
    }

    private async Task<long> LastNumberAsync(int branchId, DocumentType type)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .DocumentSequences
            .AsNoTracking()
            .Where(item => item.BranchId == branchId && item.DocType == type && item.Year == 0)
            .Select(item => item.LastNumber)
            .SingleAsync(Token);
    }
}
