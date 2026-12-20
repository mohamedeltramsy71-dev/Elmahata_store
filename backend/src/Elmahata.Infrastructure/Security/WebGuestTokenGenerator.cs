using System.Security.Cryptography;
using Elmahata.Application.WebStore;

namespace Elmahata.Infrastructure.Security;

internal sealed class WebGuestTokenGenerator : IWebGuestTokenGenerator
{
    public string Create() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
}
