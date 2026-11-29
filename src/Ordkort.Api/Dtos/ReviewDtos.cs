namespace Ordkort.Api.Dtos;

// HTTP 接收整数评分，接口校验后再转换为 ReviewQuality 枚举。
public sealed record SubmitReviewRequest(int Quality);

// 只返回前端需要的新排程，不暴露数据库实体或复习日志导航属性。
public sealed record ReviewResponse(
    int CardId, int Repetitions, int IntervalDays, double EaseFactor, DateTimeOffset DueAt);
