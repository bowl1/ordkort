using Ordkort.Api.Dtos;
using Ordkort.Api.Services;

namespace Ordkort.Api.Endpoints;

// 统计接口只负责 HTTP 映射，计数与连续天数的计算交给 StatsService。
public static class StatsEndpoints
{
    public static void MapStatsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/stats", GetAsync).WithTags("Stats")
            .Produces<StatsResponse>();
    }

    // 服务由依赖注入提供；请求取消信号继续传递到数据库查询。
    private static async Task<IResult> GetAsync(StatsService service, CancellationToken cancellationToken) =>
        Results.Ok(await service.GetAsync(cancellationToken));
}
