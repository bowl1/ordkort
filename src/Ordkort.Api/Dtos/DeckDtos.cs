namespace Ordkort.Api.Dtos;

// 请求 DTO 只接收可编辑内容；名称在接口层检查，编号和时间由后端决定。
public sealed record SaveDeckRequest(string? Name, string? Description = null);

// 响应带上到期数量 DueCount，前端无需再读取整组词卡来计数。
public sealed record DeckResponse(
    int Id, string Name, string? Description, DateTimeOffset CreatedAt, int DueCount);
