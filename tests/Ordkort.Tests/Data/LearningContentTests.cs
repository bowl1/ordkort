using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Ordkort.Api.Data;
using Ordkort.Api.Models;
using Ordkort.Api.Scheduling;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Data;

// 验证学习数据完整性和补全规则；自定义内容用例只保护旧版数据，不代表当前有编辑功能。
public sealed class LearningContentTests(PostgresFixture postgres)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero));

    // 每个测试都从干净的数据库开始；类级 fixture 只共享容器，不共享测试数据。
    public Task InitializeAsync() => postgres.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task BundledVocabulary_AllEntries_HaveExamplesUsageAndPronunciationSupport()
    {
        await using var data = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "verbs.json"));
        using var document = await JsonDocument.ParseAsync(data);
        Assert.Equal(515, document.RootElement.GetArrayLength());
        foreach (var entry in document.RootElement.EnumerateArray())
        {
            foreach (var field in new[] { "example", "exampleZh", "usage", "pronunciationText" })
                Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty(field).GetString()), $"Missing {field} for {entry.GetProperty("infinitive")}");
            // 查不到可靠音标时必须提供词典录音，不编造 IPA 来填满表格。
            Assert.True(!string.IsNullOrWhiteSpace(entry.GetProperty("pronunciation").GetString()) ||
                !string.IsNullOrWhiteSpace(entry.GetProperty("audioUrl").GetString()));
            Assert.DoesNotContain("(tr", entry.GetProperty("pronunciationText").GetString());
            Assert.DoesNotContain("(intr", entry.GetProperty("pronunciationText").GetString());
        }
    }

    [Fact]
    public async Task ImportAsync_LearningFields_PersistsAllFields()
    {
        await using var db = postgres.CreateContext();
        using var data = Data();
        var seed = new SeedData(db, time, NullLogger<SeedData>.Instance);

        await seed.ImportAsync(data, CancellationToken.None);

        // 清除内存跟踪后重新查询，确保断言检查的是已保存的数据。
        db.ChangeTracker.Clear();
        var card = await db.Cards.SingleAsync();
        Assert.Equal("Jeg accepterer dit forslag.", card.Example);
        Assert.Equal("我接受你的建议。", card.ExampleZh);
        Assert.Equal("acceptere noget：接受某事。", card.Usage);
        Assert.Equal("[ɑgsεbˈteˀʌ]", card.Pronunciation);
        Assert.Equal("acceptere", card.PronunciationText);
        Assert.Equal("https://static.ordnet.dk/example.mp3", card.AudioUrl);
    }

    [Fact]
    public async Task EnrichAsync_LegacyCard_FillsMissingFieldsOnceWithoutChangingProgress()
    {
        var id = await SeedLegacyCardAsync();
        await using var db = postgres.CreateContext();
        var enricher = new LearningContentEnricher(db, NullLogger<LearningContentEnricher>.Instance);
        using var first = Data();

        Assert.Equal(1, await enricher.EnrichAsync(first, CancellationToken.None));
        using var second = Data();
        Assert.Equal(0, await enricher.EnrichAsync(second, CancellationToken.None));

        db.ChangeTracker.Clear();
        var card = await db.Cards.SingleAsync();
        Assert.Equal(id, card.Id);
        Assert.Equal("Jeg accepterer dit forslag.", card.Example);
        Assert.Equal("我接受你的建议。", card.ExampleZh);
        Assert.Equal("acceptere noget：接受某事。", card.Usage);
        Assert.Equal("[ɑgsεbˈteˀʌ]", card.Pronunciation);
        Assert.Equal("acceptere", card.PronunciationText);
        Assert.Equal("https://static.ordnet.dk/example.mp3", card.AudioUrl);
        Assert.Equal("my original meaning", card.MeaningEn);
        Assert.Equal(2, card.Repetitions);
        Assert.Equal(6, card.IntervalDays);
        Assert.Equal(2.36, card.EaseFactor, precision: 2);
        Assert.Equal(time.GetUtcNow().AddDays(6), card.DueAt);
        Assert.Equal(time.GetUtcNow(), card.CreatedAt);
        Assert.Single(await db.ReviewLogs.ToListAsync());
    }

    [Fact]
    public async Task EnrichAsync_CustomExample_DoesNotOverwriteOrAttachWrongTranslation()
    {
        await SeedLegacyCardAsync();
        await using var db = postgres.CreateContext();
        var card = await db.Cards.SingleAsync();
        card.Example = "Min egen sætning.";
        card.Usage = "My own usage";
        card.Pronunciation = "My own pronunciation";
        await db.SaveChangesAsync();
        var enricher = new LearningContentEnricher(db, NullLogger<LearningContentEnricher>.Instance);
        using var data = Data();

        await enricher.EnrichAsync(data, CancellationToken.None);

        db.ChangeTracker.Clear();
        card = await db.Cards.SingleAsync();
        Assert.Equal("Min egen sætning.", card.Example);
        Assert.Null(card.ExampleZh); // 原例句不同，不能填入来源例句的中文翻译。
        Assert.Equal("My own usage", card.Usage);
        Assert.Equal("My own pronunciation", card.Pronunciation);
    }

    [Fact]
    public async Task EnrichAsync_CustomTranslationOnly_DoesNotAttachDifferentSourceExample()
    {
        await SeedLegacyCardAsync();
        await using var db = postgres.CreateContext();
        var card = await db.Cards.SingleAsync();
        card.ExampleZh = "用户自己写的中文。";
        await db.SaveChangesAsync();
        var enricher = new LearningContentEnricher(db, NullLogger<LearningContentEnricher>.Instance);
        using var data = Data();

        await enricher.EnrichAsync(data, CancellationToken.None);

        db.ChangeTracker.Clear();
        card = await db.Cards.SingleAsync();
        Assert.Null(card.Example);
        Assert.Equal("用户自己写的中文。", card.ExampleZh);
    }

    [Theory]
    [InlineData(2, "acceptere")]
    [InlineData(1, "have")]
    public async Task EnrichAsync_SourceIdentityDoesNotMatch_LeavesCardUnchanged(int rank, string infinitive)
    {
        await SeedLegacyCardAsync();
        await using var db = postgres.CreateContext();
        var enricher = new LearningContentEnricher(db, NullLogger<LearningContentEnricher>.Instance);
        using var data = Data(rank, infinitive);

        Assert.Equal(0, await enricher.EnrichAsync(data, CancellationToken.None));

        Assert.Null((await db.Cards.SingleAsync()).Example);
    }

    private async Task<int> SeedLegacyCardAsync()
    {
        await using var db = postgres.CreateContext();
        var deck = new Deck { Name = "Existing deck", CreatedAt = time.GetUtcNow() };
        db.Decks.Add(deck);
        await db.SaveChangesAsync();
        var card = Card.CreateNew(deck.Id, "acceptere", "accepterer", "accepterede", "accepteret", "my original meaning", "原释义", 1, time.GetUtcNow());
        card.ApplySchedule(new ScheduleResult(2, 6, 2.36, time.GetUtcNow().AddDays(6)));
        db.Cards.Add(card);
        await db.SaveChangesAsync();
        db.ReviewLogs.Add(new ReviewLog { CardId = card.Id, CreatedAt = time.GetUtcNow(), ReviewedAt = time.GetUtcNow(), Quality = 3, IntervalAfter = 6, EaseAfter = 2.36 });
        await db.SaveChangesAsync();
        return card.Id;
    }

    private static MemoryStream Data(int rank = 1, string infinitive = "acceptere") => new(JsonSerializer.SerializeToUtf8Bytes(new[]
    {
        new { rank, infinitive, present = "accepterer", past = "accepterede", pastParticiple = "accepteret", en = "to accept", zh = "接受",
            example = "Jeg accepterer dit forslag.", exampleZh = "我接受你的建议。", usage = "acceptere noget：接受某事。",
            pronunciation = "[ɑgsεbˈteˀʌ]", pronunciationText = "acceptere", audioUrl = "https://static.ordnet.dk/example.mp3" }
    }));
}
