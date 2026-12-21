using Microsoft.AspNetCore.Identity;

namespace Helpdesk.Api.Auth;

public interface IJwtTokenService
{
    AccessTokenResult CreateToken(IdentityUser user, IEnumerable<string> roles);
}

public sealed record AccessTokenResult(string AccessToken, DateTimeOffset ExpiresAtUtc);
