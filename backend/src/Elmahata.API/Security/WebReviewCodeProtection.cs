using System.Globalization;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography;
using System.Text;

namespace Elmahata.API.Security;

internal sealed class WebReviewCodeProtection(IDataProtectionProvider provider) : IWebReviewCodeProtection
{
    private readonly IDataProtector _protector = provider.CreateProtector("Elmahata.WebOrderPhoneCode.v1");

    public string CreateCode() => RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    public string Protect(string code) => _protector.Protect(code);

    public bool Matches(string protectedCode, string code)
    {
        try
        {
            return CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(_protector.Unprotect(protectedCode)), Encoding.ASCII.GetBytes(code));
        }
        catch (CryptographicException) { return false; }
    }
}
