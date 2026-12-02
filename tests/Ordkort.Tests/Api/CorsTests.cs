using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Configuration;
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
    [InlineData("Production", "https://ordkort-test.azurestaticapps.net", false)]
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

    [Theory]
    [InlineData("https://ordkort-test.azurestaticapps.net", true)]
    [InlineData("https://other.azurestaticapps.net", false)]
    [InlineData("https://ordkort-test.azurestaticapps.net.evil.example", false)]
    [InlineData("http://ordkort-test.azurestaticapps.net", false)]
    [InlineData("https://ordkort-test.azurestaticapps.net:444", false)]
    [InlineData("http://localhost:5173", false)]
    public async Task GetHealth_ConfiguredProductionOrigin_OnlyAllowsExactFrontend(string origin, bool allowed)
    {
        await using var factory = ProductionFactory("https://ordkort-test.azurestaticapps.net");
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
    [InlineData("POST", "content-type", true)]
    [InlineData("GET", "content-type", true)]
    [InlineData("DELETE", "content-type", false)]
    [InlineData("POST", "authorization", false)]
    public async Task Preflight_ProductionFrontend_OnlyAllowsReadAndReview(string method, string header, bool allowed)
    {
        await using var factory = ProductionFactory("https://ordkort-test.azurestaticapps.net");
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/cards/1/review");
        request.Headers.Add("Origin", "https://ordkort-test.azurestaticapps.net");
        request.Headers.Add("Access-Control-Request-Method", method);
        request.Headers.Add("Access-Control-Request-Headers", header);
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var methods = response.Headers.TryGetValues("Access-Control-Allow-Methods", out var values) ? string.Join(",", values) : "";
        var headers = response.Headers.TryGetValues("Access-Control-Allow-Headers", out values) ? string.Join(",", values) : "";
        Assert.Equal(allowed, methods.Contains(method, StringComparison.OrdinalIgnoreCase) && headers.Contains(header, StringComparison.OrdinalIgnoreCase));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("http://ordkort-test.azurestaticapps.net")]
    [InlineData("https://ordkort-test.azurestaticapps.net/path")]
    public void Start_InvalidProductionOrigin_RejectsConfiguration(string origin)
    {
        var corsOptionsCreated = false;
        using var factory = ProductionFactory(origin).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IOptionsFactory<CorsOptions>>(provider =>
            {
                // 非法配置应在框架创建 CORS 选项、启动 HTTP 管线之前被拒绝。
                corsOptionsCreated = true;
                return ActivatorUtilities.CreateInstance<OptionsFactory<CorsOptions>>(provider);
            })));
        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Equal("Cors:FrontendOrigin must be an exact HTTPS origin without a trailing slash.", error.Message);
        Assert.False(corsOptionsCreated);
    }

    // 在生产测试中显式提供前端域名，不读取本机配置，也不访问真实数据库。
    private static Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> ProductionFactory(string origin) =>
        new ApiFactory().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Cors:FrontendOrigin"] = origin }));
        });

}
