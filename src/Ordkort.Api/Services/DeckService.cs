using Microsoft.EntityFrameworkCore;
using Ordkort.Api.Data;
using Ordkort.Api.Dtos;
using Ordkort.Api.Models;

namespace Ordkort.Api.Services;

// 查询固定卡组，并向接口返回 DTO，而不是 EF 实体。
public sealed class DeckService(AppDbContext db, TimeProvider timeProvider)
{
    public Task<List<DeckResponse>> ListAsync(CancellationToken cancellationToken) =>
        ProjectDecks(db.Decks.OrderBy(d => d.Id)).ToListAsync(cancellationToken);

    // SingleOrDefaultAsync 找不到时返回 null，由接口层映射成 404。
    public Task<DeckResponse?> GetAsync(int deckId, CancellationToken cancellationToken) =>
        ProjectDecks(db.Decks.Where(d => d.Id == deckId)).SingleOrDefaultAsync(cancellationToken);

    // IQueryable 组合查询，直到 ToListAsync 等方法调用时才执行 SQL。
    // 直接投影为 DTO，并让数据库计算到期数量，不加载整组词卡。
    private IQueryable<DeckResponse> ProjectDecks(IQueryable<Deck> decks)
    {
        var now = timeProvider.GetUtcNow();
        return decks.AsNoTracking().Select(d => new DeckResponse(
            d.Id, d.Name, d.Description, d.CreatedAt,
            d.Cards.Count(c => c.DueAt <= now)));
    }
}
