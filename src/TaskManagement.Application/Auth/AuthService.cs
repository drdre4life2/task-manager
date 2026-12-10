using System.Net.Mail;
using TaskManagement.Application.Errors;
using TaskManagement.Domain.Users;

namespace TaskManagement.Application.Auth;

public sealed class AuthService(
    IAuthStore store,
    IPasswordService passwords,
    IAccessTokenIssuer accessTokens,
    TimeProvider clock,
    AuthSessionOptions options)
{
    public const int MinPasswordLength = 8;
    public const int MaxPasswordLength = 128;

    public async Task<User> RegisterAsync(string fullName, string email, string password, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(fullName) || fullName.Trim().Length > User.MaxFullNameLength)
        {
            errors["fullName"] = [$"Enter a full name of at most {User.MaxFullNameLength} characters."];
        }

        var normalizedEmail = string.IsNullOrWhiteSpace(email) ? string.Empty : EmailNormalizer.Normalize(email);
        if (normalizedEmail.Length > User.MaxEmailLength || normalizedEmail.Any(char.IsWhiteSpace) ||
            !MailAddress.TryCreate(normalizedEmail, out var address) || address.Address != normalizedEmail)
        {
            errors["email"] = ["Enter a valid email address."];
        }

        if (string.IsNullOrWhiteSpace(password) || password.Length is < MinPasswordLength or > MaxPasswordLength)
        {
            errors["password"] = [$"Enter a password between {MinPasswordLength} and {MaxPasswordLength} characters."];
        }

        if (errors.Count > 0)
        {
            throw new ApplicationValidationException(errors);
        }

        var user = User.Create(fullName, normalizedEmail, passwords.Hash(password), clock.GetUtcNow());
        await store.AddUserAsync(user, cancellationToken);
        return user;
    }

    public async Task<AuthSession> LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        var normalizedEmail = EmailNormalizer.Normalize(email);
        if (normalizedEmail.Length > User.MaxEmailLength || password.Length > MaxPasswordLength)
        {
            throw new AuthenticationFailedException();
        }

        var user = await store.FindUserByEmailAsync(normalizedEmail, cancellationToken);
        if (!passwords.Verify(user?.PasswordHash, password) || user is null)
        {
            throw new AuthenticationFailedException();
        }

        var (session, token) = CreateSession(user.Id, clock.GetUtcNow());
        await store.AddRefreshTokenAsync(token, cancellationToken);
        return session;
    }

    public async Task<AuthSession> RefreshAsync(string? secret, CancellationToken cancellationToken)
    {
        if (secret?.Length != RefreshTokenSecrets.EncodedLength)
        {
            throw new AuthenticationFailedException();
        }

        var hash = Convert.ToHexString(RefreshTokenSecrets.Hash(secret));
        var original = await store.FindRefreshTokenAsync(hash, cancellationToken);
        var now = clock.GetUtcNow();
        if (original is null || !original.IsActiveAt(now))
        {
            throw new AuthenticationFailedException();
        }

        var (session, replacement) = CreateSession(original.UserId, now);
        if (!await store.RotateRefreshTokenAsync(original.Id, replacement, now, cancellationToken))
        {
            throw new AuthenticationFailedException();
        }

        return session;
    }

    public Task LogoutAsync(string? secret, CancellationToken cancellationToken) =>
        secret?.Length == RefreshTokenSecrets.EncodedLength
            ? store.RevokeRefreshTokenAsync(Convert.ToHexString(RefreshTokenSecrets.Hash(secret)),
                clock.GetUtcNow(), cancellationToken)
            : Task.CompletedTask;

    public async Task<User> GetUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await store.FindUserByIdAsync(userId, cancellationToken) ?? throw new ResourceNotFoundException();

    private (AuthSession Session, RefreshToken Token) CreateSession(Guid userId, DateTimeOffset now)
    {
        var access = accessTokens.Issue(userId);
        var secret = RefreshTokenSecrets.Generate();
        var refreshToken = RefreshToken.Issue(userId, RefreshTokenSecrets.Hash(secret), now, now + options.RefreshLifetime);
        return (new AuthSession(access, secret, refreshToken.ExpiresAtUtc), refreshToken);
    }
}
