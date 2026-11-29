using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Ordkort.Api.Data;

// 为已有词卡补空白学习内容，与首次创建词卡的 SeedData 分工不同。
public sealed class LearningContentEnricher(AppDbContext db, ILogger<LearningContentEnricher> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<int> EnrichAsync(Stream data, CancellationToken cancellationToken)
    {
        using var document = await JsonDocument.ParseAsync(data, cancellationToken: cancellationToken);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new JsonException("Learning content must be a JSON array.");

        // 先建立联合键索引，遍历词卡时可以直接查找对应的源条目。
        var entries = new Dictionary<(int Rank, string Infinitive), LearningEntry>();
        foreach (var element in document.RootElement.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var entry = element.Deserialize<LearningEntry>(JsonOptions);
                if (entry is null || entry.Rank <= 0 || string.IsNullOrWhiteSpace(entry.Infinitive)) continue;
                entries.TryAdd((entry.Rank, entry.Infinitive.Trim()), entry);
            }
            catch (JsonException)
            {
                logger.LogWarning("Skipped learning entry with invalid JSON field types.");
            }
        }

        var updated = 0;
        var cards = await db.Cards.ToListAsync(cancellationToken);
        foreach (var card in cards)
        {
            // 编号和不定式必须同时匹配，不能仅靠编号把内容补到另一张旧版词卡上。
            if (!entries.TryGetValue((card.FrequencyRank, card.Infinitive), out var entry)) continue;
            var before = (card.Example, card.ExampleZh, card.Usage, card.Pronunciation, card.PronunciationText, card.AudioUrl);
            // 旧版数据已有自定义中文时，也不能补入另一句丹麦语造成错配。
            if (string.IsNullOrWhiteSpace(card.ExampleZh) || card.ExampleZh == entry.ExampleZh?.Trim())
                card.Example = FillBlank(card.Example, entry.Example);
            // 中文翻译只能对应同一句例句，不能错配到旧数据里的其他例句上。
            if (card.Example == entry.Example?.Trim())
                card.ExampleZh = FillBlank(card.ExampleZh, entry.ExampleZh);
            card.Usage = FillBlank(card.Usage, entry.Usage);
            card.Pronunciation = FillBlank(card.Pronunciation, entry.Pronunciation);
            card.PronunciationText = FillBlank(card.PronunciationText, entry.PronunciationText);
            card.AudioUrl = FillBlank(card.AudioUrl, entry.AudioUrl);
            if (before != (card.Example, card.ExampleZh, card.Usage, card.Pronunciation, card.PronunciationText, card.AudioUrl)) updated++;
        }

        // 不修改词形、释义、创建时间或排程；没有变化时也不额外保存。
        if (updated > 0) await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Enriched learning content on {Count} existing cards.", updated);
        return updated;
    }

    // null、空字符串和纯空白都视为缺失；非空已有内容原样保留。
    private static string? FillBlank(string? current, string? incoming) =>
        string.IsNullOrWhiteSpace(current) && !string.IsNullOrWhiteSpace(incoming) ? incoming.Trim() : current;

    private sealed record LearningEntry(int Rank, string? Infinitive, string? Example,
        string? ExampleZh, string? Usage, string? Pronunciation, string? PronunciationText, string? AudioUrl);
}
