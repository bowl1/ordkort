using Ordkort.Api.Scheduling;

namespace Ordkort.Api.Models;

// 词卡同时保存词汇内容和复习状态；排程只能通过专用方法修改。
public sealed class Card : Entity
{
    // 留给 EF Core 从数据库构造实体；业务代码统一通过 CreateNew 创建。
    private Card() { }

    public int DeckId { get; private set; }
    // null! 告诉编译器由 EF 负责关联；查询时仍需显式加载导航属性。
    public Deck Deck { get; private set; } = null!;
    public string Infinitive { get; set; } = string.Empty;
    public string Present { get; set; } = string.Empty;
    public string Past { get; set; } = string.Empty;
    public string PastParticiple { get; set; } = string.Empty;
    public string MeaningEn { get; set; } = string.Empty;
    public string MeaningZh { get; set; } = string.Empty;
    public string? Example { get; set; }
    // 学习提示允许为空，旧词卡可在迁移后逐步补齐，不影响排程字段。
    public string? ExampleZh { get; set; }
    public string? Usage { get; set; }
    public string? Pronunciation { get; set; }
    public string? PronunciationText { get; set; }
    public string? AudioUrl { get; set; }
    // 沿用既有字段名以兼容 API；本词表存的是 PDF 顺序编号，不是真实词频。
    public int FrequencyRank { get; set; }
    // 系数决定间隔增长速度；次数、间隔和到期时间共同组成当前复习状态。
    public double EaseFactor { get; private set; }
    public int IntervalDays { get; private set; }
    public int Repetitions { get; private set; }
    public DateTimeOffset DueAt { get; private set; }
    public ICollection<ReviewLog> ReviewLogs { get; } = new List<ReviewLog>();

    // 调用方传入时间，避免实体依赖系统时钟；恰好到期时也应该可以复习。
    public bool IsDue(DateTimeOffset now) => DueAt <= now;

    // 排程字段仍是 private set，只通过这个入口一起更新，避免外部只改其中一部分。
    // 此处只应用算法结果，不重复计算，也不负责保存到数据库。
    public void ApplySchedule(ScheduleResult result)
    {
        EaseFactor = result.EaseFactor;
        IntervalDays = result.IntervalDays;
        Repetitions = result.Repetitions;
        DueAt = result.DueAt;
    }

    // 统一新卡默认值：首次即可复习，避免不同入口创建出不一致的初始状态。
    public static Card CreateNew(
        int deckId, string infinitive, string present, string past, string pastParticiple,
        string meaningEn, string meaningZh, int frequencyRank, DateTimeOffset importedAt,
        string? example = null, string? exampleZh = null, string? usage = null,
        string? pronunciation = null, string? pronunciationText = null, string? audioUrl = null) => new()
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
            ExampleZh = exampleZh,
            Usage = usage,
            Pronunciation = pronunciation,
            PronunciationText = pronunciationText,
            AudioUrl = audioUrl,
            EaseFactor = 2.5,
            IntervalDays = 0,
            Repetitions = 0,
            DueAt = importedAt.ToUniversalTime(),
            CreatedAt = importedAt.ToUniversalTime()
        };
}
