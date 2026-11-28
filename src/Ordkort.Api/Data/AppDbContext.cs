using Microsoft.EntityFrameworkCore;
using Ordkort.Api.Models;

namespace Ordkort.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Deck> Decks => Set<Deck>();
    public DbSet<Card> Cards => Set<Card>();
    public DbSet<ReviewLog> ReviewLogs => Set<ReviewLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Card>(card =>
        {
            card.HasIndex(c => new { c.DeckId, c.DueAt });
            card.HasIndex(c => new { c.DeckId, c.Infinitive }).IsUnique();
            card.HasOne(c => c.Deck)
                .WithMany(d => d.Cards)
                .HasForeignKey(c => c.DeckId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ReviewLog>(log =>
        {
            log.HasIndex(r => r.ReviewedAt);
            log.HasOne(r => r.Card)
                .WithMany(c => c.ReviewLogs)
                .HasForeignKey(r => r.CardId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
