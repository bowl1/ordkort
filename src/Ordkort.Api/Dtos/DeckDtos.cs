namespace Ordkort.Api.Dtos;

public sealed record SaveDeckRequest(string? Name, string? Description = null);

public sealed record DeckResponse(
    int Id, string Name, string? Description, DateTimeOffset CreatedAt, int DueCount);
