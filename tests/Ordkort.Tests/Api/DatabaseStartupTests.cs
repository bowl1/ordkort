using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Api;

public sealed class DatabaseStartupTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Startup_EmptyDatabase_AppliesMigrationAndImportsVocabularyOnce()
    {
        await using (var db = postgres.CreateContext()) await db.Database.EnsureDeletedAsync();

        // 此测试显式开启启动导入，其他接口测试仍由各自 fixture 控制数据库内容。
        for (var startup = 0; startup < 2; startup++)
        {
            await using var factory = new ApiFactory().WithWebHostBuilder(builder =>
                builder.ConfigureAppConfiguration((_, configuration) =>
                    configuration.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:Default"] = postgres.ConnectionString,
                        ["SeedData:Enabled"] = "true"
                    })));
            using var client = factory.CreateClient();
            using var response = await client.GetAsync("/api/decks");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var decks = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(6, decks.GetArrayLength());
            Assert.Equal(515, decks.EnumerateArray().Sum(d => d.GetProperty("dueCount").GetInt32()));
        }

        await using var verification = postgres.CreateContext();
        Assert.Equal(new[] { "20261128015731_InitialCreate", "20261129182134_AddLearningContent" }, await verification.Database.GetAppliedMigrationsAsync());
        Assert.Equal(515, await verification.Cards.CountAsync());
    }
}
