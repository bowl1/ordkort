using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Ordkort.Api.Data;
using Ordkort.Api.Models;
using Ordkort.Api.Scheduling;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Data;

// 验证首次导入的分组、初始排程、无效条目跳过和重复运行保护。
public sealed class SeedDataTests(PostgresFixture postgres)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero));

    // 每个测试都从干净的数据库开始；类级 fixture 只共享容器，不共享测试数据。
    public Task InitializeAsync() => postgres.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ImportAsync_EmptyDatabase_GroupsByHundredAndSetsDefaults()
    {
        await using var db = postgres.CreateContext();
        var importer = new SeedData(db, time, new TestLogger());
        using var data = JsonStream(new[] { Verb(201), Verb(1), Verb(100), Verb(101), Verb(200) });

        var imported = await importer.ImportAsync(data, CancellationToken.None);

        Assert.Equal(5, imported);
        db.ChangeTracker.Clear();
        var decks = await db.Decks.Include(d => d.Cards).OrderBy(d => d.Id).ToListAsync();
        Assert.Equal(new[] { "Common verbs 1–100", "Common verbs 101–200", "Common verbs 201–300" }, decks.Select(d => d.Name));
        Assert.Equal(new[] { 2, 2, 1 }, decks.Select(d => d.Cards.Count));
        Assert.All(decks, deck => Assert.Equal(time.GetUtcNow(), deck.CreatedAt));
        Assert.All(decks.SelectMany(d => d.Cards), card =>
        {
            Assert.Equal(2.5, card.EaseFactor, precision: 2);
            Assert.Equal(0, card.IntervalDays);
            Assert.Equal(0, card.Repetitions);
            Assert.Equal(time.GetUtcNow(), card.CreatedAt);
            Assert.Equal(time.GetUtcNow(), card.DueAt);
            Assert.True(card.IsDue(time.GetUtcNow()));
        });
    }

    [Fact]
    public async Task ImportAsync_SecondRun_PreservesCardsAndReviewProgress()
    {
        await using var db = postgres.CreateContext();
        var importer = new SeedData(db, time, new TestLogger());
        using var first = JsonStream(new[] { Verb(1) });
        await importer.ImportAsync(first, CancellationToken.None);
        var card = await db.Cards.SingleAsync();
        var expected = new ScheduleResult(2, 6, 2.36, time.GetUtcNow().AddDays(6));
        card.ApplySchedule(expected);
        await db.SaveChangesAsync();
        time.Advance(TimeSpan.FromDays(1));
        using var second = JsonStream(new[] { Verb(1), Verb(2) });

        Assert.Equal(0, await importer.ImportAsync(second, CancellationToken.None));

        db.ChangeTracker.Clear();
        Assert.Single(await db.Decks.ToListAsync());
        var saved = await db.Cards.SingleAsync();
        Assert.Equal(card.Id, saved.Id);
        Assert.Equal(expected.Repetitions, saved.Repetitions);
        Assert.Equal(expected.IntervalDays, saved.IntervalDays);
        Assert.Equal(expected.EaseFactor, saved.EaseFactor, precision: 2);
        Assert.Equal(expected.DueAt, saved.DueAt);
    }

    [Fact]
    public async Task ImportAsync_ExistingManualDeck_DoesNotImport()
    {
        await using var db = postgres.CreateContext();
        db.Decks.Add(new Deck { Name = "My own deck", CreatedAt = time.GetUtcNow() });
        await db.SaveChangesAsync();
        var importer = new SeedData(db, time, new TestLogger());
        using var data = JsonStream(new[] { Verb(1) });

        Assert.Equal(0, await importer.ImportAsync(data, CancellationToken.None));

        Assert.Equal("My own deck", (await db.Decks.SingleAsync()).Name);
        Assert.Empty(await db.Cards.ToListAsync());
    }

    [Theory]
    [InlineData("rank", 0)]
    [InlineData("infinitive", " ")]
    [InlineData("present", null)]
    [InlineData("past", "")]
    [InlineData("pastParticiple", " ")]
    [InlineData("en", null)]
    [InlineData("zh", "")]
    [InlineData("rank", "not a number")]
    public async Task ImportAsync_InvalidEntry_LogsAndImportsValidRemainder(string field, object? value)
    {
        await using var db = postgres.CreateContext();
        var logger = new TestLogger();
        var invalid = Verb(2);
        invalid[field] = value;
        var importer = new SeedData(db, time, logger);
        using var data = JsonStream(new object?[] { invalid, null, 42, Verb(1), Verb(3) });

        Assert.Equal(2, await importer.ImportAsync(data, CancellationToken.None));

        Assert.Equal(new[] { 1, 3 }, await db.Cards.OrderBy(c => c.FrequencyRank).Select(c => c.FrequencyRank).ToArrayAsync());
        Assert.Equal(3, logger.Warnings.Count);
    }

    [Fact]
    public async Task ImportAsync_DuplicateRankOrInfinitive_SkipsDuplicatesAcrossDecks()
    {
        await using var db = postgres.CreateContext();
        var sameRank = Verb(1, "different-test-word");
        var sameWord = Verb(101, "test-1");
        var logger = new TestLogger();
        var importer = new SeedData(db, time, logger);
        using var data = JsonStream(new[] { Verb(1), sameRank, sameWord, Verb(102) });

        Assert.Equal(2, await importer.ImportAsync(data, CancellationToken.None));

        Assert.Equal(2, await db.Cards.CountAsync());
        Assert.Equal(2, logger.Warnings.Count);
    }

    [Fact]
    public async Task ImportAsync_NoValidEntries_CreatesNoEmptyDecks()
    {
        await using var db = postgres.CreateContext();
        var importer = new SeedData(db, time, new TestLogger());
        using var data = JsonStream(new object?[] { null, 42 });

        Assert.Equal(0, await importer.ImportAsync(data, CancellationToken.None));

        Assert.Empty(await db.Decks.ToListAsync());
    }

    [Fact]
    public async Task ImportAsync_BundledPdfVocabulary_ImportsAll515EntriesIntoSixDecks()
    {
        await using var db = postgres.CreateContext();
        var logger = new TestLogger();
        var importer = new SeedData(db, time, logger);
        await using var data = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "verbs.json"));

        Assert.Equal(515, await importer.ImportAsync(data, CancellationToken.None));

        db.ChangeTracker.Clear();
        var counts = await db.Decks.OrderBy(d => d.Id).Select(d => d.Cards.Count).ToArrayAsync();
        Assert.Equal(new[] { 100, 100, 100, 100, 100, 15 }, counts);
        Assert.Empty(logger.Warnings);
        Assert.Equal(515, await db.Cards.Select(c => c.Infinitive).Distinct().CountAsync());
        Assert.Equal(Enumerable.Range(1, 515), await db.Cards.OrderBy(c => c.FrequencyRank).Select(c => c.FrequencyRank).ToArrayAsync());
        Assert.Equal("acceptere", (await db.Cards.SingleAsync(c => c.FrequencyRank == 1)).Infinitive);
        Assert.Equal("åbne", (await db.Cards.SingleAsync(c => c.FrequencyRank == 515)).Infinitive);
        Assert.True(await db.Cards.AnyAsync(c => c.Infinitive == "koncentrere sig"));
        Assert.True(await db.Cards.AnyAsync(c => c.Infinitive == "hænge, (tr)."));
        Assert.True(await db.Cards.AnyAsync(c => c.Infinitive == "hænge (intr)."));
    }

    // 合成标识只用于边界和校验测试，不会进入正式词表。
    private static Dictionary<string, object?> Verb(int rank, string? infinitive = null) => new()
    {
        ["rank"] = rank, ["infinitive"] = infinitive ?? $"test-{rank}",
        ["present"] = "går", ["past"] = "gik", ["pastParticiple"] = "gået", ["en"] = "to walk", ["zh"] = "走"
    };

    private static MemoryStream JsonStream<T>(T data) => new(JsonSerializer.SerializeToUtf8Bytes(data));

    // 收集导入警告，测试可据此确认无效条目被报告，而不是静默丢弃。
    private sealed class TestLogger : ILogger<SeedData>
    {
        public List<string> Warnings { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning) Warnings.Add(formatter(state, exception));
        }
    }
}
