namespace Ordkort.Api.Scheduling;

/// <summary>纯计算的 SM-2 实现：相同输入得到相同结果，不读数据库、不获取系统时间。</summary>
public sealed class Sm2Scheduler : IScheduler
{
    public ScheduleResult Schedule(CardState state, ReviewQuality quality, DateTimeOffset now)
    {
        // 没记住就重新开始：明天再复习，但保留原难度系数。
        if (quality == ReviewQuality.Again)
        {
            return new ScheduleResult(0, 1, state.EaseFactor, now.AddDays(1));
        }

        // 必须先用旧难度系数算间隔，再更新系数，否则 Easy / Hard 会改变本次间隔。
        var interval = state.Repetitions switch
        {
            0 => 1, // 第一次成功后隔 1 天。
            1 => 6, // 第二次成功后隔 6 天。
            // 后续按旧间隔增长；明确采用远离零的中点舍入，使 2.5 得到 3。
            _ => (int)Math.Round(
                state.IntervalDays * state.EaseFactor, MidpointRounding.AwayFromZero)
        };
        // 评分距离满分 5 越远，系数扣减越多；最低保持 1.3，避免间隔增长过慢。
        var difference = 5 - (int)quality;
        var ease = Math.Max(
            1.3, state.EaseFactor + 0.1 - difference * (0.08 + 0.02 * difference));

        // 返回新结果，不修改输入；迟到复习时也从本次 now 开始安排下一次。
        return new ScheduleResult(state.Repetitions + 1, interval, ease, now.AddDays(interval));
    }
}
