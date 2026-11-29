using Microsoft.EntityFrameworkCore;
using Ordkort.Api.Data;
using Ordkort.Api.Dtos;

namespace Ordkort.Api.Services;

// 只读取当前词卡和复习历史，不修改排程；接口层无需了解统计规则。
public sealed class StatsService(AppDbContext db, TimeProvider timeProvider)
{
    public async Task<StatsResponse> GetAsync(CancellationToken cancellationToken)
    {
        // 整次请求共用一个 UTC 时间，避免多次读取时钟时跨午夜而改变日期边界。
        var now = timeProvider.GetUtcNow();
        var today = now.UtcDateTime.Date;
        var startOfToday = new DateTimeOffset(today, TimeSpan.Zero);

        // 让数据库执行计数，不把词卡和日志实体全部加载到内存。
        // 同一 DbContext 不支持并发查询，因此依次 await。
        var totalCards = await db.Cards.CountAsync(cancellationToken);
        var dueCount = await db.Cards.CountAsync(c => c.DueAt <= now, cancellationToken);
        var reviewedToday = await db.ReviewLogs.CountAsync(
            r => r.ReviewedAt >= startOfToday && r.ReviewedAt <= now, cancellationToken);

        // 日期转换、去重和排序在数据库执行；只取日期，不加载整条复习日志。
        // Npgsql 将 DateTimeOffset.DateTime 转为 AT TIME ZONE 'UTC'，不使用本地时区。
        var reviewDates = await db.ReviewLogs
            .Where(r => r.ReviewedAt <= now)
            .Select(r => r.ReviewedAt.DateTime.Date)
            .Distinct()
            .OrderByDescending(date => date)
            .ToListAsync(cancellationToken);

        // 今天尚未学习时允许从昨天接续；今天和昨天均无记录则天数为 0。
        var expectedDate = reviewDates.Count > 0 && reviewDates[0] == today
            ? today : today.AddDays(-1);
        var streakDays = 0;
        foreach (var date in reviewDates)
        {
            if (date != expectedDate) break;
            streakDays++;
            expectedDate = expectedDate.AddDays(-1);
        }

        return new StatsResponse(totalCards, dueCount, reviewedToday, streakDays);
    }
}
