using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskManagement.Domain.Users;

namespace TaskManagement.Infrastructure.Persistence.Configurations;

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");
        builder.HasKey(token => token.Id);
        builder.Property(token => token.Id).ValueGeneratedNever();
        builder.Property(token => token.UserId).IsRequired();
        builder.Property(token => token.TokenHash)
            .IsRequired()
            .IsUnicode(false)
            .IsFixedLength()
            .HasMaxLength(RefreshToken.HashHexLength);
        builder.HasIndex(token => token.TokenHash).IsUnique();
        builder.Property(token => token.IssuedAtUtc).IsRequired().HasPrecision(7);
        builder.Property(token => token.ExpiresAtUtc).IsRequired().HasPrecision(7);
        builder.Property(token => token.RevokedAtUtc).HasPrecision(7);

        builder.HasOne<User>().WithMany().HasForeignKey(token => token.UserId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<RefreshToken>().WithOne()
            .HasForeignKey<RefreshToken>(token => token.ReplacedByTokenId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
