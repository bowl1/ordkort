namespace Ordkort.Api.Models;

// 卡组用于归类词卡；Cards 是 EF 的导航属性，表示一对多关系。
public sealed class Deck : Entity
{
    public required string Name { get; set; }
    public string? Description { get; set; }
    public ICollection<Card> Cards { get; } = new List<Card>();
}
