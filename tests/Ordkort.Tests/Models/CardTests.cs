using Microsoft.Extensions.Time.Testing;
using Ordkort.Api.Models;
using Ordkort.Api.Scheduling;

namespace Ordkort.Tests.Models;

// 纯实体测试，不启动数据库：验证新卡默认值、排程更新和到期判断。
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

    [Fact]
    public void IsDue_NewCard_ReturnsTrueAtImportTime()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero));
        var card = NewCard(time.GetUtcNow());

        // 新卡从导入时刻就可以学习，不需要先等一个复习间隔。
        Assert.True(card.IsDue(time.GetUtcNow()));
    }

    [Fact]
    public void ApplySchedule_NewResult_UpdatesAllSchedulingFields()
    {
        var now = new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);
        var card = NewCard(now);
        var result = new ScheduleResult(3, 15, 2.36, now.AddDays(15));

        card.ApplySchedule(result);

        // 使用与新卡默认值不同的结果，确保四个状态字段都确实更新。
        Assert.Equal(result.Repetitions, card.Repetitions);
        Assert.Equal(result.IntervalDays, card.IntervalDays);
        Assert.Equal(result.EaseFactor, card.EaseFactor, precision: 2);
        Assert.Equal(result.DueAt, card.DueAt);
        Assert.Equal(now, card.CreatedAt);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public void IsDue_AroundDueTime_ReturnsExpectedResult(int secondsFromDue, bool expected)
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero));
        var card = NewCard(time.GetUtcNow());
        card.ApplySchedule(new ScheduleResult(1, 1, 2.5, time.GetUtcNow().AddDays(1)));

        // 快进测试时钟，分别验证到期前一秒、恰好到期、到期后一秒。
        time.Advance(TimeSpan.FromDays(1) + TimeSpan.FromSeconds(secondsFromDue));

        Assert.Equal(expected, card.IsDue(time.GetUtcNow()));
    }

    private static Card NewCard(DateTimeOffset importedAt) =>
        Card.CreateNew(1, "gå", "går", "gik", "gået", "to walk", "走", 3, importedAt);
}
