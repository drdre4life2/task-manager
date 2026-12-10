using TaskManagement.Domain.Users;
using Xunit;

namespace TaskManagement.UnitTests.Domain;

public sealed class UserTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 15, 10, 0, 0, TimeSpan.FromHours(2));

    [Theory]
    [InlineData("  Alice@Example.COM\t")]
    [InlineData("ALICE@EXAMPLE.COM")]
    [InlineData("alice@example.com")]
    public void Email_normalization_is_shared_with_user_creation(string input)
    {
        Assert.Equal("alice@example.com", EmailNormalizer.Normalize(input));

        var user = User.Create("  Alice Smith  ", input, "stored-password-hash", Now);

        Assert.NotEqual(Guid.Empty, user.Id);
        Assert.Equal("Alice Smith", user.FullName);
        Assert.Equal("alice@example.com", user.Email);
        Assert.Equal("stored-password-hash", user.PasswordHash);
        Assert.Equal(Now, user.CreatedAtUtc);
        Assert.Equal(TimeSpan.Zero, user.CreatedAtUtc.Offset);
    }

    [Fact]
    public void Full_name_accepts_150_characters_after_trimming()
    {
        var fullName = new string('a', 150);

        var user = User.Create($" {fullName} ", "alice@example.com", "stored-password-hash", Now);

        Assert.Equal(fullName, user.FullName);
    }

    [Fact]
    public void Full_name_rejects_151_characters()
    {
        Assert.Throws<ArgumentException>("fullName",
            () => User.Create(new string('a', 151), "alice@example.com", "stored-password-hash", Now));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t")]
    public void Full_name_rejects_blank_input(string fullName)
    {
        Assert.Throws<ArgumentException>("fullName",
            () => User.Create(fullName, "alice@example.com", "stored-password-hash", Now));
    }
}
