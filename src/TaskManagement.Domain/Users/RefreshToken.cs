namespace TaskManagement.Domain.Users;

public sealed class RefreshToken
{
    public const int HashByteLength = 32;
    public const int HashHexLength = HashByteLength * 2;

    private RefreshToken()
    {
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset IssuedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public Guid? ReplacedByTokenId { get; private set; }

    public bool IsActiveAt(DateTimeOffset now) =>
        RevokedAtUtc is null && IssuedAtUtc <= now && now < ExpiresAtUtc;

    public static RefreshToken Issue(
        Guid userId, ReadOnlySpan<byte> sha256Hash, DateTimeOffset issuedAt, DateTimeOffset expiresAt)
    {
        if (sha256Hash.Length != HashByteLength)
        {
            throw new ArgumentException("A SHA-256 hash must contain 32 bytes.", nameof(sha256Hash));
        }

        if (expiresAt <= issuedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(expiresAt), "Expiry must be after issuance.");
        }

        return new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = Convert.ToHexString(sha256Hash),
            IssuedAtUtc = issuedAt.ToUniversalTime(),
            ExpiresAtUtc = expiresAt.ToUniversalTime()
        };
    }

    public void Revoke(DateTimeOffset now, RefreshToken? replacement = null)
    {
        if (RevokedAtUtc.HasValue)
        {
            throw new InvalidOperationException("The refresh token has already been revoked.");
        }

        if (replacement is not null && (replacement.UserId != UserId || replacement.Id == Id))
        {
            throw new ArgumentException("A replacement must be a different token issued to the same user.", nameof(replacement));
        }

        RevokedAtUtc = now.ToUniversalTime();
        ReplacedByTokenId = replacement?.Id;
    }
}
