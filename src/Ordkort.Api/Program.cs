using Microsoft.EntityFrameworkCore;
using Ordkort.Api.Data;
using Ordkort.Api.Endpoints;
using Ordkort.Api.Services;
using Ordkort.Api.Scheduling;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.AddScoped<DeckService>();
builder.Services.AddScoped<CardService>();
builder.Services.AddScoped<ReviewService>();
builder.Services.AddScoped<SeedData>();
builder.Services.AddScoped<LearningContentEnricher>();
// 排程器没有可变状态，整个应用可共享一个实例；服务通过 IScheduler 使用它。
builder.Services.AddSingleton<IScheduler, Sm2Scheduler>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default")));

var app = builder.Build();

// 启动前准备数据库：先应用迁移，再读取随应用发布的词表。
// 测试可关闭这段初始化，由 fixture 自行控制数据库内容。
if (app.Configuration.GetValue("SeedData:Enabled", true))
{
    await using var scope = app.Services.CreateAsyncScope();
    var cancellationToken = app.Lifetime.ApplicationStopping;
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync(cancellationToken);
    await using var data = File.OpenRead(Path.Combine(app.Environment.ContentRootPath, "Data", "verbs.json"));
    await scope.ServiceProvider.GetRequiredService<SeedData>().ImportAsync(data, cancellationToken);
    // 已有卡组不重新导入词卡，但允许为匹配词条补上空白学习提示。
    data.Position = 0;
    await scope.ServiceProvider.GetRequiredService<LearningContentEnricher>().EnrichAsync(data, cancellationToken);
}

app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapGet("/health", () => Results.Ok());
app.MapDeckEndpoints();
app.MapCardEndpoints();
app.MapReviewEndpoints();

app.Run();

// WebApplicationFactory uses this entry point to start the API in tests.
public partial class Program;
