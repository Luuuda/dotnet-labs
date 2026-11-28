using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Auth.Api.Data;

/// <summary>
/// База IdentityDb: стандартні таблиці Identity (AspNetUsers, AspNetRoles, AspNetUserRoles, AspNetUserClaims,
/// AspNetUserTokens …) + власна таблиця RefreshTokens. Схема створюється міграціями (Migrations/).
/// </summary>
public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(e =>
        {
            e.Property(u => u.FullName).HasMaxLength(200);
        });

        builder.Entity<RefreshToken>(e =>
        {
            e.ToTable("RefreshTokens");
            e.HasKey(t => t.Id);
            e.Property(t => t.TokenHash).HasMaxLength(88).IsRequired();
            e.HasIndex(t => t.TokenHash).IsUnique();
            e.Property(t => t.ReplacedByTokenHash).HasMaxLength(88);
            e.Property(t => t.CreatedByIp).HasMaxLength(64);
            e.Property(t => t.RevokedByIp).HasMaxLength(64);
            e.Property(t => t.RevokedReason).HasMaxLength(200);
            e.HasIndex(t => new { t.UserId, t.ExpiresAt });
            e.HasOne(t => t.User).WithMany(u => u.RefreshTokens).HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Ignore(t => t.IsActive);
            e.Ignore(t => t.IsExpired);
            e.Ignore(t => t.IsRevoked);
        });
    }
}
