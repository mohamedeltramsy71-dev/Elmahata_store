using Elmahata.Application.Numbering;
using Elmahata.Domain.Numbering;
using Shouldly;

namespace Elmahata.UnitTests.Numbering;

public class DefaultDocumentSequencesTests
{
    [Fact]
    public void Every_kind_of_document_has_a_continuous_sequence_of_the_branch()
    {
        var sequences = DefaultDocumentSequences.Create(7);

        sequences.Select(sequence => sequence.DocType)
            .ShouldBe(Enum.GetValues<DocumentType>(), ignoreOrder: true);
        sequences.ShouldAllBe(sequence =>
            sequence.BranchId == 7 && sequence.Year == 0 && sequence.LastNumber == 0);
    }

    [Fact]
    public void Every_numbered_document_has_its_own_prefix()
    {
        var prefixes = DefaultDocumentSequences.Create(1)
            .Where(sequence => sequence.DocType != DocumentType.ProductCode)
            .Select(sequence => sequence.Prefix)
            .ToList();

        prefixes.ShouldBeUnique();
        prefixes.ShouldAllBe(prefix => !string.IsNullOrWhiteSpace(prefix));
    }

    [Fact]
    public void Product_codes_are_numbers_only_and_counts_and_payments_have_expected_prefixes()
    {
        DefaultDocumentSequences.Prefixes[DocumentType.ProductCode].ShouldBeNull();
        DefaultDocumentSequences.Prefixes[DocumentType.StockCount].ShouldBe("SC");
        DefaultDocumentSequences.Prefixes[DocumentType.SupplierPayment].ShouldBe("SP");
        DefaultDocumentSequences.Prefixes[DocumentType.CustomerPayment].ShouldBe("CP");
        DefaultDocumentSequences.Prefixes[DocumentType.MoneyTransaction].ShouldBe("MT");
        DefaultDocumentSequences.Prefixes[DocumentType.PayrollRun].ShouldBe("PAY");
        ((int)DocumentType.MoneyTransaction).ShouldBe(12);
        ((int)DocumentType.PayrollRun).ShouldBe(13);
        ((int)DocumentType.CarrierSettlement).ShouldBe(14);
        DefaultDocumentSequences.Prefixes[DocumentType.CarrierSettlement].ShouldBe("CS");
    }
}
