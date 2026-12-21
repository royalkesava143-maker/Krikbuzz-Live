using Krikbuzz.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Krikbuzz.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(
        DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Match> Matches => Set<Match>();
    public DbSet<Ball> Balls => Set<Ball>();
    public DbSet<Prediction> Predictions => Set<Prediction>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();

    protected override void OnModelCreating(
        ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>()
            .HasIndex(x => x.Email)
            .IsUnique();

        modelBuilder.Entity<Ball>()
            .HasIndex(x => new { x.MatchId, x.Seq })
            .IsUnique();

        modelBuilder.Entity<Prediction>()
            .HasIndex(x => new
            {
                x.UserId,
                x.MatchId,
                x.Innings,
                x.Over
            })
            .IsUnique();

        modelBuilder.Entity<ChatMessage>()
            .HasIndex(x => new
            {
                x.MatchId,
                x.CreatedAt
            });

        modelBuilder.Entity<Ball>()
            .HasOne<Match>()
            .WithMany()
            .HasForeignKey(x => x.MatchId);

        modelBuilder.Entity<Prediction>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId);

        modelBuilder.Entity<Prediction>()
            .HasOne<Match>()
            .WithMany()
            .HasForeignKey(x => x.MatchId);

        modelBuilder.Entity<ChatMessage>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId);

        modelBuilder.Entity<ChatMessage>()
            .HasOne<Match>()
            .WithMany()
            .HasForeignKey(x => x.MatchId);
    }
}