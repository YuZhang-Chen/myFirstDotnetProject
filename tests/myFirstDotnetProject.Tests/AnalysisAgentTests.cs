using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using myFirstDotnetProject.Agents;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.Analysis;
using myFirstDotnetProject.Services.Exceptions;
using myFirstDotnetProject.Services.Interfaces;
using Xunit;

namespace myFirstDotnetProject.Tests;

public class AnalysisAgentTests
{
    private static ResearchPlan CreateSamplePlan() => new(
        OriginalTopic: "SAP S/4HANA Clean Core",
        NormalizedTopic: "SAP S/4HANA Clean Core",
        ResearchObjective: "分析 Clean Core 原則、最新發展與 BTP 擴充策略",
        SubQuestions: ["Clean Core 的核心原則為何？", "ABAP Cloud 與 BTP Side-by-Side 如何比較？"],
        SearchKeywords: ["SAP Clean Core", "ABAP Cloud", "SAP BTP"],
        RecommendedSections: ["執行摘要", "最新發展動態", "技術分析", "技術比較", "趨勢分析", "資料來源引用"]);

    private static AnalysisAgent CreateAgent(
        ILlmClientService llmClient,
        AnalysisOptions? options = null)
    {
        var opts = Microsoft.Extensions.Options.Options.Create(options ?? new AnalysisOptions());
        return new AnalysisAgent(
            llmClient,
            new CredibilityEvaluator(opts),
            new SourceDeduplicator(opts),
            opts,
            NullLogger<AnalysisAgent>.Instance);
    }

    [Fact]
    public async Task AnalyzeAsync_TwoStagePipeline_ShouldDeduplicateCalibrateAndExcludeDuplicatesFromDeepAnalysis()
    {
        var llm = new RecordingTwoStageLlmClient(
            stageAResponses:
            [
                """
                {
                  "sourceAssessments": [
                    {
                      "sourceIndex": 0,
                      "credibility": "Low",
                      "isDuplicate": false,
                      "duplicateOfIndex": null,
                      "summary": "SAP 官方文件說明 Clean Core 分層擴充與 ABAP Cloud 規範。"
                    },
                    {
                      "sourceIndex": 1,
                      "credibility": "Medium",
                      "isDuplicate": false,
                      "duplicateOfIndex": null,
                      "summary": "與官方指南高度重疊的新聞轉載。"
                    },
                    {
                      "sourceIndex": 2,
                      "credibility": "High",
                      "isDuplicate": false,
                      "duplicateOfIndex": null,
                      "summary": "一般外部論壇對 BTP 擴充成本的討論。"
                    }
                  ]
                }
                """
            ],
            stageBResponse: """
                {
                  "executiveSummary": "Clean Core 已成為 S/4HANA 雲端轉型的核心架構原則 [1]。",
                  "recentDevelopments": "2026 年 SAP 強化 ABAP Cloud 與 BTP 擴充指南 [1]。",
                  "keyFindings": [
                    "官方建議優先採用 In-App 與 Side-by-Side 擴充 [1]。",
                    "企業需評估 BTP 擴充的維運成本 [2]。"
                  ],
                  "technicalAnalysis": "Clean Core 透過釋出穩定 API 與分層治理降低升級衝擊 [1]。",
                  "technicalComparison": "ABAP Cloud 適合核心內緊耦合邏輯，SAP BTP 適合跨系統整合 [1][2]。",
                  "trendAnalysis": "未來將結合 SAP Joule 協助自動化程式碼合規檢查 [1]。"
                }
                """);

        var agent = CreateAgent(llm);
        var now = DateTimeOffset.UtcNow;
        var collection = new ResearchCollectionResult(
            Sources:
            [
                new CollectedSourceDraft(
                    DataSourceType.SapOfficialDocs,
                    "SAP S/4HANA Clean Core Extensibility Guide",
                    "https://help.sap.com/docs/clean-core",
                    now.AddDays(-10),
                    SourceFetchStatus.Succeeded,
                    "Official guide for SAP S/4HANA Clean Core extensibility."),
                new CollectedSourceDraft(
                    DataSourceType.TechNews,
                    "SAP S/4HANA Clean Core Extensibility Guide - Google News",
                    "https://news.google.com/rss/articles/clean-core-copy",
                    now.AddDays(-10),
                    SourceFetchStatus.Succeeded,
                    "Official guide for SAP S/4HANA Clean Core extensibility."),
                new CollectedSourceDraft(
                    DataSourceType.Other,
                    "Community Forum Discussion on BTP Extension Cost",
                    "http://unknown-forum.example.org/thread/1",
                    null,
                    SourceFetchStatus.Succeeded,
                    "Developers discussing BTP runtime pricing and trade-offs.")
            ],
            FailedSourceNotes: [],
            HasPartialFailures: false);

        var result = await agent.AnalyzeAsync(CreateSamplePlan(), collection);

        // 1. 保留原始來源數量與順序
        Assert.Equal(3, result.AnalyzedSources.Count);
        Assert.Equal("https://help.sap.com/docs/clean-core", result.AnalyzedSources[0].Source.Url);
        Assert.Equal("https://news.google.com/rss/articles/clean-core-copy", result.AnalyzedSources[1].Source.Url);
        Assert.Equal("http://unknown-forum.example.org/thread/1", result.AnalyzedSources[2].Source.Url);

        // 2. 可信度護欄生效：官方文件不可被 LLM 誤降為 Low（下限 Medium）；未知論壇不可被誤升為 High（上限 Medium）
        Assert.Equal(CredibilityLevel.Medium, result.AnalyzedSources[0].Credibility);
        Assert.Equal(CredibilityLevel.Medium, result.AnalyzedSources[2].Credibility);

        // 3. 確定性去重生效：第 1 筆被標記為第 0 筆之重複
        Assert.False(result.AnalyzedSources[0].IsDuplicate);
        Assert.True(result.AnalyzedSources[1].IsDuplicate);
        Assert.Equal(0, result.AnalyzedSources[1].DuplicateOfIndex);

        // 4. Stage B 深度分析僅收到非重複來源（不含 Google News 重複網址），並包含 FR16 最新消息
        Assert.Equal(2, llm.UserPrompts.Count);
        Assert.DoesNotContain("news.google.com/rss/articles/clean-core-copy", llm.UserPrompts[1]);
        Assert.Contains("help.sap.com/docs/clean-core", llm.UserPrompts[1]);
        Assert.Contains("2026 年 SAP 強化 ABAP Cloud", result.RecentDevelopments);
        Assert.Equal(2, result.KeyFindings.Count);
    }

