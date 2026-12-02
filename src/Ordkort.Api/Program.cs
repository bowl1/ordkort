using Microsoft.EntityFrameworkCore;
using Npgsql;
using Ordkort.Api.Data;
using Ordkort.Api.Endpoints;
using Ordkort.Api.Services;
using Ordkort.Api.Scheduling;
using Scalar.AspNetCore;

// 创建应用构建器，默认读取 appsettings.json、环境变量和命令行配置。
var builder = WebApplication.CreateBuilder(args);

// 注册接口文档和统一错误格式；注册服务后，框架才能注入这些依赖。
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
// 请求体或参数绑定失败时返回 400，避免在开发环境把它变成抛异常。
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
// Scoped 服务在每个请求作用域内共享实例，适合配合有状态的 DbContext。
builder.Services.AddScoped<DeckService>();
builder.Services.AddScoped<CardService>();
builder.Services.AddScoped<ReviewService>();
builder.Services.AddScoped<StatsService>();
builder.Services.AddScoped<SeedData>();
builder.Services.AddScoped<LearningContentEnricher>();
// 排程器没有可变状态，整个应用可共享一个实例；服务通过 IScheduler 使用它。
builder.Services.AddSingleton<IScheduler, Sm2Scheduler>();
// 生产环境读取系统时钟；测试可替换为 FakeTimeProvider，控制时间推进。
builder.Services.AddSingleton(TimeProvider.System);
// 共享连接池由 DI 释放；本地保留密码模式，云端可切换托管身份。
builder.Services.AddSingleton<NpgsqlDataSource>(services =>
    DatabaseConnection.Create(services.GetRequiredService<IConfiguration>()));
builder.Services.AddDbContext<AppDbContext>((services, options) =>
    options.UseNpgsql(services.GetRequiredService<NpgsqlDataSource>()));

// 开发只放行两个本机来源；生产只放行配置的单个前端来源，不使用通配符。
builder.Services.AddCors(options =>
{
    options.AddPolicy("ViteDevelopment", policy =>
        policy.WithOrigins("http://localhost:5173", "http://127.0.0.1:5173")
            .WithMethods("GET", "POST")
            .WithHeaders("Content-Type"));

    var origin = builder.Configuration["Cors:FrontendOrigin"];
    if (builder.Environment.IsProduction() && !string.IsNullOrWhiteSpace(origin))
    {
        options.AddPolicy("StaticWebApp", policy => policy.WithOrigins(origin)
            .WithMethods("GET", "POST").WithHeaders("Content-Type"));
    }
});

var app = builder.Build();

// 提前校验，避免在创建 CORS 服务失败后由宿主清理异常掩盖原始错误。
var origin = app.Configuration["Cors:FrontendOrigin"];
if (app.Environment.IsProduction() && !string.IsNullOrWhiteSpace(origin))
{
    // Origin 只能包含 HTTPS 主机和可选端口，不能包含路径、账号或通配符。
    if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
        origin.Contains('*') || !string.IsNullOrEmpty(uri.UserInfo) ||
        !string.Equals(origin, uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException("Cors:FrontendOrigin must be an exact HTTPS origin without a trailing slash.");
    }
}

// 启动前准备数据库：先应用迁移，再读取随应用发布的词表。
// 测试可关闭这段初始化，由 fixture 自行控制数据库内容。
if (app.Configuration.GetValue("SeedData:Enabled", true))
{
    // 启动阶段没有 HTTP 请求，手动创建作用域来获取并释放 DbContext 等依赖。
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

// 为尚无响应体的错误状态补充内容；配合 AddProblemDetails 输出统一错误格式。
app.UseStatusCodePages();

// 开发环境才暴露 OpenAPI 描述和 Scalar 交互文档页面。
if (app.Environment.IsDevelopment())
{
    // 开发策略不用于生产环境。
    app.UseCors("ViteDevelopment");
    app.MapOpenApi();
    app.MapScalarApiReference();
}

// 未配置前端来源时生产跨域保持关闭；不向预览站点或其他域名自动放行。
if (app.Environment.IsProduction() && !string.IsNullOrWhiteSpace(app.Configuration["Cors:FrontendOrigin"]))
{
    app.UseCors("StaticWebApp");
}

// 健康检查只确认应用能响应请求；业务路由按模块集中注册。
app.MapGet("/health", () => Results.Ok());
app.MapDeckEndpoints();
app.MapCardEndpoints();
app.MapReviewEndpoints();
app.MapStatsEndpoints();

// 启动请求处理，应用会持续运行直到收到停止信号。
app.Run();

// 公开入口类型，让 WebApplicationFactory<Program> 可以在测试中启动本应用。
public partial class Program;
