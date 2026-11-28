namespace Ordkort.Api.Models;

public abstract class Entity
{
    public int Id { get; private set; }
    public DateTimeOffset CreatedAt { get; init; }
}
