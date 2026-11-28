using Microsoft.EntityFrameworkCore;
using Ordkort.Api.Data;
using Testcontainers.PostgreSql;

namespace Ordkort.Tests.Infrastructure;

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer container = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("ordkort_tests")
        .Build();

    public string ConnectionString => container.GetConnectionString();

    public AppDbContext CreateContext() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(container.GetConnectionString())
            .Options);

    public Task InitializeAsync() => container.StartAsync();

    public async Task ResetAsync()
    {
        await using var db = CreateContext();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await container.DisposeAsync();
}
