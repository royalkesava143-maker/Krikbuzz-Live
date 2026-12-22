using Microsoft.EntityFrameworkCore;
using Krikbuzz.Api.Models;

namespace Krikbuzz.Api.Data;

public sealed class AppDbContext(
    DbContextOptions<AppDbContext> options)
    : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<Match> Matches => Set<Match>();

    public DbSet<Ball> Balls => Set<Ball>();

    public DbSet<Prediction> Predictions =>
        Set<Prediction>();

    public DbSet<ChatMessage> ChatMessages =>
        Set<ChatMessage>();

    public DbSet<InningsSummary> InningsSummaries =>
        Set<InningsSummary>();

    protected override void OnModelCreating(
        ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>()
            .HasIndex(u => u.Email)
            .IsUnique();

        modelBuilder.Entity<Ball>()
            .HasIndex(b => new
            {
                b.MatchId,
                b.Seq
            })
            .IsUnique();

        modelBuilder.Entity<Prediction>()
            .HasIndex(p => new
            {
                p.UserId,
                p.MatchId,
                p.Innings,
                p.Over
            })
            .IsUnique();

        modelBuilder.Entity<ChatMessage>()
            .HasIndex(c => new
            {
                c.MatchId,
                c.CreatedAt
            });

        modelBuilder.Entity<InningsSummary>()
            .HasIndex(s => new
            {
                s.MatchId,
                s.Innings
            })
            .IsUnique();

        modelBuilder.Entity<Ball>()
            .HasOne<Match>()
            .WithMany()
            .HasForeignKey(b => b.MatchId);

        modelBuilder.Entity<Prediction>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(p => p.UserId);

        modelBuilder.Entity<Prediction>()
            .HasOne<Match>()
            .WithMany()
            .HasForeignKey(p => p.MatchId);

        modelBuilder.Entity<ChatMessage>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(c => c.UserId);

        modelBuilder.Entity<ChatMessage>()
            .HasOne<Match>()
            .WithMany()
            .HasForeignKey(c => c.MatchId);

        modelBuilder.Entity<InningsSummary>()
            .HasOne<Match>()
            .WithMany()
            .HasForeignKey(s => s.MatchId);
    }
}
