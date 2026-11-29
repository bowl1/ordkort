using Ordkort.Api.Dtos;
using Ordkort.Api.Services;

namespace Ordkort.Api.Endpoints;

// HTTP 入口只负责参数校验和响应映射；数据库访问交给 CardService。
public static class CardEndpoints
{
    // 扩展方法让 Program.cs 可以通过 app.MapCardEndpoints() 集中注册这些路由。
    public static void MapCardEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // 列表和创建属于某个卡组；{deckId:int} 将路径中的整数绑定为 deckId。
        // WithTags 只在 Scalar / OpenAPI 中分组，不改变 URL。
        var deckCards = endpoints.MapGroup("/api/decks/{deckId:int}/cards").WithTags("Cards");
        // GET /api/decks/{deckId}/cards?search=...：空子路径直接使用上面的组路径。
        // Produces 系列声明文档中的响应格式，不负责实际执行或校验返回值。
        deckCards.MapGet("", ListAsync)
            .Produces<List<CardResponse>>().ProducesProblem(StatusCodes.Status404NotFound);
        // POST 同一地址：201 创建成功，400 输入无效，404 卡组不存在，409 同组词卡重复。
        deckCards.MapPost("", CreateAsync)
            .Produces<CardResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // 到期列表属于卡组，与 /cards 列表并列；省略 limit 时默认取 20 张。
        endpoints.MapGet("/api/decks/{deckId:int}/due", GetDueAsync).WithTags("Cards")
            .Produces<List<CardResponse>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        var cards = endpoints.MapGroup("/api/cards").WithTags("Cards");
        // PUT /api/cards/{id}：更新词汇内容，返回 200 和更新后的 DTO。
        cards.MapPut("/{id:int}", UpdateAsync)
            .Produces<CardResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        // DELETE /api/cards/{id}：删除成功只返回 204 状态码，不返回 JSON。
        cards.MapDelete("/{id:int}", DeleteAsync)
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status404NotFound);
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

    // ASP.NET Core 将 JSON 请求体反序列化为 SaveCardRequest。
    // async / await 等待服务的异步数据库操作，IResult 表示待执行的 HTTP 响应。
    private static async Task<IResult> CreateAsync(
        int deckId, SaveCardRequest request, CardService service, CancellationToken cancellationToken)
    {
        if (!IsValid(request)) return InvalidInput();
        var result = await service.CreateAsync(deckId, request, cancellationToken);
        // 创建失败的 NotFound 指的是目标卡组，不是尚未创建的词卡。
        return MapWriteResult(result, StatusCodes.Status201Created, "Deck");
    }

    // 与创建复用输入 DTO 和校验；DTO 不含排程字段，因此编辑不会重置复习进度。
    private static async Task<IResult> UpdateAsync(
        int id, SaveCardRequest request, CardService service, CancellationToken cancellationToken)
    {
        if (!IsValid(request)) return InvalidInput();
        var result = await service.UpdateAsync(id, request, cancellationToken);
        return MapWriteResult(result, StatusCodes.Status200OK, "Card");
    }

    // 服务以 bool 表示是否找到并删除了词卡；接口再转换为 204 或 404。
    private static async Task<IResult> DeleteAsync(
        int id, CardService service, CancellationToken cancellationToken) =>
        await service.DeleteAsync(id, cancellationToken) ? Results.NoContent() : NotFound("Card");

    // 入口先校验，避免将空词形、空释义或无效排名写入数据库。
    private static bool IsValid(SaveCardRequest request) =>
        !string.IsNullOrWhiteSpace(request.Infinitive) &&
        !string.IsNullOrWhiteSpace(request.Present) &&
        !string.IsNullOrWhiteSpace(request.Past) &&
        !string.IsNullOrWhiteSpace(request.PastParticiple) &&
        !string.IsNullOrWhiteSpace(request.MeaningEn) &&
        !string.IsNullOrWhiteSpace(request.MeaningZh) && request.FrequencyRank > 0 &&
        // 录音地址可选；提供时必须使用绝对 HTTPS URL，避免接受其他协议。
        (string.IsNullOrWhiteSpace(request.AudioUrl) ||
            Uri.TryCreate(request.AudioUrl.Trim(), UriKind.Absolute, out var audioUri) && audioUri.Scheme == Uri.UriSchemeHttps);

    // 服务返回业务状态，不依赖 HTTP；这里统一转换，避免创建和修改重复处理。
    // successStatus 区分创建的 201 与更新的 200，resource 用于说明哪个资源不存在。
    private static IResult MapWriteResult(CardWriteResult result, int successStatus, string resource) =>
        result.Status switch
        {
            CardWriteStatus.Success => Results.Json(result.Card, statusCode: successStatus),
            CardWriteStatus.NotFound => NotFound(resource),
            CardWriteStatus.DuplicateInfinitive => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: "Duplicate infinitive",
                detail: "This deck already contains a card with the same infinitive."),
            // 未定义的状态属于程序错误，不能伪装成用户输入错误。
            _ => throw new InvalidOperationException("Unknown card write result.")
        };

    // ProblemDetails 为错误提供统一 JSON 结构，包含 status、title 等字段。
    private static IResult NotFound(string resource) => Results.Problem(
        statusCode: StatusCodes.Status404NotFound, title: $"{resource} not found");

    // 校验失败就立即返回 400，不调用服务写入数据。
    private static IResult InvalidInput() => Results.Problem(
        statusCode: StatusCodes.Status400BadRequest, title: "Invalid card",
        detail: "Verb forms and both meanings must be non-empty; frequencyRank must be positive; audioUrl must use HTTPS when provided.");
}
