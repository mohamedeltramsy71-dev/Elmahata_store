using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Elmahata.Application.Common;

namespace Elmahata.Application.Settings;

/// <summary>
/// The settings to change, by name. A setting that is left out stays as it is. For a branch,
/// null removes the branch's own value so that the general one applies again.
/// </summary>
public sealed class UpdateSettingsRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public Dictionary<string, JsonElement>? Values { get; init; }
}
