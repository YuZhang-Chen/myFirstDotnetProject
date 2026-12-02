using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using myFirstDotnetProject.Agents;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.Interfaces;
using myFirstDotnetProject.Services.Reporting;
using Xunit;

namespace myFirstDotnetProject.Tests;

public class ReportAgentTests
{
    private static ResearchPlan CreatePlan() => new(
        OriginalTopic: "SAP S/4HANA Clean Core",
        NormalizedTopic: "SAP S/4HANA Clean Core",
        ResearchObjective: "評估 Clean Core 策略與 BTP 擴充實踐",
        SubQuestions: ["Clean Core 核心原則為何？", "ABAP Cloud 與 Side-by-Side 如何選擇？"],
        SearchKeywords: ["SAP Clean Core", "S/4HANA", "BTP"],
        RecommendedSections: ["執行摘要", "最新發展動態", "技術架構與核心分析", "方案比較", "趨勢與建議"]);

    [Fact]
    public async Task GenerateReportAsync_ShouldFilterDuplicatesAndFailuresSortByCredibilityAndIncludeAllAnalysisSections()
    {
        var llm = new CapturingLlmClientService("""
            # SAP S/4HANA Clean Core 研究報告

            ## 執行摘要
            Clean Core 是維持 S/4HANA 可升級性的核心策略 [1]。

            ## 技術分析
            結合 ABAP Cloud 與 SAP BTP 達成低耦合擴充 [1][2]。
            """);

        var options = Microsoft.Extensions.Options.Options.Create(new ReportOptions
        {
            Temperature = 0.3f,
            MaxOutputTokens = 4096,
            MaxSourcesInPrompt = 2,
            AppendDeterministicReferencesSection = true
        });

        var agent = new ReportAgent(
            llm,
            new ReportMarkdownPostProcessor(),
            options,
            NullLogger<ReportAgent>.Instance);

        var sources = new List<AnalyzedSourceItem>
        {
            // 低可信度
            new(
                new CollectedSourceDraft(DataSourceType.TechForum, "論壇討論", "https://forum.example.com/1", DateTimeOffset.UtcNow.AddDays(-1), SourceFetchStatus.Succeeded, "s"),
                CredibilityLevel.Low, false, "論壇摘要", "社群意見"),
            // 高可信度（應排第一）
            new(
                new CollectedSourceDraft(DataSourceType.SapOfficialDocs, "SAP 官方 Clean Core 文件", "https://help.sap.com/clean-core", DateTimeOffset.UtcNow.AddDays(-5), SourceFetchStatus.Succeeded, "s"),
                CredibilityLevel.High, false, "官方權威摘要", "SAP 官方網域"),
            // 中可信度（應排第二）
            new(
                new CollectedSourceDraft(DataSourceType.SapCommunity, "SAP Community 實戰", "https://community.sap.com/clean-core", DateTimeOffset.UtcNow.AddDays(-2), SourceFetchStatus.Succeeded, "s"),
                CredibilityLevel.Medium, false, "實務經驗摘要", "社群官方站點"),
            // 重複來源（應被排除）
            new(
                new CollectedSourceDraft(DataSourceType.TechNews, "重複轉載新聞", "https://news.example.com/dup", DateTimeOffset.UtcNow, SourceFetchStatus.Succeeded, "s"),
                CredibilityLevel.High, true, "重複摘要"),
            // 抓取失敗來源（應被排除）
            new(
                new CollectedSourceDraft(DataSourceType.YouTube, "失敗影片", "https://youtube.com/watch?v=fail", DateTimeOffset.UtcNow, SourceFetchStatus.Failed, "s"),
                CredibilityLevel.High, false, "失敗摘要")
        };

        var analysis = new AnalysisResult(
            AnalyzedSources: sources,
            ExecutiveSummary: "執行摘要測試內容",
            KeyFindings: ["發現一：3-Tier 擴充模型"],
            TechnicalAnalysis: "技術分析測試內容",
            TechnicalComparison: "技術比較測試內容",
            TrendAnalysis: "趨勢分析測試內容",
            RecentDevelopments: "近期動態測試內容");

        var result = await agent.GenerateReportAsync(CreatePlan(), analysis);

        Assert.NotNull(llm.CapturedUserPrompt);
        Assert.Contains("近期動態測試內容", llm.CapturedUserPrompt);
        Assert.Contains("技術分析測試內容", llm.CapturedUserPrompt);
        Assert.Contains("技術比較測試內容", llm.CapturedUserPrompt);
        Assert.Contains("趨勢分析測試內容", llm.CapturedUserPrompt);
        Assert.Contains("[1] SAP 官方 Clean Core 文件", llm.CapturedUserPrompt);
        Assert.Contains("[2] SAP Community 實戰", llm.CapturedUserPrompt);
        Assert.DoesNotContain("重複轉載新聞", llm.CapturedUserPrompt);
        Assert.DoesNotContain("失敗影片", llm.CapturedUserPrompt);
        // 受 MaxSourcesInPrompt = 2 限制，低可信度來源不應入列
        Assert.DoesNotContain("論壇討論", llm.CapturedUserPrompt);

        Assert.Equal(0.3f, llm.CapturedOptions?.Temperature);
        Assert.Equal(4096, llm.CapturedOptions?.MaxOutputTokens);
        Assert.Contains("## 資料來源引用", result.ReportMarkdown);
        Assert.Contains("https://help.sap.com/clean-core", result.ReportMarkdown);
        Assert.Contains("https://community.sap.com/clean-core", result.ReportMarkdown);
        Assert.Contains("資料來源引用", result.SectionTitles);
    }

    [Fact]
    public async Task GenerateReportAsync_WhenNoValidSources_ShouldStillProduceSafeReport()
    {
        var llm = new CapturingLlmClientService("## 執行摘要\n資料不足，僅提供一般背景說明。");
        var options = Microsoft.Extensions.Options.Options.Create(new ReportOptions());
        var agent = new ReportAgent(
            llm,
            new ReportMarkdownPostProcessor(),
            options,
            NullLogger<ReportAgent>.Instance);

        var analysis = new AnalysisResult([], "資料不足", [], "無", "無", "無");
        var result = await agent.GenerateReportAsync(CreatePlan(), analysis);

        Assert.Contains("目前無有效外部來源可引用", llm.CapturedUserPrompt);
        Assert.Contains("# SAP S/4HANA Clean Core 研究報告", result.ReportMarkdown);
        Assert.Contains("未能取得足夠的有效外部資料來源", result.ReportMarkdown);
    }

    private sealed class CapturingLlmClientService : ILlmClientService
    {
        private readonly string _response;

        public CapturingLlmClientService(string response) => _response = response;

        public bool IsConfigured => true;
        public string ProviderName => "Test";
        public string ModelName => "test-model";
        public string? CapturedUserPrompt { get; private set; }
        public LlmRequestOptions? CapturedOptions { get; private set; }

        public Task<string> CompleteAsync(
            string systemPrompt,
            string userPrompt,
            LlmRequestOptions? requestOptions = null,
            CancellationToken cancellationToken = default)
        {
            CapturedUserPrompt = userPrompt;
            CapturedOptions = requestOptions;
            return Task.FromResult(_response);
        }

        public Task<T> CompleteJsonAsync<T>(
            string systemPrompt,
            string userPrompt,
            LlmRequestOptions? requestOptions = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
