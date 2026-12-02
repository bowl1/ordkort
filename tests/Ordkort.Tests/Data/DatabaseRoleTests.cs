using Microsoft.EntityFrameworkCore;
using Npgsql;
using Ordkort.Api.Data;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Data;

// 本地验证迁移所需 SQL 权限；Azure 身份映射需在云端另行验证。
public sealed class DatabaseRoleTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task GrantApplicationAccess_ExistingDatabase_PreservesDataAndAllowsMigrations()
    {
        await postgres.ResetAsync();
        await using var admin = new NpgsqlConnection(postgres.ConnectionString);
        await admin.OpenAsync();
        await using (var setup = new NpgsqlCommand("CREATE ROLE ordkort_app LOGIN PASSWORD 'ContainerTestOnly123!'; CREATE TABLE public.unrelated (id int); INSERT INTO public.\"Decks\" (\"Name\", \"CreatedAt\") VALUES ('Existing data', '2026-01-01T00:00:00Z');", admin))
            await setup.ExecuteNonQueryAsync();
        await using (var setup = new NpgsqlCommand("CREATE ROLE legacy_owner LOGIN PASSWORD 'LegacyContainerOnly123!'; GRANT ordkort_app TO legacy_owner; ALTER DATABASE ordkort_tests OWNER TO legacy_owner;", admin))
            await setup.ExecuteNonQueryAsync();
        foreach (var table in new[] { "Decks", "Cards", "ReviewLogs", "__EFMigrationsHistory" })
        {
            await using var transfer = new NpgsqlCommand($"ALTER TABLE public.\"{table}\" OWNER TO legacy_owner", admin);
            await transfer.ExecuteNonQueryAsync();
        }
        var legacyConnection = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
        {
            Username = "legacy_owner", Password = "LegacyContainerOnly123!"
        }.ConnectionString;
        await using var legacy = new NpgsqlConnection(legacyConnection);
        await legacy.OpenAsync();
        var sql = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", "grant-app-access.sql"));
        // 同一授权重复执行不应失败，也不应改动应用以外的表。
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await using var command = new NpgsqlCommand(sql, legacy);
            await command.ExecuteNonQueryAsync();
        }
        // 转移所有权后，准备阶段仍使用的旧账号应保持访问能力。
        await using (var read = new NpgsqlCommand("SELECT count(*) FROM public.\"Decks\"", legacy))
            Assert.Equal(1L, await read.ExecuteScalarAsync());
        var connection = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
        {
            Username = "ordkort_app", Password = "ContainerTestOnly123!"
        }.ConnectionString;
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options);
        await db.Database.MigrateAsync();
        Assert.Equal(2, (await db.Database.GetAppliedMigrationsAsync()).Count());
        // 真实执行 DDL 和序列写入，验证后续 EF 迁移与业务写入所需权限。
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE public.\"Cards\" ADD COLUMN \"PermissionProbe\" integer; ALTER TABLE public.\"Cards\" DROP COLUMN \"PermissionProbe\";");
        await db.Database.ExecuteSqlRawAsync("INSERT INTO public.\"Decks\" (\"Name\", \"CreatedAt\") VALUES ('Permission test', '2026-01-01T00:00:00Z');");
        Assert.Equal(2, await db.Decks.CountAsync());
        Assert.True(await db.Decks.AnyAsync(deck => deck.Name == "Existing data"));
        await using var owner = new NpgsqlCommand("SELECT pg_get_userbyid(relowner) FROM pg_class WHERE oid = 'public.unrelated'::regclass", admin);
        Assert.NotEqual("ordkort_app", await owner.ExecuteScalarAsync());
    }
}
