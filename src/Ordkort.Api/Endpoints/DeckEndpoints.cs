using Ordkort.Api.Dtos;
using Ordkort.Api.Services;

namespace Ordkort.Api.Endpoints;

public static class DeckEndpoints
{
    public static RouteGroupBuilder MapDeckEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/decks").WithTags("Decks");

        group.MapGet("", ListAsync).Produces<List<DeckResponse>>();
        group.MapGet("/{deckId:int}", GetAsync)
            .Produces<DeckResponse>().ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("", CreateAsync)
            .Produces<DeckResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest);
        group.MapPut("/{deckId:int}", UpdateAsync)
            .Produces<DeckResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapDelete("/{deckId:int}", DeleteAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return group;
    }

    private static async Task<IResult> ListAsync(DeckService service, CancellationToken cancellationToken) =>
        Results.Ok(await service.ListAsync(cancellationToken));

    private static async Task<IResult> GetAsync(
        int deckId, DeckService service, CancellationToken cancellationToken)
    {
        var deck = await service.GetAsync(deckId, cancellationToken);
        return deck is null ? NotFound() : Results.Ok(deck);
    }

    private static async Task<IResult> CreateAsync(
        SaveDeckRequest request, DeckService service, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) return InvalidName();

        var deck = await service.CreateAsync(request.Name.Trim(), request.Description, cancellationToken);
        return Results.Created($"/api/decks/{deck.Id}", deck);
    }

    private static async Task<IResult> UpdateAsync(
        int deckId, SaveDeckRequest request, DeckService service, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) return InvalidName();

        var deck = await service.UpdateAsync(deckId, request.Name.Trim(), request.Description, cancellationToken);
        return deck is null ? NotFound() : Results.Ok(deck);
    }

    private static async Task<IResult> DeleteAsync(
        int deckId, DeckService service, CancellationToken cancellationToken) =>
        await service.DeleteAsync(deckId, cancellationToken)
            ? Results.NoContent()
            : NotFound();

    private static IResult InvalidName() => Results.Problem(
        statusCode: StatusCodes.Status400BadRequest,
        title: "Invalid deck name",
        detail: "Name must contain at least one non-whitespace character.");

    private static IResult NotFound() => Results.Problem(
        statusCode: StatusCodes.Status404NotFound,
        title: "Deck not found");
}
