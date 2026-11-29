namespace Ordkort.Api.Scheduling;

/// <summary>算法返回的新计划；使用不可变 record，避免计算结果被意外修改。</summary>
/// <param name="Repetitions">本次复习后的连续答对次数。</param>
/// <param name="IntervalDays">本次安排的复习间隔，单位为天。</param>
/// <param name="EaseFactor">更新后的难度系数，供下一次计算间隔使用。</param>
/// <param name="DueAt">以本次复习时间为起点计算出的下次复习时间。</param>
public sealed record ScheduleResult(
    int Repetitions, int IntervalDays, double EaseFactor, DateTimeOffset DueAt);
