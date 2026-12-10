using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TaskManagement.Application.Auth;
using JwtClaims = System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames;

namespace TaskManagement.Api.Auth;

public sealed class JwtAccessTokenIssuer(IOptions<AuthJwtOptions> options, TimeProvider clock) : IAccessTokenIssuer
{
    public IssuedAccessToken Issue(Guid userId)
    {
        var settings = options.Value;
        var key = settings.CreateSigningKey() ??
            throw new InvalidOperationException("Configure Jwt:SigningKey with at least 32 bytes.");
        var now = DateTimeOffset.FromUnixTimeSeconds(clock.GetUtcNow().ToUnixTimeSeconds());
        var expires = now.AddMinutes(settings.AccessTokenLifetimeMinutes);
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            Claims = new Dictionary<string, object>
            {
                [JwtClaims.Sub] = userId.ToString("D"),
                [JwtClaims.Jti] = Guid.NewGuid().ToString("N")
            },
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        };

        return new IssuedAccessToken(new JsonWebTokenHandler().CreateToken(descriptor), expires);
    }
}
