using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Ordkort.Api.Scheduling;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Api;

// 验证词卡接口的内容保存、搜索、冲突响应，以及编辑不会改变复习进度。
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

    [Fact]
    public async Task CreateCard_ValidRequest_ReturnsCreatedWithInitialSchedule()
    {
        var deckId = await CreateDeckAsync();

        using var response = await client.PostAsJsonAsync($"/api/decks/{deckId}/cards", ValidRequest());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var card = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(card.GetProperty("id").GetInt32() > 0);
        Assert.Equal(deckId, card.GetProperty("deckId").GetInt32());
        Assert.Equal("gå", card.GetProperty("infinitive").GetString());
        Assert.Equal("går", card.GetProperty("present").GetString());
        Assert.Equal("gik", card.GetProperty("past").GetString());
        Assert.Equal("gået", card.GetProperty("pastParticiple").GetString());
        Assert.Equal("to walk", card.GetProperty("meaningEn").GetString());
        Assert.Equal("走", card.GetProperty("meaningZh").GetString());
        Assert.Equal(3, card.GetProperty("frequencyRank").GetInt32());
        Assert.Equal(JsonValueKind.Null, card.GetProperty("example").ValueKind);
        Assert.Equal(2.5, card.GetProperty("easeFactor").GetDouble(), precision: 2);
        Assert.Equal(0, card.GetProperty("intervalDays").GetInt32());
        Assert.Equal(0, card.GetProperty("repetitions").GetInt32());
        Assert.Equal(time.GetUtcNow(), card.GetProperty("dueAt").GetDateTimeOffset());
        Assert.Equal(time.GetUtcNow(), card.GetProperty("createdAt").GetDateTimeOffset());
        Assert.False(card.TryGetProperty("deck", out _));
        Assert.False(card.TryGetProperty("reviewLogs", out _));
    }

    [Fact]
    public async Task CreateCard_DuplicateInSameDeck_ReturnsConflict()
    {
        var deckId = await CreateDeckAsync();
        await CreateCardAsync(deckId);

        using var response = await client.PostAsJsonAsync($"/api/decks/{deckId}/cards", ValidRequest(" gå "));

        await AssertProblemAsync(response, HttpStatusCode.Conflict);
        var cards = await GetCardsAsync(deckId);
        Assert.Equal(1, cards.GetArrayLength());
    }

    [Fact]
    public async Task CreateCard_SameInfinitiveInAnotherDeck_ReturnsCreated()
    {
        var first = await CreateDeckAsync();
        var second = await CreateDeckAsync();
        await CreateCardAsync(first);

        using var response = await client.PostAsJsonAsync($"/api/decks/{second}/cards", ValidRequest());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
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

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    public async Task Cards_UnknownDeck_ReturnsNotFound(string method)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), "/api/decks/999/cards");
        if (method == "POST") request.Content = JsonContent.Create(ValidRequest());

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task Card_UnknownId_ReturnsNotFound(string method)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), "/api/cards/999");
        if (method == "PUT") request.Content = JsonContent.Create(ValidRequest());

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("POST", "infinitive")]
    [InlineData("POST", "present")]
    [InlineData("POST", "past")]
    [InlineData("POST", "pastParticiple")]
    [InlineData("POST", "meaningEn")]
    [InlineData("POST", "meaningZh")]
    [InlineData("POST", "frequencyRank")]
    [InlineData("PUT", "infinitive")]
    [InlineData("PUT", "frequencyRank")]
    public async Task SaveCard_InvalidField_ReturnsBadRequest(string method, string field)
    {
        var deckId = await CreateDeckAsync();
        var id = await CreateCardAsync(deckId);
        var body = ValidRequest();
        body[field] = field == "frequencyRank" ? 0 : "   ";
        var path = method == "POST" ? $"/api/decks/{deckId}/cards" : $"/api/cards/{id}";
        using var request = new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(body) };

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UpdateCard_VocabularyChanges_PreservesReviewProgress()
    {
        var deckId = await CreateDeckAsync();
        var id = await CreateCardAsync(deckId);
        var due = time.GetUtcNow().AddDays(15);
        await using (var db = postgres.CreateContext())
        {
            var card = await db.Cards.SingleAsync(c => c.Id == id);
            card.ApplySchedule(new ScheduleResult(3, 15, 2.36, due));
            await db.SaveChangesAsync();
        }
        time.Advance(TimeSpan.FromDays(1));
        var body = ValidRequest("have", "to have", "有");
        body["present"] = "har";
        body["past"] = "havde";
        body["pastParticiple"] = "haft";
        body["example"] = "Jeg har tid.";
        body["frequencyRank"] = 2;
        // 即使客户端额外传入排程字段，也不能通过词汇编辑重置进度。
        body["easeFactor"] = 99;
        body["intervalDays"] = 99;
        body["repetitions"] = 99;
        body["dueAt"] = time.GetUtcNow().ToString("O");

        using var response = await client.PutAsJsonAsync($"/api/cards/{id}", body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cards = await GetCardsAsync(deckId);
        var saved = cards[0];
        Assert.Equal("have", saved.GetProperty("infinitive").GetString());
        Assert.Equal("har", saved.GetProperty("present").GetString());
        Assert.Equal("havde", saved.GetProperty("past").GetString());
        Assert.Equal("haft", saved.GetProperty("pastParticiple").GetString());
        Assert.Equal("to have", saved.GetProperty("meaningEn").GetString());
        Assert.Equal("有", saved.GetProperty("meaningZh").GetString());
        Assert.Equal("Jeg har tid.", saved.GetProperty("example").GetString());
        Assert.Equal(2, saved.GetProperty("frequencyRank").GetInt32());
        Assert.Equal(2.36, saved.GetProperty("easeFactor").GetDouble(), precision: 2);
        Assert.Equal(15, saved.GetProperty("intervalDays").GetInt32());
        Assert.Equal(3, saved.GetProperty("repetitions").GetInt32());
        Assert.Equal(due, saved.GetProperty("dueAt").GetDateTimeOffset());
        Assert.Equal(time.GetUtcNow().AddDays(-1), saved.GetProperty("createdAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task UpdateCard_DuplicateInfinitive_ReturnsConflictAndKeepsOriginal()
    {
        var deckId = await CreateDeckAsync();
        await CreateCardAsync(deckId);
        var id = await CreateCardAsync(deckId, "have", "to have", "有");

        using var response = await client.PutAsJsonAsync($"/api/cards/{id}", ValidRequest());

        await AssertProblemAsync(response, HttpStatusCode.Conflict);
        var cards = await GetCardsAsync(deckId);
        Assert.Equal("have", cards[1].GetProperty("infinitive").GetString());
    }

    [Fact]
    public async Task DeleteCard_ExistingCard_ReturnsNoContentThenNotFound()
    {
        var deckId = await CreateDeckAsync();
        var id = await CreateCardAsync(deckId);

        using var response = await client.DeleteAsync($"/api/cards/{id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0, (await GetCardsAsync(deckId)).GetArrayLength());
        using var repeated = await client.DeleteAsync($"/api/cards/{id}");
        await AssertProblemAsync(repeated, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Card_LearningContent_RoundTripsThroughCreateListDueAndUpdate()
    {
        var deckId = await CreateDeckAsync();
        var body = ValidRequest();
        body["example"] = "Jeg går hjem nu.";
        body["exampleZh"] = "我现在回家。";
        body["usage"] = "gå hjem：回家。";
        body["pronunciation"] = "[ˈɡ̊ɔˀ]";
        body["pronunciationText"] = "gå";
        body["audioUrl"] = "https://static.ordnet.dk/example.mp3";
        using var created = await client.PostAsJsonAsync($"/api/decks/{deckId}/cards", body);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var card = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = card.GetProperty("id").GetInt32();
        AssertLearningFields(card);
        AssertLearningFields((await GetCardsAsync(deckId))[0]);
        using var due = await client.GetAsync($"/api/decks/{deckId}/due");
        Assert.Equal(HttpStatusCode.OK, due.StatusCode);
        AssertLearningFields((await due.Content.ReadFromJsonAsync<JsonElement>())[0]);

        body["exampleZh"] = "我这就回家。";
        using var updated = await client.PutAsJsonAsync($"/api/cards/{id}", body);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var saved = (await GetCardsAsync(deckId))[0];
        Assert.Equal("我这就回家。", saved.GetProperty("exampleZh").GetString());
        Assert.Equal(0, saved.GetProperty("repetitions").GetInt32());
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("http://example.com/audio.mp3")]
    [InlineData("not-a-url")]
    public async Task CreateCard_InvalidAudioUrl_ReturnsBadRequest(string audioUrl)
    {
        var deckId = await CreateDeckAsync();
        var body = ValidRequest();
        body["audioUrl"] = audioUrl;

        using var response = await client.PostAsJsonAsync($"/api/decks/{deckId}/cards", body);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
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

    private async Task<int> CreateDeckAsync()
    {
        using var response = await client.PostAsJsonAsync("/api/decks", new { name = "Verbs" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private async Task<int> CreateCardAsync(int deckId, string infinitive = "gå", string en = "to walk", string zh = "走")
    {
        using var response = await client.PostAsJsonAsync($"/api/decks/{deckId}/cards", ValidRequest(infinitive, en, zh));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private async Task<JsonElement> GetCardsAsync(int deckId, string? search = null)
    {
        var path = $"/api/decks/{deckId}/cards";
        if (search is not null) path += $"?search={Uri.EscapeDataString(search)}";
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    // 先提供一份合法请求，再由各测试修改特定字段，隔离要验证的失败原因。
    private static Dictionary<string, object?> ValidRequest(string infinitive = "gå", string en = "to walk", string zh = "走") => new()
    {
        ["infinitive"] = infinitive, ["present"] = "går", ["past"] = "gik", ["pastParticiple"] = "gået",
        ["meaningEn"] = en, ["meaningZh"] = zh, ["frequencyRank"] = 3
    };

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal((int)status, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetInt32());
    }
}
