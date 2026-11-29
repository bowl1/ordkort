using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Ordkort.Api.Models;
using Ordkort.Api.Scheduling;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Api;

// 固定词表只能查询和复习：旧的新增、编辑、删除请求不能再改变数据库。
public sealed class FixedVocabularyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => postgres.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData("POST", "/api/decks", HttpStatusCode.MethodNotAllowed)]
    [InlineData("PUT", "/api/decks/{deckId}", HttpStatusCode.MethodNotAllowed)]
    [InlineData("DELETE", "/api/decks/{deckId}", HttpStatusCode.MethodNotAllowed)]
    [InlineData("POST", "/api/decks/{deckId}/cards", HttpStatusCode.MethodNotAllowed)]
    [InlineData("PUT", "/api/cards/{cardId}", HttpStatusCode.NotFound)]
    [InlineData("DELETE", "/api/cards/{cardId}", HttpStatusCode.NotFound)]
    public async Task CustomOperation_ExistingVocabulary_RejectsRequestAndPreservesData(
        string method, string path, HttpStatusCode expected)
    {
        var now = new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);
        await using var db = postgres.CreateContext();
        var deck = new Deck { Name = "Fixed deck", CreatedAt = now };
        db.Decks.Add(deck);
        await db.SaveChangesAsync();
        var card = Card.CreateNew(deck.Id, "gå", "går", "gik", "gået", "to walk", "走", 171, now,
            example: "Jeg går hjem.", exampleZh: "我回家。", usage: "gå hjem：回家。",
            pronunciation: "[ˈɡ̊ɔˀ]", pronunciationText: "gå");
        card.ApplySchedule(new ScheduleResult(2, 6, 2.36, now.AddDays(6)));
        db.Cards.Add(card);
        await db.SaveChangesAsync();
        db.ReviewLogs.Add(new ReviewLog
        {
            CardId = card.Id, CreatedAt = now, ReviewedAt = now, Quality = 4,
            IntervalAfter = 6, EaseAfter = 2.36
        });
        await db.SaveChangesAsync();
        // 保存全部标量字段的快照，确保拒绝请求不会偷偷修改词汇或复习进度。
        var before = db.Entry(card).CurrentValues.Clone();
        await using var factory = new ApiFactory().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:Default"] = postgres.ConnectionString })));
        using var client = factory.CreateClient();
        path = path.Replace("{deckId}", deck.Id.ToString()).Replace("{cardId}", card.Id.ToString());
        using var request = new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = JsonContent.Create(new
            {
                name = "Changed", infinitive = "have", present = "har", past = "havde",
                pastParticiple = "haft", meaningEn = "to have", meaningZh = "有", frequencyRank = 2,
                example = "Changed", exampleZh = "修改", usage = "Changed", pronunciation = "Changed",
                pronunciationText = "have", audioUrl = "https://example.com/audio.mp3"
            })
        };

        using var response = await client.SendAsync(request);

        Assert.Equal(expected, response.StatusCode);
        db.ChangeTracker.Clear();
        var saved = await db.Cards.SingleAsync();
        var after = db.Entry(saved).CurrentValues;
        foreach (var property in before.Properties)
            Assert.Equal(before[property], after[property]);
        Assert.Equal("Fixed deck", (await db.Decks.SingleAsync()).Name);
        var log = await db.ReviewLogs.SingleAsync();
        Assert.Equal(card.Id, log.CardId);
        Assert.Equal(4, log.Quality);
        Assert.Equal(now, log.ReviewedAt);
        Assert.Equal(6, log.IntervalAfter);
        Assert.Equal(2.36, log.EaseAfter, precision: 2);
    }

    [Fact]
    public async Task OpenApi_FixedVocabulary_ExposesOnlyReadRoutesAndReviewSubmission()
    {
        await using var factory = new ApiFactory().WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var document = await response.Content.ReadFromJsonAsync<JsonElement>();
        var paths = document.GetProperty("paths");
        foreach (var path in paths.EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                // 唯一允许写入的业务入口是提交复习评分。
                if (operation.Name is "post" or "put" or "patch" or "delete")
                {
                    Assert.Equal("post", operation.Name);
                    Assert.Equal("/api/cards/{id}/review", path.Name);
                }
            }
        }
        Assert.True(paths.GetProperty("/api/cards/{id}/review").TryGetProperty("post", out _));
        var schemas = document.GetProperty("components").GetProperty("schemas");
        Assert.DoesNotContain(schemas.EnumerateObject(), schema => schema.Name is "SaveCardRequest" or "SaveDeckRequest");
    }
}
