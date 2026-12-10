using System.IdentityModel.Tokens.Jwt;
using Microsoft.Extensions.Options;
using TaskManagement.Api.Auth;
using TaskManagement.Application.Auth;
using TaskManagement.Domain.Users;
using Xunit;

namespace TaskManagement.UnitTests.Auth;

public sealed class AuthTokenTests
{
    [Fact]
    public void The_password_hash_verifies_only_the_correct_password()
    {
        const string password = "correct horse battery staple";
        var passwords = new AspNetPasswordService();

        var hash = passwords.Hash(password);

        Assert.NotEqual(password, hash);
        Assert.NotEqual(hash, passwords.Hash(password));
        Assert.True(passwords.Verify(hash, password));
        Assert.False(passwords.Verify(hash, "wrong password"));
        Assert.False(passwords.Verify(null, password));
    }

    [Fact]
    public void Access_token_contains_the_configured_claims_and_expiry()
    {
        var now = new DateTimeOffset(2026, 1, 15, 8, 0, 0, TimeSpan.Zero);
        var userId = Guid.NewGuid();
        var settings = new AuthJwtOptions
        {
            Issuer = "test-issuer",
            Audience = "test-audience",
            SigningKey = new string('x', 32),
            AccessTokenLifetimeMinutes = 15
        };
        var issuer = new JwtAccessTokenIssuer(Options.Create(settings), new FixedClock(now));

        var result = issuer.Issue(userId);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(result.AccessToken);

        Assert.Equal(userId.ToString("D"), jwt.Subject);
        Assert.Equal(settings.Issuer, jwt.Issuer);
        Assert.Equal(settings.Audience, Assert.Single(jwt.Audiences));
        Assert.Equal(now.AddMinutes(15), result.ExpiresAtUtc);
        Assert.Equal(result.ExpiresAtUtc.UtcDateTime, jwt.ValidTo);
    }

    [Fact]
    public void Refresh_secrets_are_distinct_and_can_be_matched_by_hash_until_expiry()
    {
        var now = new DateTimeOffset(2026, 1, 15, 8, 0, 0, TimeSpan.Zero);
        var expires = now.AddDays(7);
        var first = RefreshTokenSecrets.Generate();
        var second = RefreshTokenSecrets.Generate();
        var record = RefreshToken.Issue(Guid.NewGuid(), RefreshTokenSecrets.Hash(first), now, expires);

        Assert.NotEqual(first, second);
        Assert.Equal(43, first.Length);
        Assert.NotEqual(first, record.TokenHash);
        Assert.Equal(record.TokenHash, Convert.ToHexString(RefreshTokenSecrets.Hash(first)));
        Assert.NotEqual(record.TokenHash, Convert.ToHexString(RefreshTokenSecrets.Hash(second)));
        Assert.True(record.IsActiveAt(expires.AddTicks(-1)));
        Assert.False(record.IsActiveAt(expires));
        Assert.False(record.IsActiveAt(expires.AddTicks(1)));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
