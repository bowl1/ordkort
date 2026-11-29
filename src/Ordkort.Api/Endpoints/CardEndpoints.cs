using Ordkort.Api.Dtos;
using Ordkort.Api.Services;

namespace Ordkort.Api.Endpoints;

// 只读 HTTP 入口负责查询参数校验和响应映射；数据库访问交给 CardService。
public static class CardEndpoints
{
    // 扩展方法让 Program.cs 可以通过 app.MapCardEndpoints() 集中注册这些路由。
    public static void MapCardEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // 词卡列表属于某个卡组；{deckId:int} 将路径中的整数绑定为 deckId。
        // WithTags 只在 Scalar / OpenAPI 中分组，不改变 URL。
        var deckCards = endpoints.MapGroup("/api/decks/{deckId:int}/cards").WithTags("Cards");
        // GET /api/decks/{deckId}/cards?search=...：空子路径直接使用上面的组路径。
        // Produces 系列声明文档中的响应格式，不负责实际执行或校验返回值。
        deckCards.MapGet("", ListAsync)
            .Produces<List<CardResponse>>().ProducesProblem(StatusCodes.Status404NotFound);
        // 到期列表属于卡组，与 /cards 列表并列；省略 limit 时默认取 20 张。
        endpoints.MapGet("/api/decks/{deckId:int}/due", GetDueAsync).WithTags("Cards")
            .Produces<List<CardResponse>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    // deckId 来自路径，search 来自查询字符串，service 来自依赖注入容器。
    // CancellationToken 关联当前请求，将取消信号继续传给数据库操作。
    private static async Task<IResult> ListAsync(
        int deckId, string? search, CardService service, CancellationToken cancellationToken)
    {
        var cards = await service.ListAsync(deckId, search, cancellationToken);
        // null 表示卡组不存在；空列表则是合法结果，返回 200 和 []。
        return cards is null ? NotFound("Deck") : Results.Ok(cards);
    }

    // limit 来自查询字符串；非整数或超出 int 范围的输入由框架返回 400。
    private static async Task<IResult> GetDueAsync(
        int deckId, CardService service, CancellationToken cancellationToken, int limit = 20)
    {
        // 参数无效时立即返回，不让无效数量进入数据库查询。
        if (limit <= 0)
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid limit", detail: "limit must be a positive integer.");

        var cards = await service.GetDueAsync(deckId, limit, cancellationToken);
        // null 表示卡组不存在；没有到期词卡则正常返回 200 和空数组。
        return cards is null ? NotFound("Deck") : Results.Ok(cards);
    }

    // ProblemDetails 为错误提供统一 JSON 结构，包含 status、title 等字段。
    private static IResult NotFound(string resource) => Results.Problem(
        statusCode: StatusCodes.Status404NotFound, title: $"{resource} not found");
}
