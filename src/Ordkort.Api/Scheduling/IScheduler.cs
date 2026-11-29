namespace Ordkort.Api.Scheduling;

/// <summary>抽象排程能力，后续服务依赖此接口，便于独立测试或替换算法。</summary>
public interface IScheduler
{
    // now 由调用方提供，使测试可以固定时间，结果不会随实际运行日期变化。
    ScheduleResult Schedule(CardState state, ReviewQuality quality, DateTimeOffset now);
}
