using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using myFirstDotnetProject.Agents;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Data;
using myFirstDotnetProject.Models.Entities;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Orchestrator;
using myFirstDotnetProject.Services;
using myFirstDotnetProject.Services.Analysis;
using myFirstDotnetProject.Services.DataSources.Interfaces;
using myFirstDotnetProject.Services.DataSources.Models;
using myFirstDotnetProject.Services.Interfaces;
using myFirstDotnetProject.Services.Reporting;
using Xunit;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace myFirstDotnetProject.Tests;

public class MultiAgentPipelineIntegrationTests
{
    private const string ClientId = "dddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd";

    private static AppDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new AppDbContext(options);
    }

    [Fact]
    public async Task FullMultiAgentPipeline_ShouldDeduplicateEvaluateCredibilityGenerateReportAndExportPdf()
    {
        await using var db = CreateInMemoryContext();
        var historyService = new ResearchHistoryService(db, NullLogger<ResearchHistoryService>.Instance);
        var session = await historyService.CreateSessionAsync("SAP S/4HANA Clean Core 轉型策略", ClientId);

        var collectors = new ISourceCollector[]
        {
            new FakeCollector(
                "SAP Help Portal",
                DataSourceType.SapOfficialDocs,
                [
                    new CollectedSourceDraft(
                        DataSourceType.SapOfficialDocs,
                        "SAP S/4HANA Clean Core Extensibility Guide",
                        "https://help.sap.com/docs/clean-core-guide",
                        DateTimeOffset.UtcNow.AddDays(-10),
                        SourceFetchStatus.Succeeded,
                        "SAP 官方文件詳細說明 Clean Core 原則、ABAP Cloud 與 SAP BTP Side-by-Side 擴充模型，協助企業降低升級風險。"),
                    new CollectedSourceDraft(
                        DataSourceType.SapOfficialWebsite,
                        "SAP BTP Clean Core Overview",
                        "https://www.sap.com/products/technology-platform/clean-core.html",
                        DateTimeOffset.UtcNow.AddDays(-20),
                        SourceFetchStatus.Succeeded,
                        "SAP 官網介紹 S/4HANA Cloud 與 BTP 整合藍圖及 RISE with SAP 升級最佳實務。")
                ]),
            new FakeCollector(
                "SAP Community & News",
                DataSourceType.SapCommunity,
                [
                    // 與第一筆高度相似標題，驗證去重機制（AC05）
                    new CollectedSourceDraft(
                        DataSourceType.TechNews,
                        "SAP S/4HANA Clean Core Extensibility Guide - TechNews",
                        "https://news.example.com/sap-clean-core-repost",
                        DateTimeOffset.UtcNow.AddDays(-9),
                        SourceFetchStatus.Succeeded,
                        "轉載整理 SAP S/4HANA Clean Core 原則、ABAP Cloud 與 SAP BTP Side-by-Side 擴充模型。"),
                    new CollectedSourceDraft(
                        DataSourceType.SapCommunity,
                        "Migrating Classic ABAP to ABAP Cloud on S/4HANA",
                        "https://community.sap.com/t5/technology-blogs/clean-core-abap-cloud/ba-p/123456",
                        DateTimeOffset.UtcNow.AddDays(-30),
                        SourceFetchStatus.Succeeded,
                        "SAP Community 技術顧問分享實務轉型步驟、ATC 檢查清單與客戶導入經驗。")
                ]),
            new FakeCollector(
                "Unknown Forum",
                DataSourceType.Other,
                [
                    new CollectedSourceDraft(
                        DataSourceType.Other,
                        "Anonymous note on SAP upgrade tips",
                        "http://forum.random-blog.example/thread/999",
                        null,
                        SourceFetchStatus.Succeeded,
                        "簡短討論。")
                ])
        };

        var orchestrator = CreateFullOrchestrator(db, collectors, new PipelineFakeLlmClient());
        await orchestrator.ExecuteAsync(session.Id);

        var detail = await historyService.GetSessionDetailAsync(session.Id, ClientId);
        Assert.NotNull(detail);
        Assert.Equal(ResearchStatus.Completed, detail.Status);
        Assert.Equal(ResearchStage.Completed, detail.CurrentStage);
        Assert.Equal(100, detail.ProgressPercentage);
        Assert.Null(detail.ErrorMessage);

        // AC03 / AC05：已蒐集多筆來源並正確標記重複資料
        Assert.Equal(5, detail.Sources.Count);
        Assert.Contains(detail.Sources, s => s.IsDuplicate);
        Assert.Contains(detail.Sources, s => !s.IsDuplicate);

        // AC06：高、中、低三級可信度皆可正確產出
        var credibilities = detail.Sources.Select(s => s.Credibility).ToHashSet();
        Assert.Contains(CredibilityLevel.High, credibilities);
        Assert.Contains(CredibilityLevel.Medium, credibilities);
        Assert.Contains(CredibilityLevel.Low, credibilities);

        // AC07 / AC08：報告包含動態章節、行內引用與資料來源引用表格
        Assert.False(string.IsNullOrWhiteSpace(detail.ReportMarkdown));
        Assert.Contains("SAP S/4HANA Clean Core", detail.ReportMarkdown);
        Assert.Contains("## 資料來源引用", detail.ReportMarkdown);
        Assert.Contains("https://help.sap.com/docs/clean-core-guide", detail.ReportMarkdown);

        // 安全 HTML 渲染驗證（阻擋 XSS）
        var renderer = new MarkdownReportRenderer();
        detail.ReportHtml = renderer.RenderToHtml(detail.ReportMarkdown);
        Assert.Contains("<table", detail.ReportHtml);
        Assert.DoesNotContain("<script>", detail.ReportHtml, StringComparison.OrdinalIgnoreCase);

        // AC09：真實 QuestPDF 匯出
        var pdfExporter = new QuestPdfReportExporter(
            OptionsFactory.Create(new ReportOptions()),
            NullLogger<QuestPdfReportExporter>.Instance);
        var pdf = pdfExporter.Export(detail);
        Assert.Equal("application/pdf", pdf.ContentType);
        Assert.EndsWith(".pdf", pdf.FileName, StringComparison.OrdinalIgnoreCase);
        Assert.True(pdf.Content.Length > 1024);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdf.Content, 0, 5));
    }

    [Fact]
    public async Task FullMultiAgentPipeline_WhenSomeCollectorsFail_ShouldPartiallyCompleteAndStillExportPdf()
    {
        await using var db = CreateInMemoryContext();
        var historyService = new ResearchHistoryService(db, NullLogger<ResearchHistoryService>.Instance);
        var session = await historyService.CreateSessionAsync("SAP BTP 與 Joule 整合", ClientId);

        var collectors = new ISourceCollector[]
        {
            new FakeCollector(
                "SAP Help Portal",
                DataSourceType.SapOfficialDocs,
                [
                    new CollectedSourceDraft(
                        DataSourceType.SapOfficialDocs,
                        "SAP Joule on SAP BTP Official Documentation",
                        "https://help.sap.com/docs/joule-btp",
                        DateTimeOffset.UtcNow.AddDays(-5),
                        SourceFetchStatus.Succeeded,
                        "SAP 官方文件介紹 Joule 生成式 AI 助理如何與 SAP BTP 及 S/4HANA 整合。")
                ]),
            new FailingCollector("YouTube", DataSourceType.YouTube, "YouTube API 配額已用盡"),
            new ThrowingCollector("Google News RSS", DataSourceType.TechNews)
        };

        var orchestrator = CreateFullOrchestrator(db, collectors, new PipelineFakeLlmClient());
        await orchestrator.ExecuteAsync(session.Id);

        var detail = await historyService.GetSessionDetailAsync(session.Id, ClientId);
        Assert.NotNull(detail);
        Assert.Equal(ResearchStatus.PartiallyCompleted, detail.Status);
        Assert.Equal(ResearchStage.Completed, detail.CurrentStage);
        Assert.Equal(100, detail.ProgressPercentage);
        Assert.Contains("YouTube", detail.ErrorMessage);
        Assert.Contains("Google News RSS", detail.ErrorMessage);
        Assert.False(string.IsNullOrWhiteSpace(detail.ReportMarkdown));

        var pdfExporter = new QuestPdfReportExporter(
            OptionsFactory.Create(new ReportOptions()),
            NullLogger<QuestPdfReportExporter>.Instance);
        var pdf = pdfExporter.Export(detail);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdf.Content, 0, 5));
    }

    private static ResearchOrchestrator CreateFullOrchestrator(
        AppDbContext db,
        IEnumerable<ISourceCollector> collectors,
        ILlmClientService llmClient)
    {
        var dataSourceOptions = OptionsFactory.Create(new ResearchDataSourcesOptions
        {
            MaxResultsPerSource = 5,
            MaxTotalSources = 18
        });
        var analysisOptions = OptionsFactory.Create(new AnalysisOptions());
        var reportOptions = OptionsFactory.Create(new ReportOptions());

        var researchAgent = new ResearchAgent(
            collectors,
            dataSourceOptions,
            NullLogger<ResearchAgent>.Instance);

        var analysisAgent = new AnalysisAgent(
            llmClient,
            new CredibilityEvaluator(analysisOptions),
            new SourceDeduplicator(analysisOptions),
            analysisOptions,
            NullLogger<AnalysisAgent>.Instance);

        var reportAgent = new ReportAgent(
            llmClient,
            new ReportMarkdownPostProcessor(),
            reportOptions,
            NullLogger<ReportAgent>.Instance);

        return new ResearchOrchestrator(
            db,
            llmClient,
            researchAgent,
            analysisAgent,
            reportAgent,
            NullLogger<ResearchOrchestrator>.Instance);
    }

    private sealed class FakeCollector : ISourceCollector
    {
        private readonly IReadOnlyList<CollectedSourceDraft> _items;

        public FakeCollector(string name, DataSourceType type, IReadOnlyList<CollectedSourceDraft> items)
        {
            Name = name;
            PrimarySourceType = type;
            _items = items;
        }

        public string Name { get; }
        public DataSourceType PrimarySourceType { get; }
        public bool IsEnabled => true;

        public Task<SourceCollectionBatch> CollectAsync(SourceSearchRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(new SourceCollectionBatch(Name, PrimarySourceType, true, _items));
    }

    private sealed class FailingCollector : ISourceCollector
    {
        private readonly string _error;

        public FailingCollector(string name, DataSourceType type, string error)
        {
            Name = name;
            PrimarySourceType = type;
            _error = error;
        }

        public string Name { get; }
        public DataSourceType PrimarySourceType { get; }
        public bool IsEnabled => true;

        public Task<SourceCollectionBatch> CollectAsync(SourceSearchRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(new SourceCollectionBatch(Name, PrimarySourceType, false, [], _error));
    }

    private sealed class ThrowingCollector : ISourceCollector
    {
        public ThrowingCollector(string name, DataSourceType type)
        {
            Name = name;
            PrimarySourceType = type;
        }

        public string Name { get; }
        public DataSourceType PrimarySourceType { get; }
        public bool IsEnabled => true;

        public Task<SourceCollectionBatch> CollectAsync(SourceSearchRequest request, CancellationToken cancellationToken = default) =>
            throw new HttpRequestException("Simulated upstream timeout.");
    }

    private sealed class PipelineFakeLlmClient : ILlmClientService
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public bool IsConfigured => true;
        public string ProviderName => "FakePipeline";
        public string ModelName => "fake-sap-model";

        public Task<string> CompleteAsync(
            string systemPrompt,
            string userPrompt,
            LlmRequestOptions? requestOptions = null,
            CancellationToken cancellationToken = default)
        {
            var markdown = """
                # SAP S/4HANA Clean Core 轉型策略研究報告

                ## 執行摘要
                SAP S/4HANA Clean Core 透過標準化核心與 Side-by-Side 擴充降低企業升級成本 [1][2]。

                ## 近期發展動態
                SAP 持續強化 ABAP Cloud 與 SAP BTP 擴充能力 [1]，社群亦提出完整導入檢查清單 [3]。

                ## 技術架構與核心分析
                透過 3-Tier Extensibility Model 將客製化邏輯與核心解耦 [1]。<script>alert('xss')</script>

                ## 技術與方案比較
                | 擴充模式 | 升級影響 | 適用場景 |
                | :--- | :--- | :--- |
                | In-App Key User | 低 | 欄位與簡易邏輯 [1] |
                | Side-by-Side (BTP) | 極低 | 跨系統整合與 AI 應用 [2] |

                ## 發展趨勢與建議
                建議企業盤點既有 Z 程式並分階段導入 Clean Core 治理 [1][3]。
                """;
            return Task.FromResult(markdown);
        }

        public Task<T> CompleteJsonAsync<T>(
            string systemPrompt,
            string userPrompt,
            LlmRequestOptions? requestOptions = null,
            CancellationToken cancellationToken = default)
        {
            string json;
            if (systemPrompt.Contains("Orchestrator Planner", StringComparison.Ordinal))
            {
                json = """
                    {
                      "normalizedTopic": "SAP S/4HANA Clean Core 轉型策略",
                      "researchObjective": "分析 SAP S/4HANA Clean Core 的核心原則、技術比較與轉型趨勢",
                      "subQuestions": ["Clean Core 的三層擴充模型為何？", "企業導入步驟為何？"],
                      "searchKeywords": ["SAP S/4HANA Clean Core", "ABAP Cloud", "SAP BTP"],
                      "recommendedSections": ["執行摘要", "近期發展動態", "技術架構與核心分析", "技術與方案比較", "發展趨勢與建議", "資料來源引用"]
                    }
                    """;
            }
            else if (systemPrompt.Contains("階段 A", StringComparison.Ordinal))
            {
                json = """
                    {
                      "sourceAssessments": [
                        { "sourceIndex": 0, "credibility": "High", "isDuplicate": false, "duplicateOfIndex": null, "summary": "SAP 官方 Clean Core 與 ABAP Cloud 擴充指南。" },
                        { "sourceIndex": 1, "credibility": "High", "isDuplicate": false, "duplicateOfIndex": null, "summary": "SAP 官網介紹 BTP Clean Core 藍圖與 RISE with SAP。" },
                        { "sourceIndex": 2, "credibility": "Medium", "isDuplicate": true, "duplicateOfIndex": 0, "summary": "新聞媒體轉載之 Clean Core 指南摘要。" },
                        { "sourceIndex": 3, "credibility": "Medium", "isDuplicate": false, "duplicateOfIndex": null, "summary": "SAP Community 分享經典 ABAP 遷移至 ABAP Cloud 的實務經驗。" },
                        { "sourceIndex": 4, "credibility": "Low", "isDuplicate": false, "duplicateOfIndex": null, "summary": "匿名論壇關於升級技巧的簡短討論。" }
                      ]
                    }
                    """;
            }
            else
            {
                json = """
                    {
                      "executiveSummary": "SAP S/4HANA Clean Core 是現代 ERP 升級治理核心策略 [1][2]。",
                      "recentDevelopments": "SAP 近期強化 ABAP Cloud 與 BTP 整合工具鏈 [1][3]。",
                      "keyFindings": [
                        "官方建議優先採用 In-App 與 Side-by-Side 擴充 [1]",
                        "社群實務強調以 ATC 靜態檢查推動遷移 [3]"
                      ],
                      "technicalAnalysis": "Clean Core 強調零核心修改與標準 API 整合 [1][2]。",
                      "technicalComparison": "In-App 適合輕量客製，BTP Side-by-Side 適合獨立微服務與 AI 擴充 [1][2]。",
                      "trendAnalysis": "未來將與 SAP Joule 及生成式 AI 深度整合 [2]。"
                    }
                    """;
            }

            var result = JsonSerializer.Deserialize<T>(json, JsonOptions)!;
            return Task.FromResult(result);
        }
    }
}
