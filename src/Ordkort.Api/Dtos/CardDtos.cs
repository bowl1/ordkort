namespace Ordkort.Api.Dtos;

// 编辑请求只包含词汇内容，不允许客户端直接设置复习进度或移动卡组。
// FrequencyRank 沿用现有 API 字段名，在当前 PDF 数据中表示词表顺序。
public sealed record SaveCardRequest(
    string? Infinitive, string? Present, string? Past, string? PastParticiple,
    string? MeaningEn, string? MeaningZh, int FrequencyRank, string? Example = null,
    string? ExampleZh = null, string? Usage = null, string? Pronunciation = null,
    string? PronunciationText = null, string? AudioUrl = null);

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
