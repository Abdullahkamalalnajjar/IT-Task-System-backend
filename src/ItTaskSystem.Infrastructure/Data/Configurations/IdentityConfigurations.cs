using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ItTaskSystem.Domain.Identity;
using ItTaskSystem.Infrastructure.Identity;

namespace ItTaskSystem.Infrastructure.Data.Configurations;

public sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> builder)
    {
        builder.Property(user => user.FullName).HasMaxLength(150).IsRequired();
        builder.Property(user => user.Language).HasMaxLength(5);
        builder.Property(user => user.Theme).HasMaxLength(10);
        builder.HasIndex(user => new { user.IsDeleted, user.IsActive });
    }
}

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");
        builder.HasKey(token => token.Id);
        builder.Property(token => token.Token).HasMaxLength(100).IsRequired();
        builder.Property(token => token.PreviousToken).HasMaxLength(100);
        builder.Property(token => token.UserId).HasMaxLength(450).IsRequired();
        builder.Property(token => token.ExpiresOnUtc).IsRequired();
        builder.HasIndex(token => token.UserId);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(token => token.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PasswordHistoryConfiguration : IEntityTypeConfiguration<PasswordHistory>
{
    public void Configure(EntityTypeBuilder<PasswordHistory> builder)
    {
        builder.ToTable("PasswordHistory");
        builder.Property(entry => entry.UserId).HasMaxLength(450).IsRequired();
        builder.Property(entry => entry.PasswordHash).IsRequired();
        builder.HasIndex(entry => new { entry.UserId, entry.CreatedUtc });
        builder.HasOne<AppUser>().WithMany().HasForeignKey(entry => entry.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
