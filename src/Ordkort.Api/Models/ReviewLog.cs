namespace Ordkort.Api.Models;

// 每次复习保留一条历史记录，保存当时的评分和计算结果，供统计使用。
public sealed class ReviewLog : Entity
{
    public int CardId { get; init; }
    public Card Card { get; private set; } = null!;
    public DateTimeOffset ReviewedAt { get; init; }
    public int Quality { get; init; }
    public int IntervalAfter { get; init; }
    public double EaseAfter { get; init; }
}
