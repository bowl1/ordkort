using Microsoft.Extensions.DependencyInjection;
using Ordkort.Api.Scheduling;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Scheduling;

// 检查依赖注入配置，确认 IScheduler 解析为同一个 SM-2 单例。
public sealed class SchedulerRegistrationTests
{
    [Fact]
    public void ResolveScheduler_InDifferentScopes_ReturnsSameSm2Scheduler()
    {
        using var factory = new ApiFactory();
        // 创建两个独立作用域，验证 singleton 在不同作用域中仍是同一实例。
        using var firstScope = factory.Services.CreateScope();
        using var secondScope = factory.Services.CreateScope();

        var first = firstScope.ServiceProvider.GetRequiredService<IScheduler>();
        var second = secondScope.ServiceProvider.GetRequiredService<IScheduler>();

        Assert.IsType<Sm2Scheduler>(first);
        // Same 比较对象身份，而不是字段值是否相等。
        Assert.Same(first, second);
    }
}
