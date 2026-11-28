using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Ordkort.Api.Models;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Api;

public sealed class DeckEndpointTests(PostgresFixture postgres)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero));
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
                    ["ConnectionStrings:Default"] = postgres.ConnectionString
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
    public async Task CreateDeck_ValidRequest_ReturnsCreatedWithLocation()
    {
        using var response = await client.PostAsJsonAsync("/api/decks", new { name = " Verbs ", description = "Common verbs" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var deck = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal($"/api/decks/{deck.GetProperty("id").GetInt32()}", response.Headers.Location?.ToString());
        Assert.Equal("Verbs", deck.GetProperty("name").GetString());
        Assert.Equal("Common verbs", deck.GetProperty("description").GetString());
        Assert.Equal(time.GetUtcNow(), deck.GetProperty("createdAt").GetDateTimeOffset());
        Assert.Equal(0, deck.GetProperty("dueCount").GetInt32());
        Assert.False(deck.TryGetProperty("cards", out _));
        using var get = await client.GetAsync(response.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
    }

    [Fact]
    public async Task GetDeck_ExistingDeck_ReturnsDetails()
    {
        var id = await CreateDeckAsync();

        using var response = await client.GetAsync($"/api/decks/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var deck = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(id, deck.GetProperty("id").GetInt32());
        Assert.Equal("Verbs", deck.GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, deck.GetProperty("description").ValueKind);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task Deck_UnknownId_ReturnsNotFoundProblem(string method)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), "/api/decks/999");
        if (method == "PUT") request.Content = JsonContent.Create(new { name = "Updated" });

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("POST", "")]
    [InlineData("POST", "   ")]
    [InlineData("POST", null)]
    [InlineData("PUT", "")]
    [InlineData("PUT", "   ")]
    [InlineData("PUT", null)]
    public async Task SaveDeck_EmptyName_ReturnsBadRequestProblem(string method, string? name)
    {
        var id = await CreateDeckAsync();
        var path = method == "POST" ? "/api/decks" : $"/api/decks/{id}";
        using var request = new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = JsonContent.Create(new { name })
        };

        using var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        using var get = await client.GetAsync($"/api/decks/{id}");
        var unchanged = await get.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Verbs", unchanged.GetProperty("name").GetString());
    }

    [Fact]
    public async Task CreateDeck_MalformedJson_ReturnsBadRequestProblem()
    {
        using var content = new StringContent("{", Encoding.UTF8, "application/json");

        using var response = await client.PostAsync("/api/decks", content);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UpdateDeck_ValidRequest_PersistsChanges()
    {
        var id = await CreateDeckAsync();
        time.Advance(TimeSpan.FromDays(1));

        using var response = await client.PutAsJsonAsync($"/api/decks/{id}", new { name = " Updated ", description = "New description" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var get = await client.GetAsync($"/api/decks/{id}");
        var saved = await get.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Updated", saved.GetProperty("name").GetString());
        Assert.Equal("New description", saved.GetProperty("description").GetString());
        Assert.Equal(time.GetUtcNow().AddDays(-1), saved.GetProperty("createdAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task DeleteDeck_ExistingDeck_ReturnsNoContentThenNotFound()
    {
        var id = await CreateDeckAsync();

        using var response = await client.DeleteAsync($"/api/decks/{id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var get = await client.GetAsync($"/api/decks/{id}");
        await AssertProblemAsync(get, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetDecks_NoDecks_ReturnsEmptyArray()
    {
        using var response = await client.GetAsync("/api/decks");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var decks = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, decks.GetArrayLength());
    }

    [Fact]
    public async Task GetDecks_WithCards_CountsOnlyDueCardsPerDeck()
    {
        var first = await CreateDeckAsync();
        var second = await CreateDeckAsync();
        await using (var db = postgres.CreateContext())
        {
            db.Cards.AddRange(
                Card.CreateNew(first, "gå", "går", "gik", "gået", "to walk", "走", 3, time.GetUtcNow()),
                Card.CreateNew(first, "have", "har", "havde", "haft", "to have", "有", 2, time.GetUtcNow().AddDays(1)),
                Card.CreateNew(second, "være", "er", "var", "været", "to be", "是", 1, time.GetUtcNow()));
            await db.SaveChangesAsync();
        }

        using var response = await client.GetAsync("/api/decks");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var decks = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, decks.GetArrayLength());
        Assert.Equal(first, decks[0].GetProperty("id").GetInt32());
        Assert.Equal(second, decks[1].GetProperty("id").GetInt32());
        Assert.Equal(1, decks[0].GetProperty("dueCount").GetInt32());
        Assert.Equal(1, decks[1].GetProperty("dueCount").GetInt32());
        time.Advance(TimeSpan.FromDays(1));
        using var get = await client.GetAsync($"/api/decks/{first}");
        var detail = await get.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, detail.GetProperty("dueCount").GetInt32());
    }

    private async Task<int> CreateDeckAsync()
    {
        using var response = await client.PostAsJsonAsync("/api/decks", new { name = "Verbs" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var deck = await response.Content.ReadFromJsonAsync<JsonElement>();
        return deck.GetProperty("id").GetInt32();
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((int)status, problem.GetProperty("status").GetInt32());
    }
}
