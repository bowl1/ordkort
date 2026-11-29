using Ordkort.Api.Dtos;
using Ordkort.Api.Scheduling;
using Ordkort.Api.Services;

namespace Ordkort.Api.Endpoints;

// 接收复习评分并委托服务处理；排程算法和保存操作不放在接口中。
public static class ReviewEndpoints
{
    public static void MapReviewEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // Produces 系列声明接口文档；实际状态码由下面的处理方法决定。
        endpoints.MapPost("/api/cards/{id:int}/review", SubmitAsync).WithTags("Reviews")
            .Produces<ReviewResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    // id 来自路径，request 来自 JSON 请求体，service 由依赖注入提供。
    private static async Task<IResult> SubmitAsync(
        int id, SubmitReviewRequest request, ReviewService service, CancellationToken cancellationToken)
    {
        // C# 可以把任意整数强转为枚举，所以转换前必须检查它是否为合法成员。
        if (!Enum.IsDefined(typeof(ReviewQuality), request.Quality))
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid review quality", detail: "quality must be 1, 3, 4, or 5.");

        var quality = (ReviewQuality)request.Quality;
        var response = await service.SubmitAsync(id, quality, cancellationToken);
        return response is null
            ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Card not found")
            : Results.Ok(response);
    }
}
