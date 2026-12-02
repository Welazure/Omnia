using Microsoft.EntityFrameworkCore;

namespace Omnia.Api.Data;

public sealed class OmniaDbContext(DbContextOptions<OmniaDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<Clip> Clips => Set<Clip>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(user =>
        {
            user.ToTable("Users");
            user.HasKey(u => u.Id);
            user.Property(u => u.Email)
                .HasConversion(email => email.ToLowerInvariant(), email => email);
            user.HasIndex(u => u.Email).IsUnique();
        });

        modelBuilder.Entity<Clip>(clip =>
        {
            clip.ToTable("Clips");
            clip.HasKey(c => c.Id);
            clip.Property(c => c.Sequence).ValueGeneratedOnAdd();
            clip.Property(c => c.Content).IsRequired();
            clip.HasOne<User>()
                .WithMany()
                .HasForeignKey(c => c.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // One index serves the bounded list query: filter by user, order by sequence desc.
            clip.HasIndex(c => new { c.UserId, c.Sequence })
                .IsDescending(false, true)
                .HasDatabaseName("IX_Clips_UserId_Sequence");
        });

        modelBuilder.Entity<RefreshToken>(token =>
        {
            token.ToTable("RefreshTokens");
            token.HasKey(t => t.Id);
            token.Property(t => t.TokenHash).IsRequired();
            token.HasIndex(t => t.TokenHash).IsUnique();
            token.HasIndex(t => t.UserId);
            token.HasOne(t => t.User)
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