    [Fact]
    public async Task AnalyzeAsync_WhenSourcesExceedBatchSize_ShouldSplitStageAIntoMultipleBatches()
    {
        var llm = new RecordingTwoStageLlmClient(
            stageAResponses:
            [
                """
                {
                  "sourceAssessments": [
                    { "sourceIndex": 0, "credibility": "High", "isDuplicate": false, "summary": "摘要 0" },
                    { "sourceIndex": 1, "credibility": "Medium", "isDuplicate": false, "summary": "摘要 1" }
                  ]
                }
                """,
                """
                {
                  "sourceAssessments": [
                    { "sourceIndex": 2, "credibility": "Medium", "isDuplicate": false, "summary": "摘要 2" }
                  ]
                }
                """
            ],
            stageBResponse: """
                {
                  "executiveSummary": "批次測試摘要",
                  "recentDevelopments": "批次測試近期動態",
                  "keyFindings": ["發現 1"],
                  "technicalAnalysis": "技術分析",
                  "technicalComparison": "技術比較",
                  "trendAnalysis": "趨勢分析"
                }
                """);

        var agent = CreateAgent(llm, new AnalysisOptions { SourceAssessmentBatchSize = 2 });
        var collection = new ResearchCollectionResult(
            Sources:
            [
                new CollectedSourceDraft(DataSourceType.SapOfficialDocs, "SAP CAP Architecture Guide", "https://help.sap.com/cap", DateTimeOffset.UtcNow, SourceFetchStatus.Succeeded, "CAP guide content."),
                new CollectedSourceDraft(DataSourceType.SapCommunity, "RAP Best Practices in ABAP Cloud", "https://community.sap.com/rap", DateTimeOffset.UtcNow, SourceFetchStatus.Succeeded, "RAP best practices."),
                new CollectedSourceDraft(DataSourceType.TechNews, "SAP Joule Roadmap 2026", "https://www.zdnet.com/sap-joule", DateTimeOffset.UtcNow, SourceFetchStatus.Succeeded, "Joule roadmap news.")
            ],
            FailedSourceNotes: [],
            HasPartialFailures: false);

        var result = await agent.AnalyzeAsync(CreateSamplePlan(), collection);

        // 2 批 Stage A + 1 次 Stage B = 3 次 LLM 呼叫
        Assert.Equal(3, llm.UserPrompts.Count);
        Assert.Equal("摘要 0", result.AnalyzedSources[0].Summary);
        Assert.Equal("摘要 1", result.AnalyzedSources[1].Summary);
        Assert.Equal("摘要 2", result.AnalyzedSources[2].Summary);
    }

