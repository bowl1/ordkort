using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Ordkort.Api.Models;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Api;

// 从 HTTP 入口验证统计口径；使用真实 PostgreSQL 和可控 UTC 时钟。
public sealed class StatsEndpointTests(PostgresFixture postgres)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 1, 10, 12, 0, 0, TimeSpan.Zero));
    private WebApplicationFactory<Program> factory = null!;
    private HttpClient client = null!;

    public async Task InitializeAsync()
    {
        await postgres.ResetAsync();
        factory = new ApiFactory().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    // 故意使用非 UTC 的数据库会话时区，验证统计仍按 UTC 划分日期。
                    ["ConnectionStrings:Default"] = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
                    {
                        Timezone = "Europe/Copenhagen"
                    }.ConnectionString
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(time);
            });
        });
        client = factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        client?.Dispose();
        if (factory is not null) await factory.DisposeAsync();
    }

    [Fact]
    public async Task GetStats_EmptyDatabase_ReturnsZeroCounts()
    {
        var stats = await GetStatsAsync();

        AssertStats(stats, total: 0, due: 0, reviewed: 0, streak: 0);
        // 固定响应契约，只暴露四个统计值，不返回数据库实体。
        Assert.Equal(new[] { "dueCount", "reviewedToday", "streakDays", "totalCards" },
            stats.EnumerateObject().Select(p => p.Name).OrderBy(name => name));
    }

    [Fact]
    public async Task GetStats_MultipleDecks_CountsOverdueAndExactlyDueButNotFutureCards()
    {
        var now = time.GetUtcNow();
        await AddCardAsync(now.AddDays(-1));
        await AddCardAsync(now);
        await AddCardAsync(now.AddSeconds(1));
        await AddCardAsync(now.AddDays(1));

        var stats = await GetStatsAsync();

        AssertStats(stats, total: 4, due: 2, reviewed: 0, streak: 0);
    }

    [Fact]
    public async Task GetStats_ReviewTimes_CountsTodayFromUtcMidnightThroughNow()
    {
        var id = await AddCardAsync(time.GetUtcNow());
        var midnight = new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero);
        await AddLogsAsync(id, midnight.AddTicks(-10), midnight, time.GetUtcNow(),
            time.GetUtcNow().AddSeconds(1), midnight.AddDays(1));

        var stats = await GetStatsAsync();

        // 同一卡片今天的两次复习分别计数；未来日志不能提前增加统计。
        AssertStats(stats, total: 1, due: 1, reviewed: 2, streak: 2);
    }

    [Theory]
    [InlineData("0,-1,-2,-4", 3)]
    [InlineData("-1,-2,-3", 3)]
    [InlineData("0,0,-1,-1,-2", 3)]
    [InlineData("-2,-3", 0)]
    [InlineData("0,-2", 1)]
    [InlineData("1", 0)]
    [InlineData("1,-1,-2", 2)]
    public async Task GetStats_ReviewDates_CountsConsecutiveDaysOncePerUtcDate(string offsets, int expected)
    {
        var id = await AddCardAsync(time.GetUtcNow());
        // 每条数据是相对于今天的日期；缺一天即中断，同一天多次不增加天数。
        var midnight = new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero);
        await AddLogsAsync(id, offsets.Split(',').Select(s => midnight.AddDays(int.Parse(s))).ToArray());

        var stats = await GetStatsAsync();

        Assert.Equal(expected, stats.GetProperty("streakDays").GetInt32());
    }

    [Fact]
    public async Task GetStats_ClockCrossesUtcMidnight_ResetsDailyCountAndPreservesYesterdayStreak()
    {
        var tomorrow = new DateTimeOffset(2026, 1, 11, 0, 0, 0, TimeSpan.Zero);
        var id = await AddCardAsync(tomorrow);
        await AddLogsAsync(id, time.GetUtcNow());
        AssertStats(await GetStatsAsync(), total: 1, due: 0, reviewed: 1, streak: 1);

        // 不等待真实时间：推进到恰好 UTC 午夜，同时验证 dueCount 的时间边界。
        time.Advance(tomorrow - time.GetUtcNow());

        AssertStats(await GetStatsAsync(), total: 1, due: 1, reviewed: 0, streak: 1);
        time.Advance(TimeSpan.FromDays(1));
        AssertStats(await GetStatsAsync(), total: 1, due: 1, reviewed: 0, streak: 0);
    }

    [Fact]
    public async Task GetStats_AfterSubmittingTwoReviews_CountsLogsAndUpdatedSchedule()
    {
        var id = await AddCardAsync(time.GetUtcNow());
        for (var review = 0; review < 2; review++)
        {
            using var response = await client.PostAsJsonAsync($"/api/cards/{id}/review", new { quality = 4 });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        AssertStats(await GetStatsAsync(), total: 1, due: 0, reviewed: 2, streak: 1);
    }

    private async Task<JsonElement> GetStatsAsync()
    {
        using var response = await client.GetAsync("/api/stats");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static void AssertStats(JsonElement stats, int total, int due, int reviewed, int streak)
    {
        Assert.Equal(total, stats.GetProperty("totalCards").GetInt32());
        Assert.Equal(due, stats.GetProperty("dueCount").GetInt32());
        Assert.Equal(reviewed, stats.GetProperty("reviewedToday").GetInt32());
        Assert.Equal(streak, stats.GetProperty("streakDays").GetInt32());
    }

    private async Task<int> AddCardAsync(DateTimeOffset dueAt)
    {
        await using var db = postgres.CreateContext();
        var deck = new Deck { Name = "Stats test", CreatedAt = time.GetUtcNow() };
        db.Decks.Add(deck);
        await db.SaveChangesAsync();
        var card = Card.CreateNew(deck.Id, "gå", "går", "gik", "gået", "to walk", "走", 171, dueAt);
        db.Cards.Add(card);
        await db.SaveChangesAsync();
        return card.Id;
    }

    private async Task AddLogsAsync(int cardId, params DateTimeOffset[] reviewedAt)
    {
        await using var db = postgres.CreateContext();
        db.ReviewLogs.AddRange(reviewedAt.Select(at => new ReviewLog
        {
            CardId = cardId, CreatedAt = at, ReviewedAt = at,
            Quality = 4, IntervalAfter = 1, EaseAfter = 2.5
        }));
        await db.SaveChangesAsync();
    }
}
