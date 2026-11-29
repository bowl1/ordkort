using Microsoft.EntityFrameworkCore;
using Ordkort.Api.Data;
using Testcontainers.PostgreSql;

namespace Ordkort.Tests.Infrastructure;

// xUnit 共享的测试资源：每个使用此 fixture 的测试类拥有独立 PostgreSQL 容器。
public sealed class PostgresFixture : IAsyncLifetime
{
    // Testcontainers 通过 Docker 管理容器与映射端口，不使用开发环境数据库。
    private readonly PostgreSqlContainer container = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("ordkort_tests")
        .Build();

    public string ConnectionString => container.GetConnectionString();

    // 每次创建独立上下文，避免不同操作共享旧的实体跟踪状态。
    public AppDbContext CreateContext() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(container.GetConnectionString())
            .Options);

    // xUnit 在测试类开始前启动容器，结束后调用 DisposeAsync 释放资源。
    public Task InitializeAsync() => container.StartAsync();

    public async Task ResetAsync()
    {
        await using var db = CreateContext();
        // 每个测试重建数据库并应用正式迁移，让测试互不依赖先后顺序。
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await container.DisposeAsync();
}