    [Fact]
    public async Task AnalyzeAsync_WhenAllSourcesMarkedDuplicateByLlm_ShouldKeepBestSourceActive()
    {
        var llm = new RecordingTwoStageLlmClient(
            stageAResponses:
            [
                """
                {
                  "sourceAssessments": [
                    { "sourceIndex": 0, "credibility": "High", "isDuplicate": true, "duplicateOfIndex": 1, "summary": "官方摘要" },
                    { "sourceIndex": 1, "credibility": "Low", "isDuplicate": true, "duplicateOfIndex": 0, "summary": "論壇摘要" }
                  ]
                }
                """
            ],
            stageBResponse: """
                {
                  "executiveSummary": "保底來源分析結果",
                  "recentDevelopments": "近期動態",
                  "keyFindings": ["保底發現"],
                  "technicalAnalysis": "技術分析",
                  "technicalComparison": "技術比較",
                  "trendAnalysis": "趨勢分析"
                }
                """);

        var agent = CreateAgent(llm);
        var collection = new ResearchCollectionResult(
            Sources:
            [
                new CollectedSourceDraft(DataSourceType.SapOfficialDocs, "Official SAP BTP Security", "https://help.sap.com/btp-sec", DateTimeOffset.UtcNow, SourceFetchStatus.Succeeded, "Comprehensive official security documentation for SAP BTP."),
                new CollectedSourceDraft(DataSourceType.Other, "Forum Thread on BTP Auth", "https://forum.example.org/btp", null, SourceFetchStatus.Succeeded, "Short forum comment.")
            ],
            FailedSourceNotes: [],
            HasPartialFailures: false);

        var result = await agent.AnalyzeAsync(CreateSamplePlan(), collection);

        // 至少保留品質最高的官方來源（index 0）為非重複
        Assert.False(result.AnalyzedSources[0].IsDuplicate);
        Assert.True(result.AnalyzedSources[1].IsDuplicate);
        Assert.Equal("保底來源分析結果", result.ExecutiveSummary);
    }

    [Fact]
    public async Task AnalyzeAsync_WhenSourcesEmpty_ShouldReturnInsufficientDataWithoutCallingLlm()
    {
        var llm = new RecordingTwoStageLlmClient([], "{}");
        var agent = CreateAgent(llm);
        var collection = new ResearchCollectionResult([], [], false);

        var result = await agent.AnalyzeAsync(CreateSamplePlan(), collection);

        Assert.Empty(result.AnalyzedSources);
        Assert.Empty(llm.UserPrompts);
        Assert.Contains("缺乏足夠的有效資料來源", result.ExecutiveSummary);
    }

    [Fact]
    public async Task AnalyzeAsync_WhenLlmUnavailable_ShouldPropagateException()
    {
        var agent = CreateAgent(new FailingLlmClient("LLM API 金鑰無效"));
        var collection = new ResearchCollectionResult(
            Sources:
            [
                new CollectedSourceDraft(DataSourceType.SapOfficialDocs, "SAP Help", "https://help.sap.com/test", DateTimeOffset.UtcNow, SourceFetchStatus.Succeeded, "Content")
            ],
            FailedSourceNotes: [],
            HasPartialFailures: false);

        await Assert.ThrowsAsync<LlmUnavailableException>(() =>
            agent.AnalyzeAsync(CreateSamplePlan(), collection));
    }

    private sealed class RecordingTwoStageLlmClient : ILlmClientService
    {
        private readonly Queue<string> _responses;

        public RecordingTwoStageLlmClient(IEnumerable<string> stageAResponses, string stageBResponse)
        {
            _responses = new Queue<string>(stageAResponses);
            _responses.Enqueue(stageBResponse);
        }

        public List<string> UserPrompts { get; } = [];
        public bool IsConfigured => true;
        public string ProviderName => "Test";
        public string ModelName => "test-model";

        public Task<string> CompleteAsync(
            string systemPrompt,
            string userPrompt,
            LlmRequestOptions? requestOptions = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult("ok");

        public Task<T> CompleteJsonAsync<T>(
            string systemPrompt,
            string userPrompt,
            LlmRequestOptions? requestOptions = null,
            CancellationToken cancellationToken = default)
        {
            UserPrompts.Add(userPrompt);
            var json = _responses.Dequeue();
            var deserialized = JsonSerializer.Deserialize<T>(
                json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            return Task.FromResult(deserialized);
        }
    }

    private sealed class FailingLlmClient : ILlmClientService
    {
        private readonly string _message;
        public FailingLlmClient(string message) => _message = message;

        public bool IsConfigured => false;
        public string ProviderName => "Test";
        public string ModelName => "test-model";

        public Task<string> CompleteAsync(
            string systemPrompt,
            string userPrompt,
            LlmRequestOptions? requestOptions = null,
            CancellationToken cancellationToken = default) =>
            throw new LlmUnavailableException(_message);

        public Task<T> CompleteJsonAsync<T>(
            string systemPrompt,
            string userPrompt,
            LlmRequestOptions? requestOptions = null,
            CancellationToken cancellationToken = default) =>
            throw new LlmUnavailableException(_message);
    }
}
