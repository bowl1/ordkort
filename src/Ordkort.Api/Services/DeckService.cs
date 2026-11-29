using Microsoft.EntityFrameworkCore;
using Ordkort.Api.Data;
using Ordkort.Api.Dtos;
using Ordkort.Api.Models;

namespace Ordkort.Api.Services;

// 协调卡组的增删改查，并向接口返回 DTO，而不是 EF 实体。
public sealed class DeckService(AppDbContext db, TimeProvider timeProvider)
{
    public Task<List<DeckResponse>> ListAsync(CancellationToken cancellationToken) =>
        ProjectDecks(db.Decks.OrderBy(d => d.Id)).ToListAsync(cancellationToken);

    // SingleOrDefaultAsync 找不到时返回 null，由接口层映射成 404。
    public Task<DeckResponse?> GetAsync(int deckId, CancellationToken cancellationToken) =>
        ProjectDecks(db.Decks.Where(d => d.Id == deckId)).SingleOrDefaultAsync(cancellationToken);

    public async Task<DeckResponse> CreateAsync(
        string name, string? description, CancellationToken cancellationToken)
    {
        var deck = new Deck
        {
            Name = name,
            Description = description,
            CreatedAt = timeProvider.GetUtcNow()
        };
        // Add 先登记新增实体，SaveChangesAsync 才真正写入并取得数据库主键。
        db.Decks.Add(deck);
        await db.SaveChangesAsync(cancellationToken);
        return new DeckResponse(deck.Id, deck.Name, deck.Description, deck.CreatedAt, 0);
    }

    public async Task<DeckResponse?> UpdateAsync(
        int deckId, string name, string? description, CancellationToken cancellationToken)
    {
        var deck = await db.Decks.SingleOrDefaultAsync(d => d.Id == deckId, cancellationToken);
        if (deck is null) return null;

        // 查询出的实体默认被跟踪，修改属性后保存即可，不需要再调用 Update。
        deck.Name = name;
        deck.Description = description;
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(deckId, cancellationToken);
    }

    public async Task<bool> DeleteAsync(int deckId, CancellationToken cancellationToken)
    {
        var deck = await db.Decks.SingleOrDefaultAsync(d => d.Id == deckId, cancellationToken);
        if (deck is null) return false;

        // 级联删除规则在 AppDbContext 中配置，服务不必逐张删除词卡。
        db.Decks.Remove(deck);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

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
