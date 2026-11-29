using System.Net;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Api;

// 最小接口测试：从客户端发送请求，验证应用健康检查可以正常响应。
public sealed class HealthEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // Fact 表示独立测试；Assert 检查实际结果，不符合预期就让测试失败。
    [Fact]
    public async Task GetHealth_ReturnsOk()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
