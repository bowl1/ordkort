using System.Net;
using Microsoft.AspNetCore.Hosting;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Api;

// 分别在开发和生产环境启动应用，验证文档路由只在开发环境开放。
public sealed class ApiDocumentationTests
{
    // Theory 按每条 InlineData 各运行一次，复用同一套测试步骤。
    [Theory]
    [InlineData("/openapi/v1.json", "application/json")]
    [InlineData("/scalar/v1", "text/html")]
    public async Task GetDocumentation_InDevelopment_ReturnsOk(string path, string contentType)
    {
        await using var factory = new ApiFactory()
            .WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(contentType, response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/scalar/v1")]
    public async Task GetDocumentation_InProduction_ReturnsNotFound(string path)
    {
        await using var factory = new ApiFactory()
            .WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
