using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Time.Testing;
using Ordkort.Api.Data;
using Ordkort.Api.Models;
using Ordkort.Api.Scheduling;
using Ordkort.Api.Services;
using Ordkort.Tests.Infrastructure;

namespace Ordkort.Tests.Services;

// 单独验证复习服务的协调逻辑：调用算法、保存词卡和日志、失败时回滚。
public sealed class ReviewServiceTests(PostgresFixture postgres)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero));

    // 每个测试都从干净的数据库开始；类级 fixture 只共享容器，不共享测试数据。
    public Task InitializeAsync() => postgres.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task SubmitAsync_SchedulerResult_UpdatesCardAndWritesLogWithOneSave()
    {
        var id = await SeedCardAsync();
        var expected = new ScheduleResult(3, 15, 2.36, time.GetUtcNow().AddDays(15));
        var scheduler = new RecordingScheduler(expected);
        var saves = new SaveCounter();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(postgres.ConnectionString).AddInterceptors(saves).Options;
        await using var db = new AppDbContext(options);
        var service = new ReviewService(db, scheduler, time);

        var response = await service.SubmitAsync(id, ReviewQuality.Hard, CancellationToken.None);

        Assert.NotNull(response);
        Assert.Equal(id, response.CardId);
        Assert.Equal(3, response.Repetitions);
        Assert.Equal(15, response.IntervalDays);
        Assert.Equal(2.36, response.EaseFactor, precision: 2);
        Assert.Equal(expected.DueAt, response.DueAt);
        // 替代算法只记录输入并返回固定结果，证明服务依赖接口，而非自行计算 SM-2。
        Assert.Equal(new CardState(2, 6, 2.5), scheduler.State);
        Assert.Equal(ReviewQuality.Hard, scheduler.Quality);
        Assert.Equal(time.GetUtcNow(), scheduler.Now);
        Assert.Equal(1, scheduler.Calls);
        Assert.Equal(1, saves.Count);

        // 用新 DbContext 重新读取，避免只检查尚未落库的内存对象。
        await using var verification = postgres.CreateContext();
        var card = await verification.Cards.SingleAsync();
        var log = await verification.ReviewLogs.SingleAsync();
        Assert.Equal(expected.Repetitions, card.Repetitions);
        Assert.Equal(expected.IntervalDays, card.IntervalDays);
        Assert.Equal(expected.EaseFactor, card.EaseFactor, precision: 2);
        Assert.Equal(expected.DueAt, card.DueAt);
        Assert.Equal(id, log.CardId);
        Assert.Equal(3, log.Quality);
        Assert.Equal(15, log.IntervalAfter);
        Assert.Equal(2.36, log.EaseAfter, precision: 2);
        Assert.Equal(time.GetUtcNow(), log.ReviewedAt);
        Assert.Equal(time.GetUtcNow(), log.CreatedAt);
    }

    [Fact]
    public async Task SubmitAsync_UnknownCard_ReturnsNullWithoutSchedulingOrSaving()
    {
        var scheduler = new RecordingScheduler(new ScheduleResult(1, 1, 2.5, time.GetUtcNow().AddDays(1)));
        var saves = new SaveCounter();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(postgres.ConnectionString).AddInterceptors(saves).Options;
        await using var db = new AppDbContext(options);
        var service = new ReviewService(db, scheduler, time);

        var result = await service.SubmitAsync(999, ReviewQuality.Good, CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(0, scheduler.Calls);
        Assert.Equal(0, saves.Count);
        Assert.Empty(await db.ReviewLogs.ToListAsync());
    }

    [Fact]
    public async Task SubmitAsync_LogSaveFails_RollsBackCardUpdate()
    {
        var id = await SeedCardAsync();
        await using var db = postgres.CreateContext();
        // 只在临时测试库加入约束，主动让日志插入失败，验证整次保存会回滚。
        await db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE \"ReviewLogs\" ADD CONSTRAINT \"RejectReviewForTest\" CHECK (\"Quality\" <> 4)");
        var service = new ReviewService(db, new Sm2Scheduler(), time);

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            service.SubmitAsync(id, ReviewQuality.Good, CancellationToken.None));

        await using var verification = postgres.CreateContext();
        var card = await verification.Cards.SingleAsync();
        Assert.Equal(2, card.Repetitions);
        Assert.Equal(6, card.IntervalDays);
        Assert.Equal(2.5, card.EaseFactor, precision: 2);
        Assert.Equal(time.GetUtcNow(), card.DueAt);
        Assert.Empty(await verification.ReviewLogs.ToListAsync());
    }

    private async Task<int> SeedCardAsync()
    {
        await using var db = postgres.CreateContext();
        var deck = new Deck { Name = "Test deck", CreatedAt = time.GetUtcNow() };
        db.Decks.Add(deck);
        await db.SaveChangesAsync();
        var card = Card.CreateNew(deck.Id, "gå", "går", "gik", "gået", "to walk", "走", 3, time.GetUtcNow());
        card.ApplySchedule(new ScheduleResult(2, 6, 2.5, time.GetUtcNow()));
        db.Cards.Add(card);
        await db.SaveChangesAsync();
        return card.Id;
    }

    // 测试替身：记录服务传来的参数并返回固定计划，将流程测试与算法测试分开。
    private sealed class RecordingScheduler(ScheduleResult result) : IScheduler
    {
        public CardState? State { get; private set; }
        public ReviewQuality Quality { get; private set; }
        public DateTimeOffset Now { get; private set; }
        public int Calls { get; private set; }

        public ScheduleResult Schedule(CardState state, ReviewQuality quality, DateTimeOffset now)
        {
            State = state;
            Quality = quality;
            Now = now;
            Calls++;
            return result;
        }
    }

    // EF 拦截器只统计保存次数，检查一次复习是否只提交一次数据库保存。
    private sealed class SaveCounter : SaveChangesInterceptor
    {
        public int Count { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Count++;
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
