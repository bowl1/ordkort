using Microsoft.EntityFrameworkCore;
using Ordkort.Api.Models;

namespace Ordkort.Api.Data;

// EF Core 的数据库入口：查询实体、跟踪变化，并通过 SaveChangesAsync 保存。
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    // DbSet 是实体的查询和增删入口，对应数据库中的三张表。
    public DbSet<Deck> Decks => Set<Deck>();
    public DbSet<Card> Cards => Set<Card>();
    public DbSet<ReviewLog> ReviewLogs => Set<ReviewLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Card>(card =>
        {
            // 联合索引加快卡组内的到期查询；唯一索引防止同组重复不定式。
            card.HasIndex(c => new { c.DeckId, c.DueAt });
            card.HasIndex(c => new { c.DeckId, c.Infinitive }).IsUnique();
            // 词卡属于一个卡组；删除卡组时由数据库级联删除其词卡。
            card.HasOne(c => c.Deck)
                .WithMany(d => d.Cards)
                .HasForeignKey(c => c.DeckId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ReviewLog>(log =>
        {
            // 按复习时间建索引便于统计；删除词卡时同时删除相关历史。
            log.HasIndex(r => r.ReviewedAt);
            log.HasOne(r => r.Card)
                .WithMany(c => c.ReviewLogs)
                .HasForeignKey(r => r.CardId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
