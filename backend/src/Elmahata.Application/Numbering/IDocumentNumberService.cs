using Elmahata.Domain.Numbering;

namespace Elmahata.Application.Numbering;

/// <summary>
/// Gives the next number of a document type in a branch. It works only inside a transaction,
/// because the number belongs to the document that is saved in the same transaction: if that
/// transaction is cancelled the number is given back, so numbers never have gaps. A caller
/// that waits for another caller of the same branch and type does so until that one ends.
/// </summary>
public interface IDocumentNumberService
{
    /// <exception cref="InvalidOperationException">
    /// There is no transaction, or the branch has no numbering for the document type.
    /// </exception>
    Task<DocumentNumber> NextAsync(
        int branchId,
        DocumentType documentType,
        CancellationToken cancellationToken = default);
}
