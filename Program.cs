using System.Text.Json;
using DotNetEnv;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using myFirstDotnetProject.Agents;
using myFirstDotnetProject.Agents.Interfaces;
using myFirstDotnetProject.Data;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Orchestrator;
using myFirstDotnetProject.Orchestrator.Interfaces;
using myFirstDotnetProject.Services;
using myFirstDotnetProject.Services.HealthChecks;
using myFirstDotnetProject.Services.Interfaces;

// 若專案目錄存在 .env 檔案，啟動時自動載入為環境變數（已由 .gitignore 忽略）
Env.TraversePath().Load();

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("找不到資料庫連線字串 'ConnectionStrings:DefaultConnection'，請檢查組態設定或環境變數。");
}

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseNpgsql(connectionString);
    if (builder.Environment.IsDevelopment())
    {
        options.EnableDetailedErrors();
    }
});

// LLM 與 Multi-Agent 設定與服務註冊
builder.Services.Configure<LlmOptions>(builder.Configuration.GetSection(LlmOptions.SectionName));
builder.Services.AddSingleton<ILlmClientService, LlmClientService>();

builder.Services.AddScoped<IResearchHistoryService, ResearchHistoryService>();
builder.Services.AddScoped<IResearchAgent, ResearchAgent>();
builder.Services.AddScoped<IAnalysisAgent, AnalysisAgent>();
builder.Services.AddScoped<IReportAgent, ReportAgent>();
builder.Services.AddScoped<IResearchOrchestrator, ResearchOrchestrator>();

builder.Services.AddSingleton<IResearchTaskQueue, ResearchTaskQueue>();
builder.Services.AddHostedService<ResearchWorkerService>();

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>("postgresql")
    .AddCheck<LlmConfigurationHealthCheck>("llm");

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        var payload = new
        {
            status = report.Status.ToString(),
            timestamp = DateTimeOffset.UtcNow,
            checks = report.Entries.Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString(),
                durationMs = Math.Round(entry.Value.Duration.TotalMilliseconds, 2),
                description = entry.Value.Description
            })
        };

        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            WriteIndented = true
        }));
    }
});

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
