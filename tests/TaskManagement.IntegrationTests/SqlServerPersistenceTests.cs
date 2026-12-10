using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskManagement.Domain.Tasks;
using TaskManagement.Domain.Users;
using TaskManagement.Infrastructure.Persistence;
using Xunit;

namespace TaskManagement.IntegrationTests;

public sealed class SqlServerPersistenceTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    [Fact]
    public async Task Migrated_database_round_trips_a_user_task_and_refresh_token()
    {
        var now = new DateTimeOffset(2026, 1, 15, 8, 0, 0, TimeSpan.Zero);
        var user = User.Create("Test User", " TEST@EXAMPLE.COM ", "test-password-hash", now);
        var task = TaskItem.Create(user.Id, "Test task", "Details", now.AddDays(1), TaskPriority.High, now);
        var token = RefreshToken.Issue(user.Id, SHA256.HashData("test-token"u8), now, now.AddDays(7));
        var rotatedAt = now.AddHours(1);
        var replacement = RefreshToken.Issue(
            user.Id, SHA256.HashData("replacement-token"u8), rotatedAt, rotatedAt.AddDays(7));
        token.Revoke(rotatedAt, replacement);

        await using (var writeScope = fixture.Services.CreateAsyncScope())
        {
            var context = writeScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            context.AddRange(user, task, token, replacement);
            await context.SaveChangesAsync();

            Assert.Equal(8, task.RowVersion.Length);
        }

        await using var readScope = fixture.Services.CreateAsyncScope();
        var readContext = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var savedUser = await readContext.Users.SingleAsync(row => row.Email == "test@example.com");
        var savedTask = await readContext.Tasks.SingleAsync(row => row.Id == task.Id);
        var savedToken = await readContext.RefreshTokens.SingleAsync(row => row.TokenHash == token.TokenHash);
        var savedReplacement = await readContext.RefreshTokens.FindAsync(savedToken.ReplacedByTokenId);

        Assert.Equal(user.Id, savedUser.Id);
        Assert.Equal(savedUser.Id, savedTask.OwnerId);
        Assert.Equal(savedUser.Id, savedToken.UserId);
        Assert.Equal("Test task", savedTask.Title);
        Assert.Equal(TaskPriority.High, savedTask.Priority);
        Assert.Equal(now.AddDays(1), savedTask.DueDateUtc);
        Assert.Equal(task.RowVersion, savedTask.RowVersion);
        Assert.Equal(now.AddDays(7), savedToken.ExpiresAtUtc);
        Assert.Equal(rotatedAt, savedToken.RevokedAtUtc);
        Assert.NotNull(savedReplacement);
        Assert.Equal(replacement.TokenHash, savedReplacement.TokenHash);
    }
}
