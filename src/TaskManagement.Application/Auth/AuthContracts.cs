using TaskManagement.Domain.Users;

namespace TaskManagement.Application.Auth;

public interface IAuthStore
{
    Task<User?> FindUserByEmailAsync(string email, CancellationToken cancellationToken);
    Task<User?> FindUserByIdAsync(Guid id, CancellationToken cancellationToken);
    Task AddUserAsync(User user, CancellationToken cancellationToken);
    Task<RefreshToken?> FindRefreshTokenAsync(string hash, CancellationToken cancellationToken);
    Task AddRefreshTokenAsync(RefreshToken token, CancellationToken cancellationToken);
    Task<bool> RotateRefreshTokenAsync(Guid tokenId, RefreshToken replacement, DateTimeOffset now,
        CancellationToken cancellationToken);
    Task RevokeRefreshTokenAsync(string hash, DateTimeOffset now, CancellationToken cancellationToken);
}

public interface IPasswordService
{
    string Hash(string password);
    bool Verify(string? hash, string password);
}

public interface IAccessTokenIssuer
{
    IssuedAccessToken Issue(Guid userId);
}

public sealed record IssuedAccessToken(string AccessToken, DateTimeOffset ExpiresAtUtc);
public sealed record AuthSession(IssuedAccessToken Access, string RefreshSecret, DateTimeOffset RefreshExpiresAtUtc);
public sealed record AuthSessionOptions(TimeSpan RefreshLifetime);
