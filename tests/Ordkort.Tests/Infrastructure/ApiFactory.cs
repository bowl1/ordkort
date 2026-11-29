using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Ordkort.Tests.Infrastructure;

// 在测试进程中启动真实 API 管线，CreateClient 返回可向其发送请求的客户端。
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // 覆盖运行环境，不继承本地 Development 设置。
        builder.UseEnvironment("Testing");
        // 普通接口测试显式安排测试数据，不让启动词表改变其预期。
        // DatabaseStartupTests 会覆盖为 true，独立验证真实的启动初始化。
        builder.ConfigureAppConfiguration((_, configuration) =>
            // 内存配置覆盖默认配置；其他测试还可继续替换连接字符串等设置。
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SeedData:Enabled"] = "false"
            }));
    }
}
