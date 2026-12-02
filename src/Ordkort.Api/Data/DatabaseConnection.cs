using Azure.Core;
using Azure.Identity;
using Npgsql;

namespace Ordkort.Api.Data;

// 一个连接池共享一个凭据实例，令牌缓存与刷新交给 Azure SDK。
public static class DatabaseConnection
{
    public static NpgsqlDataSource Create(IConfiguration configuration, TokenCredential? credential = null)
    {
        var connection = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is required.");
        var authentication = configuration["Database:Authentication"] ?? "Password";
        var builder = new NpgsqlDataSourceBuilder(connection);
        if (authentication == "Password") return builder.Build();
        if (authentication != "ManagedIdentity")
            throw new InvalidOperationException("Database:Authentication must be Password or ManagedIdentity.");

        var settings = builder.ConnectionStringBuilder;
        if (!string.IsNullOrEmpty(settings.Password) || !string.IsNullOrEmpty(settings.Passfile) ||
            string.IsNullOrWhiteSpace(settings.Host) || string.IsNullOrWhiteSpace(settings.Database) ||
            string.IsNullOrWhiteSpace(settings.Username) ||
            settings.SslMode != SslMode.VerifyFull)
            throw new InvalidOperationException("ManagedIdentity requires a password-free connection with Host, Database, Username and SSL Mode=VerifyFull.");

        // 生产只使用网站自身身份，不回退到开发者账号或环境中的客户端密码。
        credential ??= new ManagedIdentityCredential(ManagedIdentityId.SystemAssigned);
        builder.UsePasswordProvider(
            _ => throw new NotSupportedException("Managed identity connections must be opened asynchronously."),
            (_, cancellationToken) => GetPasswordAsync(credential, cancellationToken));
        return builder.Build();
    }

    public static async ValueTask<string> GetPasswordAsync(TokenCredential credential, CancellationToken cancellationToken)
    {
        // 新建物理连接时向 SDK 请求有效令牌；不把一次获取的令牌永久写进连接字符串。
        var token = await credential.GetTokenAsync(new TokenRequestContext(
            ["https://ossrdbms-aad.database.windows.net/.default"]), cancellationToken);
        return token.Token;
    }
}
