using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TaskManagement.Application.Auth;
using TaskManagement.Domain.Users;

namespace TaskManagement.Infrastructure.Persistence;

internal sealed class SqlAuthStore(ApplicationDbContext context) : IAuthStore
{
    public Task<User?> FindUserByEmailAsync(string email, CancellationToken cancellationToken) =>
        context.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Email == email, cancellationToken);

    public Task<User?> FindUserByIdAsync(Guid id, CancellationToken cancellationToken) =>
        context.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Id == id, cancellationToken);

    public async Task AddUserAsync(User user, CancellationToken cancellationToken)
    {
        context.Users.Add(user);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException sqlException &&
            sqlException.Errors.Cast<SqlError>().Any(error =>
                error.Number is 2601 or 2627 && error.Message.Contains("'IX_Users_Email'", StringComparison.Ordinal)))
        {
            throw new DuplicateEmailException(exception);
        }
    }

    public Task<RefreshToken?> FindRefreshTokenAsync(string hash, CancellationToken cancellationToken) =>
        context.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(token => token.TokenHash == hash, cancellationToken);

    public async Task AddRefreshTokenAsync(RefreshToken token, CancellationToken cancellationToken)
    {
        context.RefreshTokens.Add(token);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> RotateRefreshTokenAsync(
        Guid tokenId, RefreshToken replacement, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        // Insert first so the replacement foreign key can be set. Both changes roll back if the claim fails.
        await AddRefreshTokenAsync(replacement, cancellationToken);

        var updated = await ActiveAt(now).Where(token => token.Id == tokenId && token.UserId == replacement.UserId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(token => token.RevokedAtUtc, now)
                .SetProperty(token => token.ReplacedByTokenId, replacement.Id), cancellationToken);

        if (updated == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task RevokeRefreshTokenAsync(string hash, DateTimeOffset now, CancellationToken cancellationToken) =>
        await ActiveAt(now).Where(token => token.TokenHash == hash)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAtUtc, now), cancellationToken);

    private IQueryable<RefreshToken> ActiveAt(DateTimeOffset now) => context.RefreshTokens
        .Where(token => token.RevokedAtUtc == null && token.IssuedAtUtc <= now && token.ExpiresAtUtc > now);
}
