namespace Ordkort.Api.Models;

public sealed class Card : Entity
{
    private Card() { }

    public int DeckId { get; private set; }
    public Deck Deck { get; private set; } = null!;
    public string Infinitive { get; set; } = string.Empty;
    public string Present { get; set; } = string.Empty;
    public string Past { get; set; } = string.Empty;
    public string PastParticiple { get; set; } = string.Empty;
    public string MeaningEn { get; set; } = string.Empty;
    public string MeaningZh { get; set; } = string.Empty;
    public string? Example { get; set; }
    public int FrequencyRank { get; set; }
    public double EaseFactor { get; private set; }
    public int IntervalDays { get; private set; }
    public int Repetitions { get; private set; }
    public DateTimeOffset DueAt { get; private set; }
    public ICollection<ReviewLog> ReviewLogs { get; } = new List<ReviewLog>();

    public static Card CreateNew(
        int deckId, string infinitive, string present, string past, string pastParticiple,
        string meaningEn, string meaningZh, int frequencyRank, DateTimeOffset importedAt,
        string? example = null) => new()
        {
            DeckId = deckId,
            Infinitive = infinitive,
            Present = present,
            Past = past,
            PastParticiple = pastParticiple,
            MeaningEn = meaningEn,
            MeaningZh = meaningZh,
            FrequencyRank = frequencyRank,
            Example = example,
            EaseFactor = 2.5,
            IntervalDays = 0,
            Repetitions = 0,
            DueAt = importedAt.ToUniversalTime(),
            CreatedAt = importedAt.ToUniversalTime()
        };
}
