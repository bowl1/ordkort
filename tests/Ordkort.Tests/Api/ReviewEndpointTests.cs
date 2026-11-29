using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Ordkort.Api.Models;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Api;

// 从 HTTP 入口验证评分校验、复习状态和日志保存，以及到期列表的变化。
public sealed class ReviewEndpointTests(PostgresFixture postgres)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero));
    private WebApplicationFactory<Program> factory = null!;
    private HttpClient client = null!;

    // IAsyncLifetime 在每个测试前执行：清库、替换配置，然后创建测试客户端。
    public async Task InitializeAsync()
    {
        await postgres.ResetAsync();
        factory = new ApiFactory().WithWebHostBuilder(builder =>
        {
            // 接口连接到 fixture 的临时数据库，而不是 appsettings 中的本地数据库。
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = postgres.ConnectionString
                }));
            builder.ConfigureServices(services =>
            {
                // 替换生产时钟，保证到期判断和日志时间可预测。
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(time);
            });
        });
        client = factory.CreateClient();
    }

    // 每个测试结束后释放客户端和测试应用，避免资源留到下一次测试。
    public async Task DisposeAsync()
    {
        client?.Dispose();
        if (factory is not null) await factory.DisposeAsync();
    }

    [Theory]
    [InlineData(1, 0, 2.5)]
    [InlineData(3, 1, 2.36)]
    [InlineData(4, 1, 2.5)]
    [InlineData(5, 1, 2.6)]
    public async Task SubmitReview_ValidQuality_ReturnsScheduleAndPersistsLog(
        int quality, int repetitions, double ease)
    {
        var (_, id) = await SeedCardAsync();

        using var response = await client.PostAsJsonAsync($"/api/cards/{id}/review", new { quality });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(id, result.GetProperty("cardId").GetInt32());
        Assert.Equal(repetitions, result.GetProperty("repetitions").GetInt32());
        Assert.Equal(1, result.GetProperty("intervalDays").GetInt32());
        Assert.Equal(ease, result.GetProperty("easeFactor").GetDouble(), precision: 2);
        Assert.Equal(time.GetUtcNow().AddDays(1), result.GetProperty("dueAt").GetDateTimeOffset());
        await using var db = postgres.CreateContext();
        var log = await db.ReviewLogs.SingleAsync();
        Assert.Equal(id, log.CardId);
        Assert.Equal(quality, log.Quality);
        Assert.Equal(1, log.IntervalAfter);
        Assert.Equal(ease, log.EaseAfter, precision: 2);
        Assert.Equal(time.GetUtcNow(), log.ReviewedAt);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(6)]
    public async Task SubmitReview_InvalidQuality_ReturnsBadRequestWithoutChanges(int quality)
    {
        var (_, id) = await SeedCardAsync();

        using var response = await client.PostAsJsonAsync($"/api/cards/{id}/review", new { quality });

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        await AssertUnchangedAsync();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"quality\":null}")]
    [InlineData("{\"quality\":\"Good\"}")]
    [InlineData("{")]
    public async Task SubmitReview_InvalidJsonBody_ReturnsBadRequestWithoutChanges(string json)
    {
        var (_, id) = await SeedCardAsync();
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        using var response = await client.PostAsync($"/api/cards/{id}/review", content);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        await AssertUnchangedAsync();
    }

    [Fact]
    public async Task SubmitReview_UnknownCard_ReturnsNotFound()
    {
        using var response = await client.PostAsJsonAsync("/api/cards/999/review", new { quality = 4 });

        await AssertProblemAsync(response, HttpStatusCode.NotFound);
        await using var db = postgres.CreateContext();
        Assert.Empty(await db.ReviewLogs.ToListAsync());
    }

    [Fact]
    public async Task SubmitReview_Good_RemovesCardUntilDueAndUsesSavedStateForNextReview()
    {
        var (deckId, id) = await SeedCardAsync();
        Assert.Equal(1, (await GetDueAsync(deckId)).GetArrayLength());

        using var first = await client.PostAsJsonAsync($"/api/cards/{id}/review", new { quality = 4 });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(0, (await GetDueAsync(deckId)).GetArrayLength());
        time.Advance(TimeSpan.FromDays(1));
        Assert.Equal(1, (await GetDueAsync(deckId)).GetArrayLength());
        using var second = await client.PostAsJsonAsync($"/api/cards/{id}/review", new { quality = 4 });
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var result = await second.Content.ReadFromJsonAsync<JsonElement>();
        // 第二次应读取第一次保存的次数，间隔从 1 天进入 6 天。
        Assert.Equal(2, result.GetProperty("repetitions").GetInt32());
        Assert.Equal(6, result.GetProperty("intervalDays").GetInt32());
        Assert.Equal(time.GetUtcNow().AddDays(6), result.GetProperty("dueAt").GetDateTimeOffset());
        Assert.Equal(0, (await GetDueAsync(deckId)).GetArrayLength());
        await using var db = postgres.CreateContext();
        Assert.Equal(2, await db.ReviewLogs.CountAsync());
    }

    private async Task<(int DeckId, int CardId)> SeedCardAsync()
    {
        await using var db = postgres.CreateContext();
        var deck = new Deck { Name = "Test deck", CreatedAt = time.GetUtcNow() };
        db.Decks.Add(deck);
        await db.SaveChangesAsync();
        var card = Card.CreateNew(deck.Id, "gå", "går", "gik", "gået", "to walk", "走", 3, time.GetUtcNow());
        db.Cards.Add(card);
        await db.SaveChangesAsync();
        return (deck.Id, card.Id);
    }

    private async Task<JsonElement> GetDueAsync(int deckId)
    {
        using var response = await client.GetAsync($"/api/decks/{deckId}/due");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task AssertUnchangedAsync()
    {
        await using var db = postgres.CreateContext();
        var card = await db.Cards.SingleAsync();
        Assert.Equal(0, card.Repetitions);
        Assert.Equal(0, card.IntervalDays);
        Assert.Equal(2.5, card.EaseFactor, precision: 2);
        Assert.Equal(time.GetUtcNow(), card.DueAt);
        Assert.Empty(await db.ReviewLogs.ToListAsync());
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal((int)status, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetInt32());
    }
}
