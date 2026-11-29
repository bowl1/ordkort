using Microsoft.EntityFrameworkCore;
using Ordkort.Api.Data;
using Ordkort.Api.Dtos;
using Ordkort.Api.Models;
using Ordkort.Api.Scheduling;

namespace Ordkort.Api.Services;

// 通过构造函数接收依赖：服务协调流程，具体算法可以通过 IScheduler 替换。
public sealed class ReviewService(AppDbContext db, IScheduler scheduler, TimeProvider timeProvider)
{
    public async Task<ReviewResponse?> SubmitAsync(
        int cardId, ReviewQuality quality, CancellationToken cancellationToken)
    {
        // 此处需要 EF 跟踪词卡，稍后 SaveChangesAsync 才能保存其状态变化。
        var card = await db.Cards.SingleOrDefaultAsync(c => c.Id == cardId, cancellationToken);
        if (card is null) return null;

        // 同一次复习共用一个时间值，使到期时间和日志时间保持一致。
        var now = timeProvider.GetUtcNow();
        var state = new CardState(card.Repetitions, card.IntervalDays, card.EaseFactor);
        var result = scheduler.Schedule(state, quality, now);
        card.ApplySchedule(result);

        db.ReviewLogs.Add(new ReviewLog
        {
            CardId = card.Id,
            CreatedAt = now,
            ReviewedAt = now,
            Quality = (int)quality,
            IntervalAfter = result.IntervalDays,
            EaseAfter = result.EaseFactor
        });

        // 同一 DbContext 中只保存一次。EF Core 的事务保证词卡更新和日志插入一起成功或回滚。
        await db.SaveChangesAsync(cancellationToken);
        return new ReviewResponse(card.Id, card.Repetitions, card.IntervalDays, card.EaseFactor, card.DueAt);
    }
}
