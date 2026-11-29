using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Data;

// 先建立旧版数据库再升级，确认新增列不会破坏已有内容和复习状态。
public sealed class LearningContentMigrationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Migrate_LegacyDatabase_AddsNullableFieldsWithoutChangingReviewState()
    {
        await using var db = postgres.CreateContext();
        await db.Database.EnsureDeletedAsync();
        await db.GetService<IMigrator>().MigrateAsync("20261128015731_InitialCreate");
        // 用旧表结构写入一张已经学习过的词卡，模拟用户升级前的数据。
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "Decks" ("Id", "Name", "CreatedAt") VALUES (1, 'Legacy', '2026-01-01T09:00:00Z');
            INSERT INTO "Cards" ("Id", "DeckId", "Infinitive", "Present", "Past", "PastParticiple",
                "MeaningEn", "MeaningZh", "Example", "FrequencyRank", "EaseFactor", "IntervalDays",
                "Repetitions", "DueAt", "CreatedAt")
            VALUES (1, 1, 'gå', 'går', 'gik', 'gået', 'to walk', '走', 'My example', 171, 2.36, 6,
                2, '2026-01-07T09:00:00Z', '2026-01-01T09:00:00Z');
            """);

        await db.Database.MigrateAsync();

        var card = await db.Cards.SingleAsync();
        Assert.Equal("My example", card.Example);
        Assert.Null(card.ExampleZh);
        Assert.Null(card.Usage);
        Assert.Null(card.Pronunciation);
        Assert.Null(card.PronunciationText);
        Assert.Null(card.AudioUrl);
        Assert.Equal(2.36, card.EaseFactor, precision: 2);
        Assert.Equal(6, card.IntervalDays);
        Assert.Equal(2, card.Repetitions);
        Assert.Equal(new DateTimeOffset(2026, 1, 7, 9, 0, 0, TimeSpan.Zero), card.DueAt);
    }
}
