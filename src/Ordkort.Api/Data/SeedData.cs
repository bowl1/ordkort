using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Ordkort.Api.Models;

namespace Ordkort.Api.Data;

// 负责首次导入：校验 JSON、按编号分组，并一次性保存卡组和新卡。
public sealed class SeedData(AppDbContext db, TimeProvider timeProvider, ILogger<SeedData> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<int> ImportAsync(Stream data, CancellationToken cancellationToken)
    {
        // 只初始化空应用：已有卡组时不补词、不覆盖用户数据和复习进度。
        if (await db.Decks.AnyAsync(cancellationToken))
        {
            logger.LogInformation("Decks already exist; vocabulary import skipped.");
            return 0;
        }

        using var document = await JsonDocument.ParseAsync(data, cancellationToken: cancellationToken);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new JsonException("Vocabulary data must be a JSON array.");

        var valid = new List<SeedVerb>();
        var ranks = new HashSet<int>();
        var infinitives = new HashSet<string>(StringComparer.Ordinal);
        var position = 0;
        foreach (var element in document.RootElement.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            position++;
            SeedVerb? verb;
            try
            {
                // 每条单独反序列化：某一条类型错误，不应阻止其他有效条目导入。
                verb = element.Deserialize<SeedVerb>(JsonOptions);
            }
            catch (JsonException)
            {
                logger.LogWarning("Skipped vocabulary entry {Position}: invalid JSON field types.", position);
                continue;
            }

            if (!IsValid(verb))
            {
                logger.LogWarning("Skipped vocabulary entry {Position}: missing fields or invalid rank.", position);
                continue;
            }

            var infinitive = verb!.Infinitive!.Trim();
            // 在整份输入中判重，避免同一词条跨卡组重复；无效条目不占用编号。
            if (ranks.Contains(verb.Rank) || infinitives.Contains(infinitive))
            {
                logger.LogWarning("Skipped vocabulary entry {Position}: duplicate rank or infinitive.", position);
                continue;
            }
            ranks.Add(verb.Rank);
            infinitives.Add(infinitive);
            valid.Add(verb);
        }

        // rank 是 PDF 的顺序编号，不是真实词频。先排序，再按固定的百位区间分组。
        var now = timeProvider.GetUtcNow();
        foreach (var group in valid.OrderBy(v => v.Rank).GroupBy(v => (v.Rank - 1L) / 100))
        {
            var start = group.Key * 100 + 1;
            var deck = new Deck { Name = $"Common verbs {start}–{start + 99}", CreatedAt = now };
            foreach (var verb in group)
            {
                // 卡组此时还没有数据库 id。加入导航集合后，EF 会在保存时关联生成的主键。
                deck.Cards.Add(Card.CreateNew(0,
                    verb.Infinitive!.Trim(), verb.Present!.Trim(), verb.Past!.Trim(),
                    verb.PastParticiple!.Trim(), verb.En!.Trim(), verb.Zh!.Trim(), verb.Rank, now,
                    verb.Example?.Trim(), verb.ExampleZh?.Trim(), verb.Usage?.Trim(),
                    verb.Pronunciation?.Trim(), verb.PronunciationText?.Trim(), verb.AudioUrl?.Trim()));
            }
            db.Decks.Add(deck);
        }

        // 一次保存卡组及词卡，避免半途失败后留下空卡组，导致下次启动跳过导入。
        if (valid.Count > 0) await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Imported {Count} vocabulary entries.", valid.Count);
        return valid.Count;
    }

    private static bool IsValid(SeedVerb? verb) => verb is not null && verb.Rank > 0 &&
        !string.IsNullOrWhiteSpace(verb.Infinitive) && !string.IsNullOrWhiteSpace(verb.Present) &&
        !string.IsNullOrWhiteSpace(verb.Past) && !string.IsNullOrWhiteSpace(verb.PastParticiple) &&
        !string.IsNullOrWhiteSpace(verb.En) && !string.IsNullOrWhiteSpace(verb.Zh);

    private sealed record SeedVerb(int Rank, string? Infinitive, string? Present, string? Past,
        string? PastParticiple, string? En, string? Zh, string? Example = null, string? ExampleZh = null,
        string? Usage = null, string? Pronunciation = null, string? PronunciationText = null, string? AudioUrl = null);
}
