namespace Ordkort.Api.Models;

public sealed class Deck : Entity
{
    public required string Name { get; set; }
    public string? Description { get; set; }
    public ICollection<Card> Cards { get; } = new List<Card>();
}
