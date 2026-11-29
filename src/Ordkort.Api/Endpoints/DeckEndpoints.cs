using Ordkort.Api.Dtos;
using Ordkort.Api.Services;

namespace Ordkort.Api.Endpoints;

// 卡组的 HTTP 入口：校验请求、调用服务，并转换为对应的状态码和响应。
public static class DeckEndpoints
{
    public static RouteGroupBuilder MapDeckEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // 统一路由前缀；WithTags 只给接口文档分组，Produces 声明预期响应。
        var group = endpoints.MapGroup("/api/decks").WithTags("Decks");

        group.MapGet("", ListAsync).Produces<List<DeckResponse>>();
        group.MapGet("/{deckId:int}", GetAsync)
            .Produces<DeckResponse>().ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("", CreateAsync)
            .Produces<DeckResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest);
        group.MapPut("/{deckId:int}", UpdateAsync)
            .Produces<DeckResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapDelete("/{deckId:int}", DeleteAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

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

    private static async Task<IResult> CreateAsync(
        SaveDeckRequest request, DeckService service, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) return InvalidName();

        var deck = await service.CreateAsync(request.Name.Trim(), request.Description, cancellationToken);
        // 201 表示创建成功；Location 响应头给出新卡组的查询地址。
        return Results.Created($"/api/decks/{deck.Id}", deck);
    }

    // 创建和修改复用同一请求类型；先校验再调用服务，避免无效写入。
    private static async Task<IResult> UpdateAsync(
        int deckId, SaveDeckRequest request, DeckService service, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) return InvalidName();

        var deck = await service.UpdateAsync(deckId, request.Name.Trim(), request.Description, cancellationToken);
        return deck is null ? NotFound() : Results.Ok(deck);
    }

    // 成功删除返回 204（无响应体）；目标不存在则返回 404。
    private static async Task<IResult> DeleteAsync(
        int deckId, DeckService service, CancellationToken cancellationToken) =>
        await service.DeleteAsync(deckId, cancellationToken)
            ? Results.NoContent()
            : NotFound();

    // ProblemDetails 为输入错误提供统一的 status、title 和 detail 字段。
    private static IResult InvalidName() => Results.Problem(
        statusCode: StatusCodes.Status400BadRequest,
        title: "Invalid deck name",
        detail: "Name must contain at least one non-whitespace character.");

    private static IResult NotFound() => Results.Problem(
        statusCode: StatusCodes.Status404NotFound,
        title: "Deck not found");
}
