using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Ordkort.Api.Models;
using Ordkort.Api.Scheduling;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Api;

// 固定并推进测试时间，验证到期边界、排序、数量限制和卡组隔离。
public sealed class DueCardEndpointTests(PostgresFixture postgres)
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
                // 接口从同一个可控时钟读取“现在”，测试无需真正等待一天。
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

    [Fact]
    public async Task GetDueCards_MixedDueDates_ReturnsOnlyDueCardsInRequestedDeck()
    {
        var deckId = await CreateDeckAsync();
        var otherDeck = await CreateDeckAsync();
        var now = time.GetUtcNow();
        var ids = await SeedCardsAsync(deckId, now.AddSeconds(-1), now, now.AddSeconds(1));
        await SeedCardsAsync(otherDeck, now.AddDays(-1));

        var cards = await GetDueAsync(deckId);

        Assert.Equal(new[] { ids[0], ids[1] }, Ids(cards));
        Assert.All(cards.EnumerateArray(), card =>
            Assert.Equal(deckId, card.GetProperty("deckId").GetInt32()));
    }

    [Fact]
    public async Task GetDueCards_UnsortedDueDates_ReturnsOldestFirst()
    {
        var deckId = await CreateDeckAsync();
        var now = time.GetUtcNow();
        var ids = await SeedCardsAsync(deckId, now, now.AddDays(-2), now.AddDays(-1));

        var cards = await GetDueAsync(deckId);

        Assert.Equal(new[] { ids[1], ids[2], ids[0] }, Ids(cards));
    }

    [Fact]
    public async Task GetDueCards_EqualDueDates_UsesIdAsStableTieBreaker()
    {
        var deckId = await CreateDeckAsync();
        var ids = await SeedCardsAsync(deckId, time.GetUtcNow(), time.GetUtcNow());

        var cards = await GetDueAsync(deckId, "1");

        Assert.Equal(new[] { ids[0] }, Ids(cards));
    }

    [Fact]
    public async Task GetDueCards_ExplicitLimit_ReturnsOnlyOldestRequestedCount()
    {
        var deckId = await CreateDeckAsync();
        var now = time.GetUtcNow();
        var ids = await SeedCardsAsync(deckId, now, now.AddDays(-2), now.AddDays(-1));

        var cards = await GetDueAsync(deckId, "2");

        Assert.Equal(new[] { ids[1], ids[2] }, Ids(cards));
    }

    [Fact]
    public async Task GetDueCards_NoLimit_DefaultsToTwenty()
    {
        var deckId = await CreateDeckAsync();
        var ids = await SeedCardsAsync(deckId, Enumerable.Repeat(time.GetUtcNow(), 25).ToArray());

        var cards = await GetDueAsync(deckId);

        Assert.Equal(ids.Take(20).ToArray(), Ids(cards));
    }

    [Fact]
    public async Task GetDueCards_TimeAdvanced_CardAppearsExactlyAtDueTime()
    {
        var deckId = await CreateDeckAsync();
        var ids = await SeedCardsAsync(deckId, time.GetUtcNow().AddDays(1));
        Assert.Empty(Ids(await GetDueAsync(deckId)));

        // 先快进到到期前一秒，再推进一秒，明确验证 <= 的边界。
        time.Advance(TimeSpan.FromDays(1) - TimeSpan.FromSeconds(1));
        Assert.Empty(Ids(await GetDueAsync(deckId)));
        time.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(ids, Ids(await GetDueAsync(deckId)));
    }

    [Fact]
    public async Task GetDueCards_EmptyDeck_ReturnsEmptyArray()
    {
        var deckId = await CreateDeckAsync();

        var cards = await GetDueAsync(deckId);

        Assert.Empty(Ids(cards));
    }

    [Fact]
    public async Task GetDueCards_UnknownDeck_ReturnsNotFoundProblem()
    {
        using var response = await client.GetAsync("/api/decks/999/due");

        await AssertProblemAsync(response, HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("2147483648")]
    public async Task GetDueCards_InvalidLimit_ReturnsBadRequestProblem(string limit)
    {
        var deckId = await CreateDeckAsync();

        using var response = await client.GetAsync($"/api/decks/{deckId}/due?limit={limit}");

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    private async Task<int> CreateDeckAsync()
    {
        using var response = await client.PostAsJsonAsync("/api/decks", new { name = "Test deck" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private async Task<int[]> SeedCardsAsync(int deckId, params DateTimeOffset[] dueDates)
    {
        await using var db = postgres.CreateContext();
        // 带编号的 infinitive 仅是隔离测试用的标识，不写入正式动词数据。
        var cards = dueDates.Select((due, index) =>
        {
            var card = Card.CreateNew(deckId, $"test-{index}", "går", "gik", "gået", "to walk", "走", index + 1, time.GetUtcNow());
            card.ApplySchedule(new ScheduleResult(1, 1, 2.5, due));
            return card;
        }).ToArray();
        db.Cards.AddRange(cards);
        await db.SaveChangesAsync();
        return cards.Select(card => card.Id).ToArray();
    }

    private async Task<JsonElement> GetDueAsync(int deckId, string? limit = null)
    {
        var path = $"/api/decks/{deckId}/due";
        if (limit is not null) path += $"?limit={limit}";
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static int[] Ids(JsonElement cards) =>
        cards.EnumerateArray().Select(card => card.GetProperty("id").GetInt32()).ToArray();

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal((int)status, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetInt32());
    }
}
