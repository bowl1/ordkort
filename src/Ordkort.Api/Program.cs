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
// 排程器没有可变状态，整个应用可共享一个实例；服务通过 IScheduler 使用它。
builder.Services.AddSingleton<IScheduler, Sm2Scheduler>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default")));

var app = builder.Build();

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
