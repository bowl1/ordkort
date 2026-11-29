using Ordkort.Api.Scheduling;

namespace Ordkort.Tests.Scheduling;

// 直接调用纯算法，与规范中手算的期望值比较，不依赖数据库或真实时钟。
public sealed class Sm2SchedulerTests
{
    // 与 TASKS.md 的日期测试保持一致，避免测试依赖系统当前时间。
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private readonly Sm2Scheduler scheduler = new();

    // 每行依次为：原次数、原间隔、原系数、评分、预期次数、预期间隔、预期系数。
    // 这 8 行严格对应 TASKS.md 中手算的期望值，不使用被测算法生成答案。
    [Theory]
    [InlineData(0, 0, 2.5, ReviewQuality.Good, 1, 1, 2.5)]
    [InlineData(1, 1, 2.5, ReviewQuality.Good, 2, 6, 2.5)]
    [InlineData(2, 6, 2.5, ReviewQuality.Good, 3, 15, 2.5)]
    [InlineData(2, 6, 2.5, ReviewQuality.Easy, 3, 15, 2.6)]
    [InlineData(2, 6, 2.5, ReviewQuality.Hard, 3, 15, 2.36)]
    [InlineData(3, 15, 2.5, ReviewQuality.Again, 0, 1, 2.5)]
    [InlineData(0, 0, 2.5, ReviewQuality.Again, 0, 1, 2.5)]
    [InlineData(2, 6, 1.35, ReviewQuality.Hard, 3, 8, 1.3)]
    public void Schedule_SpecifiedReview_ReturnsExpectedSchedule(
        int repetitions, int intervalDays, double easeFactor, ReviewQuality quality,
        int expectedRepetitions, int expectedIntervalDays, double expectedEaseFactor)
    {
        var state = new CardState(repetitions, intervalDays, easeFactor);

        var result = scheduler.Schedule(state, quality, Now);

        Assert.Equal(expectedRepetitions, result.Repetitions);
        Assert.Equal(expectedIntervalDays, result.IntervalDays);
        // double 有浮点误差，按规范比较到小数点后两位。
        Assert.Equal(expectedEaseFactor, result.EaseFactor, precision: 2);
        Assert.Equal(Now.AddDays(expectedIntervalDays), result.DueAt);
    }

    // 单独验证规范给出的具体日期，而不只验证间隔天数。
    [Fact]
    public void Schedule_ThirdGoodReview_SetsDueDateFifteenDaysLater()
    {
        var state = new CardState(2, 6, 2.5);

        var result = scheduler.Schedule(state, ReviewQuality.Good, Now);

        Assert.Equal(new DateTimeOffset(2026, 1, 16, 9, 0, 0, TimeSpan.Zero), result.DueAt);
    }

    // 默认舍入会把 2.5 舍入为偶数 2；本项目要求得到 3。
    [Fact]
    public void Schedule_MidpointInterval_RoundsAwayFromZero()
    {
        var state = new CardState(2, 1, 2.5);

        var result = scheduler.Schedule(state, ReviewQuality.Good, Now);

        Assert.Equal(3, result.IntervalDays);
        Assert.Equal(Now.AddDays(3), result.DueAt);
    }

    [Fact]
    public void Schedule_RepeatedHardReviews_KeepsEaseAtMinimum()
    {
        var state = new CardState(2, 6, 1.35);

        // 把每次结果作为下一次输入，验证系数到达下限后不会继续下降。
        for (var review = 0; review < 5; review++)
        {
            var result = scheduler.Schedule(state, ReviewQuality.Hard, Now);
            Assert.Equal(1.3, result.EaseFactor, precision: 2);
            state = new CardState(result.Repetitions, result.IntervalDays, result.EaseFactor);
        }
    }
}
