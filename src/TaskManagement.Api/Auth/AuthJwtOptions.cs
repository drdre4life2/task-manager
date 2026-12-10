using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace TaskManagement.Api.Auth;

public sealed class AuthJwtOptions
{
    public string Issuer { get; set; } = "TaskManagement.Api";
    public string Audience { get; set; } = "TaskManagement.Web";
    public string? SigningKey { get; set; }
    public int AccessTokenLifetimeMinutes { get; set; } = 15;
    public int RefreshTokenLifetimeDays { get; set; } = 7;

    internal SymmetricSecurityKey? CreateSigningKey() =>
        SigningKey is { } key && Encoding.UTF8.GetByteCount(key) >= 32
            ? new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key))
            : null;
}
