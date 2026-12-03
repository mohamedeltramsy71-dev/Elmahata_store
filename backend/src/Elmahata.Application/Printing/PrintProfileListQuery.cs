using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Printing;

namespace Elmahata.Application.Printing;

/// <summary>Which templates to list. Every filter is optional, and the given ones all apply.</summary>
public sealed class PrintProfileListQuery
{
    public int? BranchId { get; set; }

    [EnumDataType(typeof(PrintKind), ErrorMessage = ValidationMessages.EnumValue)]
    public PrintKind? Kind { get; set; }
}
