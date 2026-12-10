namespace TaskManagement.Domain.Users;

public sealed class User
{
    public const int MaxFullNameLength = 150;
    public const int MaxEmailLength = 254;

    private User()
    {
    }

    public Guid Id { get; private set; }
    public string FullName { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static User Create(
        string fullName,
        string email,
        string passwordHash,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullName);
        var trimmedName = fullName.Trim();

        if (trimmedName.Length > MaxFullNameLength)
        {
            throw new ArgumentException($"Full name must be at most {MaxFullNameLength} characters.", nameof(fullName));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);

        return new User
        {
            Id = Guid.NewGuid(),
            FullName = trimmedName,
            Email = EmailNormalizer.Normalize(email),
            PasswordHash = passwordHash,
            CreatedAtUtc = now.ToUniversalTime()
        };
    }
}
