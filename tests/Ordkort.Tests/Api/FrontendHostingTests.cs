using System.Net;
using Microsoft.AspNetCore.Hosting;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Api;

// 使用临时静态文件验证后端不再提供页面或静态文件的真实 HTTP 管线，不依赖开发者是否已构建 React。
public sealed class FrontendHostingTests : IDisposable
{
    private readonly string webRoot = Path.Combine(Path.GetTempPath(), $"ordkort-web-{Guid.NewGuid():N}");
    private readonly ApiFactory factory = new();

    public FrontendHostingTests()
    {
        Directory.CreateDirectory(Path.Combine(webRoot, "assets"));
        File.WriteAllText(Path.Combine(webRoot, "index.html"), "<!doctype html><title>Ordkort test</title>");
        File.WriteAllText(Path.Combine(webRoot, "assets", "app.js"), "console.log('ordkort');");
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/study")]
    public async Task GetPage_Production_ReturnsNotFound(string path)
    {
        using var app = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production").UseWebRoot(webRoot));
        using var client = app.CreateClient();
        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain("Ordkort test", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GetAsset_Production_ReturnsNotFound()
    {
        using var app = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production").UseWebRoot(webRoot));
        using var client = app.CreateClient();
        using var response = await client.GetAsync("/assets/app.js");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("console.log", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/api/unknown")]
    [InlineData("/api")]
    [InlineData("/assets/missing.js")]
    [InlineData("/scalar")]
    [InlineData("/openapi/v1.json")]
    public async Task GetUnknownRoute_Production_ReturnsProblemInsteadOfFrontend(string path)
    {
        using var app = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production").UseWebRoot(webRoot));
        using var client = app.CreateClient();
        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    public void Dispose()
    {
        factory.Dispose();
        Directory.Delete(webRoot, recursive: true);
    }
}
