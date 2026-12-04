using System.Net;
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
using myFirstDotnetProject.Services.Analysis;
using myFirstDotnetProject.Services.Analysis.Interfaces;
using myFirstDotnetProject.Services.DataSources.Collectors;
using myFirstDotnetProject.Services.DataSources.Interfaces;
using myFirstDotnetProject.Services.DataSources.WebSearch;
using myFirstDotnetProject.Services.HealthChecks;
using myFirstDotnetProject.Services.Identity;
using myFirstDotnetProject.Services.Identity.Interfaces;
using myFirstDotnetProject.Services.Interfaces;
using myFirstDotnetProject.Services.Reporting;
using myFirstDotnetProject.Services.Reporting.Interfaces;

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
    options.UseNpgsql(connectionString, npgsql =>
    {
        npgsql.EnableRetryOnFailure(
            maxRetryCount: 5,
            maxRetryDelay: TimeSpan.FromSeconds(5),
            errorCodesToAdd: null);
    });
    if (builder.Environment.IsDevelopment())
    {
        options.EnableDetailedErrors();
    }
});

// LLM 與 Multi-Agent 設定與服務註冊
builder.Services.Configure<LlmOptions>(builder.Configuration.GetSection(LlmOptions.SectionName));
builder.Services.AddSingleton<ILlmClientService, LlmClientService>();

// Phase 4 資料來源蒐集設定與具韌性之 HttpClient / Collector 註冊
builder.Services.Configure<ResearchDataSourcesOptions>(
    builder.Configuration.GetSection(ResearchDataSourcesOptions.SectionName));
var dataSourcesConfig = builder.Configuration
    .GetSection(ResearchDataSourcesOptions.SectionName)
    .Get<ResearchDataSourcesOptions>() ?? new ResearchDataSourcesOptions();

var httpTimeoutSeconds = Math.Clamp(dataSourcesConfig.HttpTimeoutSeconds, 5, 60);
var httpUserAgent = string.IsNullOrWhiteSpace(dataSourcesConfig.UserAgent)
    ? "SAPIntelligenceHub/1.0"
    : dataSourcesConfig.UserAgent;

void RegisterDataSourceHttpClient(string clientName)
{
    builder.Services.AddHttpClient(clientName, client =>
    {
        client.Timeout = TimeSpan.FromSeconds(httpTimeoutSeconds);
        client.DefaultRequestHeaders.UserAgent.ParseAdd(httpUserAgent);
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AutomaticDecompression = DecompressionMethods.All
    })
    .AddStandardResilienceHandler(options =>
    {
        options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(httpTimeoutSeconds);
        options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(httpTimeoutSeconds * 2 + 5);
        options.Retry.MaxRetryAttempts = 2;
        options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(Math.Max(httpTimeoutSeconds * 2 + 5, 30));
    });
}

RegisterDataSourceHttpClient(SapHelpPortalCollector.HttpClientName);
RegisterDataSourceHttpClient(SapRssSourceCollector.HttpClientName);
RegisterDataSourceHttpClient(StackOverflowSourceCollector.HttpClientName);
RegisterDataSourceHttpClient(YouTubeSourceCollector.HttpClientName);
RegisterDataSourceHttpClient(TavilyWebSearchClient.HttpClientName);

builder.Services.AddSingleton<IWebSearchClient, TavilyWebSearchClient>();

builder.Services.AddScoped<ISourceCollector, SapHelpPortalCollector>();
builder.Services.AddScoped<ISourceCollector, SapRssSourceCollector>();
builder.Services.AddScoped<ISourceCollector, StackOverflowSourceCollector>();
builder.Services.AddScoped<ISourceCollector, GoogleNewsRssCollector>();
builder.Services.AddScoped<ISourceCollector, YouTubeSourceCollector>();
builder.Services.AddScoped<ISourceCollector, WebSearchSourceCollector>();

// Phase 5 Analysis Agent 確定性規則評估與分析組態
builder.Services.Configure<AnalysisOptions>(
    builder.Configuration.GetSection(AnalysisOptions.SectionName));
builder.Services.AddSingleton<ICredibilityEvaluator, CredibilityEvaluator>();
builder.Services.AddSingleton<ISourceDeduplicator, SourceDeduplicator>();

// Phase 6 Report Agent 強化、Markdown 安全渲染與 QuestPDF 匯出組態
builder.Services.Configure<ReportOptions>(
    builder.Configuration.GetSection(ReportOptions.SectionName));
builder.Services.AddSingleton<IReportMarkdownPostProcessor, ReportMarkdownPostProcessor>();
builder.Services.AddSingleton<IMarkdownReportRenderer, MarkdownReportRenderer>();
builder.Services.AddSingleton<IReportPdfExporter, QuestPdfReportExporter>();

// Phase 7 匿名瀏覽器識別與歷史紀錄隔離組態
builder.Services.AddHttpContextAccessor();
builder.Services.Configure<ClientIdentityOptions>(
    builder.Configuration.GetSection(ClientIdentityOptions.SectionName));
builder.Services.AddScoped<IClientIdentityService, ClientIdentityService>();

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

// 若啟用容器／部署環境自動套用 Migration（預設關閉，不影響本機開發與離線測試）
if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (dbContext.Database.IsRelational())
    {
        var startupLogger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("StartupMigration");
        const int maxAttempts = 5;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                startupLogger.LogInformation("正在自動套用 EF Core 資料庫 Migration（第 {Attempt}/{MaxAttempts} 次）...", attempt, maxAttempts);
                await dbContext.Database.MigrateAsync();
                startupLogger.LogInformation("EF Core 資料庫 Migration 套用完成。");
                break;
            }
            catch (Exception ex) when (attempt < maxAttempts)
            {
                startupLogger.LogWarning(ex, "資料庫尚未完全就緒，將於 2 秒後重試套用 Migration（第 {Attempt}/{MaxAttempts} 次）。", attempt, maxAttempts);
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
    }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

if (!app.Configuration.GetValue<bool>("DisableHttpsRedirection"))
{
    app.UseHttpsRedirection();
}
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

public partial class Program;
