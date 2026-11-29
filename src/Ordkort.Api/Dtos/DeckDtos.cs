namespace Ordkort.Api.Dtos;

// 响应带上到期数量 DueCount，前端无需再读取整组词卡来计数。
public sealed record DeckResponse(
    int Id, string Name, string? Description, DateTimeOffset CreatedAt, int DueCount);
