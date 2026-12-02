using Azure.Core;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Ordkort.Api.Data;

namespace Ordkort.Tests.Data;

public sealed class DatabaseConnectionTests
{
    private const string CloudConnection = "Host=example.postgres.database.azure.com;Database=ordkort;Username=ordkort_app;SSL Mode=VerifyFull";

    [Fact]
    public void Create_LocalPassword_PreservesConnection()
    {
        using var source = DatabaseConnection.Create(Config("Host=localhost;Database=ordkort;Username=local;Password=local-only"));
        Assert.Equal("localhost", new NpgsqlConnectionStringBuilder(source.ConnectionString).Host);
    }

    [Theory]
    [InlineData("Password=unexpected")]
    [InlineData("Passfile=/tmp/credentials")]
    [InlineData("SSL Mode=Require")]
    [InlineData("Username=")]
    [InlineData("Host=")]
    [InlineData("Database=")]
    public void Create_InvalidManagedIdentityConnection_RejectsConfiguration(string extra)
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            DatabaseConnection.Create(Config(CloudConnection + ";" + extra, "ManagedIdentity")));
        Assert.DoesNotContain("unexpected", error.Message);
    }

    [Fact]
    public void Create_UnknownAuthentication_RejectsConfiguration() =>
        Assert.Throws<InvalidOperationException>(() => DatabaseConnection.Create(Config(CloudConnection, "Unknown")));

    [Fact]
    public void Create_ManagedIdentity_DoesNotRequestTokenUntilConnectionOpens()
    {
        var credential = new RecordingCredential();
        using var source = DatabaseConnection.Create(Config(CloudConnection, "ManagedIdentity"), credential);
        Assert.Equal(0, credential.Requests);
        Assert.DoesNotContain("Password=", source.ConnectionString, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetPasswordAsync_NewConnection_RequestsCurrentTokenWithPostgresScope()
    {
        var credential = new RecordingCredential();
        Assert.Equal("token-1", await DatabaseConnection.GetPasswordAsync(credential, CancellationToken.None));
        Assert.Equal("token-2", await DatabaseConnection.GetPasswordAsync(credential, CancellationToken.None));
        Assert.Equal(new[] { "https://ossrdbms-aad.database.windows.net/.default" }, credential.Scopes);
    }

    [Fact]
    public async Task GetPasswordAsync_Cancelled_PropagatesCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await DatabaseConnection.GetPasswordAsync(new RecordingCredential(), cancellation.Token));
    }

    private static IConfiguration Config(string connection, string? authentication = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = connection,
            ["Database:Authentication"] = authentication
        }).Build();

    // 假凭据只验证令牌调用，不联系 Azure，也不使用真实凭据。
    private sealed class RecordingCredential : TokenCredential
    {
        public int Requests { get; private set; }
        public string[] Scopes { get; private set; } = [];
        public override AccessToken GetToken(TokenRequestContext context, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext context, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Scopes = context.Scopes;
            return ValueTask.FromResult(new AccessToken($"token-{++Requests}", DateTimeOffset.MaxValue));
        }
    }
}
