using System.Net;
using System.Net.Http.Json;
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

// 验证固定词卡的列表、搜索和学习字段，不通过 HTTP 创建测试数据。
public sealed class CardEndpointTests(PostgresFixture postgres)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero));
    private WebApplicationFactory<Program> factory = null!;
    private HttpClient client = null!;

    // IAsyncLifetime 在每个测试前执行：清库、替换配置，然后创建测试客户端。
    public async Task InitializeAsync()
    {
        // 每项测试重建临时数据库，避免重复词卡或复习状态影响其他测试。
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
    [InlineData("GÅ")]
    [InlineData("WALK")]
    [InlineData("走")]
    public async Task ListCards_Search_FindsByInfinitiveAndMeanings(string search)
    {
        var deckId = await CreateDeckAsync();
        var otherDeck = await CreateDeckAsync();
        await CreateCardAsync(deckId);
        await CreateCardAsync(otherDeck);
        await CreateCardAsync(deckId, "have", "to have", "有");

        var cards = await GetCardsAsync(deckId, search);

        Assert.Equal(1, cards.GetArrayLength());
        Assert.Equal("gå", cards[0].GetProperty("infinitive").GetString());
    }

    [Theory]
    [InlineData("%")]
    [InlineData("_")]
    [InlineData("\\")]
    [InlineData("not present")]
    public async Task ListCards_LiteralSearch_DoesNotTreatTextAsWildcard(string search)
    {
        var deckId = await CreateDeckAsync();
        await CreateCardAsync(deckId);

        var cards = await GetCardsAsync(deckId, search);

        Assert.Equal(0, cards.GetArrayLength());
    }

    [Fact]
    public async Task ListCards_EmptyDeck_ReturnsEmptyArray()
    {
        var deckId = await CreateDeckAsync();

        var cards = await GetCardsAsync(deckId);

        Assert.Equal(0, cards.GetArrayLength());
    }

    [Fact]
    public async Task ListCards_UnknownDeck_ReturnsNotFound()
    {
        using var response = await client.GetAsync("/api/decks/999/cards");

        await AssertProblemAsync(response, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ListCards_LearningContent_ReturnsFieldsInListAndDueResponses()
    {
        var deckId = await CreateDeckAsync();
        var id = await CreateCardAsync(deckId);

        var cards = await GetCardsAsync(deckId);

        var card = Assert.Single(cards.EnumerateArray());
        Assert.Equal(id, card.GetProperty("id").GetInt32());
        Assert.Equal(deckId, card.GetProperty("deckId").GetInt32());
        Assert.Equal("gå", card.GetProperty("infinitive").GetString());
        Assert.Equal("går", card.GetProperty("present").GetString());
        Assert.Equal("gik", card.GetProperty("past").GetString());
        Assert.Equal("gået", card.GetProperty("pastParticiple").GetString());
        Assert.Equal("to walk", card.GetProperty("meaningEn").GetString());
        Assert.Equal("走", card.GetProperty("meaningZh").GetString());
        Assert.Equal(3, card.GetProperty("frequencyRank").GetInt32());
        Assert.Equal(2.5, card.GetProperty("easeFactor").GetDouble(), precision: 2);
        Assert.Equal(0, card.GetProperty("intervalDays").GetInt32());
        Assert.Equal(0, card.GetProperty("repetitions").GetInt32());
        Assert.Equal(time.GetUtcNow(), card.GetProperty("dueAt").GetDateTimeOffset());
        Assert.Equal(time.GetUtcNow(), card.GetProperty("createdAt").GetDateTimeOffset());
        Assert.False(card.TryGetProperty("deck", out _));
        Assert.False(card.TryGetProperty("reviewLogs", out _));
        AssertLearningFields(card);
        using var due = await client.GetAsync($"/api/decks/{deckId}/due");
        Assert.Equal(HttpStatusCode.OK, due.StatusCode);
        AssertLearningFields((await due.Content.ReadFromJsonAsync<JsonElement>())[0]);
    }

    private static void AssertLearningFields(JsonElement card)
    {
        Assert.Equal("Jeg går hjem nu.", card.GetProperty("example").GetString());
        Assert.Equal("我现在回家。", card.GetProperty("exampleZh").GetString());
        Assert.Equal("gå hjem：回家。", card.GetProperty("usage").GetString());
        Assert.Equal("[ˈɡ̊ɔˀ]", card.GetProperty("pronunciation").GetString());
        Assert.Equal("gå", card.GetProperty("pronunciationText").GetString());
        Assert.Equal("da-DK", card.GetProperty("pronunciationLanguage").GetString());
        Assert.Equal("https://static.ordnet.dk/example.mp3", card.GetProperty("audioUrl").GetString());
    }

    // 测试数据只写入临时库，不需要为应用保留新增和编辑接口。
    private async Task<int> CreateDeckAsync()
    {
        await using var db = postgres.CreateContext();
        var deck = new Deck { Name = "Verbs", CreatedAt = time.GetUtcNow() };
        db.Decks.Add(deck);
        await db.SaveChangesAsync();
        return deck.Id;
    }

    private async Task<int> CreateCardAsync(int deckId, string infinitive = "gå", string en = "to walk", string zh = "走")
    {
        await using var db = postgres.CreateContext();
        var card = Card.CreateNew(deckId, infinitive, "går", "gik", "gået", en, zh, 3, time.GetUtcNow(),
            example: "Jeg går hjem nu.", exampleZh: "我现在回家。", usage: "gå hjem：回家。",
            pronunciation: "[ˈɡ̊ɔˀ]", pronunciationText: "gå", audioUrl: "https://static.ordnet.dk/example.mp3");
        db.Cards.Add(card);
        await db.SaveChangesAsync();
        return card.Id;
    }

    private async Task<JsonElement> GetCardsAsync(int deckId, string? search = null)
    {
        var path = $"/api/decks/{deckId}/cards";
        if (search is not null) path += $"?search={Uri.EscapeDataString(search)}";
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal((int)status, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetInt32());
    }
}
