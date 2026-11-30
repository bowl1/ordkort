using System.Net;
using Microsoft.AspNetCore.Hosting;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Api;

// 浏览器通过 CORS 响应头判断能否跨域读取 API；用 /health 避免依赖数据库。
public sealed class CorsTests
{
    [Theory]
    [InlineData("Development", "http://localhost:5173", true)]
    [InlineData("Development", "http://127.0.0.1:5173", true)]
    [InlineData("Development", "http://127.0.0.1:5174", false)]
    [InlineData("Development", "https://127.0.0.1:5173", false)]
    [InlineData("Development", "http://localhost:5174", false)]
    [InlineData("Development", "https://localhost:5173", false)]
    [InlineData("Development", "https://example.com", false)]
    [InlineData("Production", "http://localhost:5173", false)]
    [InlineData("Production", "http://127.0.0.1:5173", false)]
    public async Task GetHealth_OriginAndEnvironment_OnlyAllowsViteInDevelopment(
        string environment, string origin, bool allowed)
    {
        await using var factory = new ApiFactory().WithWebHostBuilder(builder => builder.UseEnvironment(environment));
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("Origin", origin);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(allowed, response.Headers.Contains("Access-Control-Allow-Origin"));
        if (allowed) Assert.Equal(origin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    [Theory]
    [InlineData("http://localhost:5173", "GET", "/api/decks")]
    [InlineData("http://localhost:5173", "POST", "/api/cards/1/review")]
    [InlineData("http://127.0.0.1:5173", "GET", "/api/decks")]
    [InlineData("http://127.0.0.1:5173", "POST", "/api/cards/1/review")]
    public async Task Preflight_AllowedDevelopmentOrigin_AllowsReadAndReview(string origin, string method, string path)
    {
        await using var factory = new ApiFactory().WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
        using var client = factory.CreateClient();
        // JSON POST 会先发送 OPTIONS 预检；测试验证实际业务请求之前的授权响应。
        using var request = new HttpRequestMessage(HttpMethod.Options, path);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", method);
        request.Headers.Add("Access-Control-Request-Headers", "content-type");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(origin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Contains(method, string.Join(",", response.Headers.GetValues("Access-Control-Allow-Methods")));
        Assert.Contains("content-type", string.Join(",", response.Headers.GetValues("Access-Control-Allow-Headers")), StringComparison.OrdinalIgnoreCase);
    }
}
