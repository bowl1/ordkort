using Ordkort.Api.Dtos;
using Ordkort.Api.Services;

namespace Ordkort.Api.Endpoints;

// 固定卡组的只读入口：调用服务，将查询结果转换为 HTTP 响应。
public static class DeckEndpoints
{
    public static RouteGroupBuilder MapDeckEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // 统一路由前缀；WithTags 只给接口文档分组，Produces 声明预期响应。
        var group = endpoints.MapGroup("/api/decks").WithTags("Decks");

        group.MapGet("", ListAsync).Produces<List<DeckResponse>>();
        group.MapGet("/{deckId:int}", GetAsync)
            .Produces<DeckResponse>().ProducesProblem(StatusCodes.Status404NotFound);
        return group;
    }

    // service 由依赖注入提供；CancellationToken 将请求取消传递给数据库操作。
    private static async Task<IResult> ListAsync(DeckService service, CancellationToken cancellationToken) =>
        Results.Ok(await service.ListAsync(cancellationToken));

    // deckId 来自路由；IResult 表示框架随后执行的 HTTP 响应。
    private static async Task<IResult> GetAsync(
        int deckId, DeckService service, CancellationToken cancellationToken)
    {
        var deck = await service.GetAsync(deckId, cancellationToken);
        return deck is null ? NotFound() : Results.Ok(deck);
    }

    private static IResult NotFound() => Results.Problem(
        statusCode: StatusCodes.Status404NotFound,
        title: "Deck not found");
}
