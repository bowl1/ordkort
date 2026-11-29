using Microsoft.EntityFrameworkCore;
using Ordkort.Api.Data;
using Ordkort.Api.Dtos;
using Ordkort.Api.Models;

namespace Ordkort.Api.Services;

// 负责固定词表的查询；通过构造函数注入数据库上下文与可替换时钟。
public sealed class CardService(AppDbContext db, TimeProvider timeProvider)
{
    // null 表示卡组不存在；空列表表示卡组存在，但没有匹配的词卡。
    public async Task<List<CardResponse>?> ListAsync(
        int deckId, string? search, CancellationToken cancellationToken)
    {
        if (!await db.Decks.AnyAsync(d => d.Id == deckId, cancellationToken)) return null;

        var query = db.Cards.AsNoTracking().Where(c => c.DeckId == deckId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            // ILIKE 在 PostgreSQL 中执行不区分大小写的匹配。
            // 转义通配符，使用户输入的 %、_ 和反斜杠被当作普通搜索字符。
            var escaped = search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
            var pattern = $"%{escaped}%";
            query = query.Where(c =>
                EF.Functions.ILike(c.Infinitive, pattern, "\\") ||
                EF.Functions.ILike(c.MeaningEn, pattern, "\\") ||
                EF.Functions.ILike(c.MeaningZh, pattern, "\\"));
        }

        var cards = await query.OrderBy(c => c.Id).ToListAsync(cancellationToken);
        return cards.Select(ToResponse).ToList();
    }

    public async Task<List<CardResponse>?> GetDueAsync(
        int deckId, int limit, CancellationToken cancellationToken)
    {
        if (!await db.Decks.AnyAsync(d => d.Id == deckId, cancellationToken)) return null;

        // 一次请求只读取一次时钟，所有词卡按同一时刻判断；恰好到期也应返回。
        var now = timeProvider.GetUtcNow();
        var cards = await db.Cards.AsNoTracking()
            .Where(c => c.DeckId == deckId && c.DueAt <= now)
            .OrderBy(c => c.DueAt)
            .ThenBy(c => c.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

        // Where / OrderBy / Take 都在 ToListAsync 之前，由数据库筛选、排序和限量。
        // 只读查询不追踪实体，也不修改词卡的排程状态。
        return cards.Select(ToResponse).ToList();
    }

    // 显式列出响应字段，避免把导航关系和数据库内部细节序列化给客户端。
    private static CardResponse ToResponse(Card card) => new(
        card.Id, card.DeckId, card.Infinitive, card.Present, card.Past, card.PastParticiple,
        card.MeaningEn, card.MeaningZh, card.Example, card.FrequencyRank,
        card.EaseFactor, card.IntervalDays, card.Repetitions, card.DueAt, card.CreatedAt,
        card.ExampleZh, card.Usage, card.Pronunciation, card.PronunciationText, card.AudioUrl);
}
