namespace Ordkort.Api.Dtos;

// 明确响应字段，避免把 EF 导航属性和数据库实体直接暴露给前端。
public sealed record CardResponse(
    int Id, int DeckId, string Infinitive, string Present, string Past, string PastParticiple,
    string MeaningEn, string MeaningZh, string? Example, int FrequencyRank,
    double EaseFactor, int IntervalDays, int Repetitions, DateTimeOffset DueAt, DateTimeOffset CreatedAt,
    string? ExampleZh, string? Usage, string? Pronunciation, string? PronunciationText, string? AudioUrl)
{
    // 朗读文本交给后续前端的 SpeechSynthesis；音标不应直接作为朗读文本。
    public string PronunciationLanguage => "da-DK";
}
