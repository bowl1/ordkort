using Microsoft.EntityFrameworkCore;
using Ordkort.Api.Data;
using Ordkort.Api.Dtos;
using Ordkort.Api.Models;

namespace Ordkort.Api.Services;

public sealed class DeckService(AppDbContext db, TimeProvider timeProvider)
{
    public Task<List<DeckResponse>> ListAsync(CancellationToken cancellationToken) =>
        ProjectDecks(db.Decks.OrderBy(d => d.Id)).ToListAsync(cancellationToken);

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
        db.Decks.Add(deck);
        await db.SaveChangesAsync(cancellationToken);
        return new DeckResponse(deck.Id, deck.Name, deck.Description, deck.CreatedAt, 0);
    }

    public async Task<DeckResponse?> UpdateAsync(
        int deckId, string name, string? description, CancellationToken cancellationToken)
    {
        var deck = await db.Decks.SingleOrDefaultAsync(d => d.Id == deckId, cancellationToken);
        if (deck is null) return null;

        deck.Name = name;
        deck.Description = description;
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(deckId, cancellationToken);
    }

    public async Task<bool> DeleteAsync(int deckId, CancellationToken cancellationToken)
    {
        var deck = await db.Decks.SingleOrDefaultAsync(d => d.Id == deckId, cancellationToken);
        if (deck is null) return false;

        db.Decks.Remove(deck);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private IQueryable<DeckResponse> ProjectDecks(IQueryable<Deck> decks)
    {
        var now = timeProvider.GetUtcNow();
        return decks.AsNoTracking().Select(d => new DeckResponse(
            d.Id, d.Name, d.Description, d.CreatedAt,
            d.Cards.Count(c => c.DueAt <= now)));
    }
}
