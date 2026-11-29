using Microsoft.EntityFrameworkCore;
using Npgsql;
using Ordkort.Api.Models;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Data;

// 直接访问 PostgreSQL，验证迁移、唯一约束、实体关联和级联删除。
public sealed class AppDbContextTests(PostgresFixture fixture)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);

    // 每个测试都从干净的数据库开始；类级 fixture 只共享容器，不共享测试数据。
    public Task InitializeAsync() => fixture.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Migrations_ApplyToEmptyDatabase()
    {
        await using var db = fixture.CreateContext();

        Assert.Equal(new[] { "20261128015731_InitialCreate", "20261129182134_AddLearningContent" }, await db.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Empty(await db.Decks.ToListAsync());
        Assert.Empty(await db.Cards.ToListAsync());
        Assert.Empty(await db.ReviewLogs.ToListAsync());
    }

    [Fact]
    public async Task Card_DuplicateInfinitiveInSameDeck_Throws()
    {
        await using var db = fixture.CreateContext();
        var deck = new Deck { Name = "Test deck", CreatedAt = Now };
        db.Decks.Add(deck);
        await db.SaveChangesAsync();
        db.Cards.Add(NewCard(deck.Id));
        await db.SaveChangesAsync();
        db.Cards.Add(NewCard(deck.Id));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        var postgres = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        Assert.Equal("IX_Cards_DeckId_Infinitive", postgres.ConstraintName);
    }

    [Fact]
    public async Task Card_SameInfinitiveInDifferentDecks_SavesBoth()
    {
        await using var db = fixture.CreateContext();
        var first = new Deck { Name = "First", CreatedAt = Now };
        var second = new Deck { Name = "Second", CreatedAt = Now };
        db.Decks.AddRange(first, second);
        await db.SaveChangesAsync();
        db.Cards.AddRange(NewCard(first.Id), NewCard(second.Id));

        await db.SaveChangesAsync();

        Assert.Equal(2, await db.Cards.CountAsync());
    }

    [Fact]
    public async Task Card_SaveAndReload_PreservesVocabularyAndSchedule()
    {
        await using var db = fixture.CreateContext();
        var deck = new Deck { Name = "Verbs", Description = "Test", CreatedAt = Now };
        db.Decks.Add(deck);
        await db.SaveChangesAsync();
        var importedAt = Now.ToOffset(TimeSpan.FromHours(1));
        var card = Card.CreateNew(deck.Id, "gå", "går", "gik", "gået", "to walk", "走", 3, importedAt, "Jeg går.");
        db.Cards.Add(card);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var saved = await db.Cards.Include(c => c.Deck).SingleAsync();

        Assert.Equal("Verbs", saved.Deck.Name);
        Assert.Equal("Test", saved.Deck.Description);
        Assert.Equal("gå", saved.Infinitive);
        Assert.Equal("går", saved.Present);
        Assert.Equal("gik", saved.Past);
        Assert.Equal("gået", saved.PastParticiple);
        Assert.Equal("to walk", saved.MeaningEn);
        Assert.Equal("走", saved.MeaningZh);
        Assert.Equal("Jeg går.", saved.Example);
        Assert.Equal(3, saved.FrequencyRank);
        Assert.Equal(2.5, saved.EaseFactor, precision: 2);
        Assert.Equal(0, saved.IntervalDays);
        Assert.Equal(0, saved.Repetitions);
        Assert.Equal(Now, saved.DueAt);
        Assert.Equal(Now, saved.CreatedAt);
    }

    [Fact]
    public async Task Deck_Delete_CascadesToCardsAndReviewLogs()
    {
        await using var db = fixture.CreateContext();
        var deck = new Deck { Name = "Test", CreatedAt = Now };
        db.Decks.Add(deck);
        await db.SaveChangesAsync();
        var card = NewCard(deck.Id);
        db.Cards.Add(card);
        await db.SaveChangesAsync();
        db.ReviewLogs.Add(new ReviewLog
        {
            CardId = card.Id, CreatedAt = Now, ReviewedAt = Now,
            Quality = 4, IntervalAfter = 1, EaseAfter = 2.5
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        db.Decks.Remove(await db.Decks.SingleAsync());

        await db.SaveChangesAsync();

        Assert.Empty(await db.Cards.ToListAsync());
        Assert.Empty(await db.ReviewLogs.ToListAsync());
    }

    private static Card NewCard(int deckId) =>
        Card.CreateNew(deckId, "gå", "går", "gik", "gået", "to walk", "走", 3, Now);
}
