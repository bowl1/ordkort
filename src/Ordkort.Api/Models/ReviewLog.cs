namespace Ordkort.Api.Models;

public sealed class ReviewLog : Entity
{
    public int CardId { get; init; }
    public Card Card { get; private set; } = null!;
    public DateTimeOffset ReviewedAt { get; init; }
    public int Quality { get; init; }
    public int IntervalAfter { get; init; }
    public double EaseAfter { get; init; }
}
