using System.Net;
using Microsoft.AspNetCore.Hosting;

namespace Ordkort.Tests.Api;

public sealed class ApiDocumentationTests
{
    [Theory]
    [InlineData("/openapi/v1.json", "application/json")]
    [InlineData("/scalar/v1", "text/html")]
    public async Task GetDocumentation_InDevelopment_ReturnsOk(string path, string contentType)
    {
        await using var factory = new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>()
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
        await using var factory = new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
