namespace Ordkort.Api.Scheduling;

/// <summary>复习前的状态快照，让算法只依赖所需数据，不依赖数据库实体 Card。</summary>
/// <param name="Repetitions">当前连续答对次数，用来区分首次、第二次和后续成功复习。</param>
/// <param name="IntervalDays">上一次安排的复习间隔，单位为天。</param>
/// <param name="EaseFactor">复习前的难度系数，数值越大，后续间隔增长越快。</param>
public sealed record CardState(int Repetitions, int IntervalDays, double EaseFactor);
