using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace TaskManagement.Api.Auth;

public static class AuthenticatedUser
{
    public static Guid? GetId(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var subjects = principal.FindAll(JwtRegisteredClaimNames.Sub).Take(2).ToArray();
        return subjects.Length == 1 && Guid.TryParse(subjects[0].Value, out var id) && id != Guid.Empty ? id : null;
    }
}
