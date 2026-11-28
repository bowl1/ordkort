using Microsoft.Extensions.Time.Testing;
using Ordkort.Api.Models;

namespace Ordkort.Tests.Models;

public sealed class CardTests
{
    [Fact]
    public void CreateNew_AtImportTime_SetsInitialSchedule()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero));

        var card = Card.CreateNew(1, "gå", "går", "gik", "gået", "to walk", "走", 3, time.GetUtcNow());

        Assert.Equal(2.5, card.EaseFactor, precision: 2);
        Assert.Equal(0, card.IntervalDays);
        Assert.Equal(0, card.Repetitions);
        Assert.Equal(time.GetUtcNow(), card.DueAt);
        Assert.Equal(time.GetUtcNow(), card.CreatedAt);
        Assert.Null(card.Example);
    }
}
