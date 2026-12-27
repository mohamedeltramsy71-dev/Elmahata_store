using Elmahata.Domain.Identity;

namespace Elmahata.Application.Abstractions;

public interface ITokenService
{
    AccessToken CreateAccessToken(User user, long sessionId);
}
