namespace Ordkort.Api.Dtos;

// 四项全局统计；复习次数与连续学习天数分别按日志条数和 UTC 日期计算。
public sealed record StatsResponse(int TotalCards, int DueCount, int ReviewedToday, int StreakDays);
