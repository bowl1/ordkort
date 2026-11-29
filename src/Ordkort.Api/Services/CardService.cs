using Microsoft.EntityFrameworkCore;
using Npgsql;
using Ordkort.Api.Data;
using Ordkort.Api.Dtos;
using Ordkort.Api.Models;

namespace Ordkort.Api.Services;

// 负责词卡的查询和保存；通过构造函数注入数据库上下文与可替换时钟。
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

    public async Task<CardWriteResult> CreateAsync(
        int deckId, SaveCardRequest request, CancellationToken cancellationToken)
    {
        if (!await db.Decks.AnyAsync(d => d.Id == deckId, cancellationToken))
            return new(CardWriteStatus.NotFound);

        // 请求已经在接口层校验；工厂统一设置新卡的排程默认值和导入时间。
        var card = Card.CreateNew(deckId,
            request.Infinitive!.Trim(), request.Present!.Trim(), request.Past!.Trim(),
            request.PastParticiple!.Trim(), request.MeaningEn!.Trim(), request.MeaningZh!.Trim(),
            request.FrequencyRank, timeProvider.GetUtcNow(), request.Example?.Trim(),
            request.ExampleZh?.Trim(), request.Usage?.Trim(), request.Pronunciation?.Trim(),
            request.PronunciationText?.Trim(), request.AudioUrl?.Trim());
        db.Cards.Add(card);
        return await SaveAsync(card, cancellationToken);
    }

    public async Task<CardWriteResult> UpdateAsync(
        int id, SaveCardRequest request, CancellationToken cancellationToken)
    {
        var card = await db.Cards.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (card is null) return new(CardWriteStatus.NotFound);

        // 仅修改词汇内容，不调用 ApplySchedule，因此已有复习进度得以保留。
        card.Infinitive = request.Infinitive!.Trim();
        card.Present = request.Present!.Trim();
        card.Past = request.Past!.Trim();
        card.PastParticiple = request.PastParticiple!.Trim();
        card.MeaningEn = request.MeaningEn!.Trim();
        card.MeaningZh = request.MeaningZh!.Trim();
        card.FrequencyRank = request.FrequencyRank;
        card.Example = request.Example?.Trim();
        card.ExampleZh = request.ExampleZh?.Trim();
        card.Usage = request.Usage?.Trim();
        card.Pronunciation = request.Pronunciation?.Trim();
        card.PronunciationText = request.PronunciationText?.Trim();
        card.AudioUrl = request.AudioUrl?.Trim();
        return await SaveAsync(card, cancellationToken);
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var card = await db.Cards.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (card is null) return false;

        db.Cards.Remove(card);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<CardWriteResult> SaveAsync(Card card, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return new(CardWriteStatus.Success, ToResponse(card));
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_Cards_DeckId_Infinitive"
        })
        {
            // 只处理指定的重复约束；其他数据库异常不能误报成“词卡重复”。
            // 由数据库最终判重，也能拦截并发请求同时创建相同词卡的情况。
            return new(CardWriteStatus.DuplicateInfinitive);
        }
    }

    // 显式列出响应字段，避免把导航关系和数据库内部细节序列化给客户端。
    private static CardResponse ToResponse(Card card) => new(
        card.Id, card.DeckId, card.Infinitive, card.Present, card.Past, card.PastParticiple,
        card.MeaningEn, card.MeaningZh, card.Example, card.FrequencyRank,
        card.EaseFactor, card.IntervalDays, card.Repetitions, card.DueAt, card.CreatedAt,
        card.ExampleZh, card.Usage, card.Pronunciation, card.PronunciationText, card.AudioUrl);
}

// 服务返回业务结果，由接口层决定 HTTP 状态码，避免服务依赖 HTTP 类型。
public enum CardWriteStatus { Success, NotFound, DuplicateInfinitive }
public sealed record CardWriteResult(CardWriteStatus Status, CardResponse? Card = null);
