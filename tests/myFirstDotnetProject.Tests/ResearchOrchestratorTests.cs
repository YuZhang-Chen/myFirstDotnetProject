using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using myFirstDotnetProject.Agents.Interfaces;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Data;
using myFirstDotnetProject.Models.Entities;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Orchestrator;
using myFirstDotnetProject.Services.Exceptions;
using myFirstDotnetProject.Services.Interfaces;
using Xunit;

namespace myFirstDotnetProject.Tests;

public class ResearchOrchestratorTests
{
    private static AppDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new AppDbContext(options);
    }

    [Fact]
    public async Task ExecuteAsync_WhenAllAgentsSucceed_ShouldCompleteSessionAndPersistReportAndSources()
    {
        await using var context = CreateInMemoryContext();
        var session = new ResearchSession { Topic = "SAP S/4HANA Clean Core" };
        context.ResearchSessions.Add(session);
        await context.SaveChangesAsync();

        var orchestrator = new ResearchOrchestrator(
            context,
            new StubLlmClientService(),
            new StubResearchAgent(hasPartialFailures: false),
            new StubAnalysisAgent(),
            new StubReportAgent(),
            NullLogger<ResearchOrchestrator>.Instance);

        await orchestrator.ExecuteAsync(session.Id);

        var updated = await context.ResearchSessions
            .Include(s => s.Sources)
            .FirstAsync(s => s.Id == session.Id);

        Assert.Equal(ResearchStatus.Completed, updated.Status);
        Assert.Equal(ResearchStage.Completed, updated.CurrentStage);
        Assert.Equal(100, updated.ProgressPercentage);
        Assert.NotNull(updated.CompletedAt);
        Assert.Null(updated.ErrorMessage);
        Assert.Contains("# SAP S/4HANA Clean Core 研究報告", updated.ReportMarkdown);
        Assert.Single(updated.Sources);
        Assert.Equal(CredibilityLevel.High, updated.Sources.First().Credibility);
    }

    [Fact]
    public async Task ExecuteAsync_WhenPartialSourceFailuresOccur_ShouldMarkPartiallyCompleted()
    {
        await using var context = CreateInMemoryContext();
        var session = new ResearchSession { Topic = "SAP BTP Joule" };
        context.ResearchSessions.Add(session);
        await context.SaveChangesAsync();

        var orchestrator = new ResearchOrchestrator(
            context,
            new StubLlmClientService(),
            new StubResearchAgent(hasPartialFailures: true),
            new StubAnalysisAgent(),
            new StubReportAgent(),
            NullLogger<ResearchOrchestrator>.Instance);

        await orchestrator.ExecuteAsync(session.Id);

        var updated = await context.ResearchSessions.FirstAsync(s => s.Id == session.Id);

        Assert.Equal(ResearchStatus.PartiallyCompleted, updated.Status);
        Assert.Equal(100, updated.ProgressPercentage);
        Assert.NotNull(updated.ReportMarkdown);
        Assert.Contains("YouTube 來源暫時無法存取", updated.ErrorMessage);
    }

    [Fact]
    public async Task ExecuteAsync_WhenLlmUnavailable_ShouldMarkFailedWithoutFabricatedReport()
    {
        await using var context = CreateInMemoryContext();
        var session = new ResearchSession { Topic = "SAP CAP Model" };
        context.ResearchSessions.Add(session);
        await context.SaveChangesAsync();

        var orchestrator = new ResearchOrchestrator(
            context,
            new FailingLlmClientService("尚未設定 LLM API Key"),
            new StubResearchAgent(hasPartialFailures: false),
            new StubAnalysisAgent(),
            new StubReportAgent(),
            NullLogger<ResearchOrchestrator>.Instance);

        await orchestrator.ExecuteAsync(session.Id);

        var updated = await context.ResearchSessions.FirstAsync(s => s.Id == session.Id);

        Assert.Equal(ResearchStatus.Failed, updated.Status);
        Assert.Null(updated.ReportMarkdown);
        Assert.NotNull(updated.CompletedAt);
        Assert.Equal("尚未設定 LLM API Key", updated.ErrorMessage);
    }

    [Fact]
    public async Task ExecuteAsync_WhenNoSourcesFound_ShouldMarkFailedWithoutFabricatedReport()
    {
        await using var context = CreateInMemoryContext();
        var session = new ResearchSession { Topic = "SAP 不存在冷門模組 XYZ999" };
        context.ResearchSessions.Add(session);
        await context.SaveChangesAsync();

        var orchestrator = new ResearchOrchestrator(
            context,
            new StubLlmClientService(),
            new EmptyResearchAgent(["SAP Help Portal 查無結果", "Stack Overflow 無符合資料"]),
            new StubAnalysisAgent(),
            new StubReportAgent(),
            NullLogger<ResearchOrchestrator>.Instance);

        await orchestrator.ExecuteAsync(session.Id);

        var updated = await context.ResearchSessions
            .Include(s => s.Sources)
            .FirstAsync(s => s.Id == session.Id);

        Assert.Equal(ResearchStatus.Failed, updated.Status);
        Assert.Null(updated.ReportMarkdown);
        Assert.Empty(updated.Sources);
        Assert.NotNull(updated.CompletedAt);
        Assert.Contains("找不到足夠的 SAP 相關資料", updated.ErrorMessage);
        Assert.Contains("SAP Help Portal 查無結果", updated.ErrorMessage);
    }

    [Fact]
    public async Task ExecuteAsync_WhenCancelled_ShouldMarkFailedWithInterruptedMessage()
    {
        await using var context = CreateInMemoryContext();
        var session = new ResearchSession { Topic = "SAP S/4HANA 中斷測試" };
        context.ResearchSessions.Add(session);
        await context.SaveChangesAsync();

        using var cts = new CancellationTokenSource();
        var orchestrator = new ResearchOrchestrator(
            context,
            new StubLlmClientService(),
            new CancellingResearchAgent(cts),
            new StubAnalysisAgent(),
            new StubReportAgent(),
            NullLogger<ResearchOrchestrator>.Instance);

        await orchestrator.ExecuteAsync(session.Id, cts.Token);

        var updated = await context.ResearchSessions.FirstAsync(s => s.Id == session.Id);

        Assert.Equal(ResearchStatus.Failed, updated.Status);
        Assert.Null(updated.ReportMarkdown);
        Assert.NotNull(updated.CompletedAt);
        Assert.Contains("研究任務已中斷", updated.ErrorMessage);
    }

    [Fact]
    public async Task ExecuteAsync_WhenUnexpectedExceptionOccurs_ShouldMarkFailedGracefully()
    {
        await using var context = CreateInMemoryContext();
        var session = new ResearchSession { Topic = "SAP BTP 未預期錯誤測試" };
        context.ResearchSessions.Add(session);
        await context.SaveChangesAsync();

        var orchestrator = new ResearchOrchestrator(
            context,
            new StubLlmClientService(),
            new StubResearchAgent(hasPartialFailures: false),
            new ThrowingAnalysisAgent(),
            new StubReportAgent(),
            NullLogger<ResearchOrchestrator>.Instance);

        await orchestrator.ExecuteAsync(session.Id);

        var updated = await context.ResearchSessions.FirstAsync(s => s.Id == session.Id);

        Assert.Equal(ResearchStatus.Failed, updated.Status);
        Assert.Null(updated.ReportMarkdown);
        Assert.NotNull(updated.CompletedAt);
        Assert.Contains("分析階段發生未預期錯誤", updated.ErrorMessage);
    }

    [Fact]
    public async Task ExecuteAsync_WhenAllAgentsSucceed_ShouldReportStageAndProgressInOrder()
    {
        await using var context = CreateInMemoryContext();
        var session = new ResearchSession { Topic = "SAP S/4HANA Clean Core 進度追蹤" };
        context.ResearchSessions.Add(session);
        await context.SaveChangesAsync();

        var snapshots = new List<(ResearchStage Stage, int Progress, ResearchStatus Status)>();

        async Task RecordSnapshotAsync()
        {
            var current = await context.ResearchSessions
                .AsNoTracking()
                .FirstAsync(s => s.Id == session.Id);
            snapshots.Add((current.CurrentStage, current.ProgressPercentage, current.Status));
        }

        var orchestrator = new ResearchOrchestrator(
            context,
            new StubLlmClientService(),
            new StubResearchAgent(hasPartialFailures: false, onCollect: RecordSnapshotAsync),
            new StubAnalysisAgent(onAnalyze: RecordSnapshotAsync),
            new StubReportAgent(onGenerate: RecordSnapshotAsync),
            NullLogger<ResearchOrchestrator>.Instance);

        await orchestrator.ExecuteAsync(session.Id);

        Assert.Equal(
            [
                (ResearchStage.CollectingData, 35, ResearchStatus.Running),
                (ResearchStage.AnalyzingData, 60, ResearchStatus.Running),
                (ResearchStage.GeneratingReport, 85, ResearchStatus.Running)
            ],
            snapshots);

        var finalSession = await context.ResearchSessions
            .AsNoTracking()
            .FirstAsync(s => s.Id == session.Id);
        var finalSnapshot = (finalSession.CurrentStage, finalSession.ProgressPercentage, finalSession.Status);
        Assert.Equal((ResearchStage.Completed, 100, ResearchStatus.Completed), finalSnapshot);

        var progressSequence = snapshots
            .Select(s => s.Progress)
            .Append(finalSnapshot.ProgressPercentage)
            .ToList();

        for (var i = 1; i < progressSequence.Count; i++)
        {
            Assert.True(
                progressSequence[i] > progressSequence[i - 1],
                $"預期進度百分比嚴格遞增，但索引 {i - 1} ({progressSequence[i - 1]}%) 到索引 {i} ({progressSequence[i]}%) 未遞增。");
        }
    }

    private sealed class StubLlmClientService : ILlmClientService
    {
        public bool IsConfigured => true;
        public string ProviderName => "Test";
        public string ModelName => "test-model";

        public Task<string> CompleteAsync(
            string systemPrompt,
            string userPrompt,
            LlmRequestOptions? requestOptions = null,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult("ok");
        }

        public Task<T> CompleteJsonAsync<T>(
            string systemPrompt,
            string userPrompt,
            LlmRequestOptions? requestOptions = null,
            CancellationToken cancellationToken = default)
        {
            var json = """
                {
                  "normalizedTopic": "SAP S/4HANA Clean Core",
                  "researchObjective": "分析 Clean Core 策略與架構實踐",
                  "subQuestions": ["Clean Core 的核心原則是什麼？"],
                  "searchKeywords": ["SAP Clean Core", "S/4HANA"],
                  "recommendedSections": ["執行摘要", "技術分析", "資料來源引用"]
                }
                """;
            var deserialized = System.Text.Json.JsonSerializer.Deserialize<T>(
                json,
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            return Task.FromResult(deserialized);
        }
    }

    private sealed class FailingLlmClientService : ILlmClientService
    {
        private readonly string _error;

        public FailingLlmClientService(string error) => _error = error;

        public bool IsConfigured => false;
        public string ProviderName => "Test";
        public string ModelName => "test-model";

        public Task<string> CompleteAsync(
            string systemPrompt,
            string userPrompt,
            LlmRequestOptions? requestOptions = null,
            CancellationToken cancellationToken = default) =>
            throw new LlmUnavailableException(_error);

        public Task<T> CompleteJsonAsync<T>(
            string systemPrompt,
            string userPrompt,
            LlmRequestOptions? requestOptions = null,
            CancellationToken cancellationToken = default) =>
            throw new LlmUnavailableException(_error);
    }

    private sealed class StubResearchAgent : IResearchAgent
    {
        private readonly bool _hasPartialFailures;
        private readonly Func<Task>? _onCollect;

        public StubResearchAgent(bool hasPartialFailures, Func<Task>? onCollect = null)
        {
            _hasPartialFailures = hasPartialFailures;
            _onCollect = onCollect;
        }

        public async Task<ResearchCollectionResult> CollectAsync(ResearchPlan plan, CancellationToken cancellationToken = default)
        {
            if (_onCollect is not null)
            {
                await _onCollect();
            }

            var sources = new List<CollectedSourceDraft>
            {
                new(
                    DataSourceType.SapOfficialDocs,
                    "SAP Clean Core 官方指南",
                    "https://help.sap.com",
                    DateTimeOffset.UtcNow.AddDays(-7),
                    SourceFetchStatus.Succeeded,
                    "SAP Clean Core 強調以標準化擴充保持系統可升級性。")
            };

            IReadOnlyList<string> failedNotes = _hasPartialFailures
                ? ["YouTube 來源暫時無法存取"]
                : [];

            return new ResearchCollectionResult(sources, failedNotes, _hasPartialFailures);
        }
    }

    private sealed class StubAnalysisAgent : IAnalysisAgent
    {
        private readonly Func<Task>? _onAnalyze;

        public StubAnalysisAgent(Func<Task>? onAnalyze = null) => _onAnalyze = onAnalyze;

        public async Task<AnalysisResult> AnalyzeAsync(
            ResearchPlan plan,
            ResearchCollectionResult collection,
            CancellationToken cancellationToken = default)
        {
            if (_onAnalyze is not null)
            {
                await _onAnalyze();
            }

            var analyzed = collection.Sources
                .Select(s => new AnalyzedSourceItem(s, CredibilityLevel.High, false, "官方高可信度文件摘要"))
                .ToList();

            return new AnalysisResult(
                analyzed,
                "執行摘要內容",
                ["關鍵發現 A"],
                "技術分析內容",
                "技術比較內容",
                "趨勢分析內容");
        }
    }

    private sealed class StubReportAgent : IReportAgent
    {
        private readonly Func<Task>? _onGenerate;

        public StubReportAgent(Func<Task>? onGenerate = null) => _onGenerate = onGenerate;

        public async Task<ReportResult> GenerateReportAsync(
            ResearchPlan plan,
            AnalysisResult analysis,
            CancellationToken cancellationToken = default)
        {
            if (_onGenerate is not null)
            {
                await _onGenerate();
            }

            var markdown = $"# {plan.NormalizedTopic} 研究報告\n\n## 執行摘要\n{analysis.ExecutiveSummary}";
            return new ReportResult(markdown, ["執行摘要"]);
        }
    }

    private sealed class EmptyResearchAgent : IResearchAgent
    {
        private readonly IReadOnlyList<string> _failedNotes;

        public EmptyResearchAgent(IReadOnlyList<string> failedNotes) => _failedNotes = failedNotes;

        public Task<ResearchCollectionResult> CollectAsync(ResearchPlan plan, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ResearchCollectionResult([], _failedNotes, _failedNotes.Count > 0));
    }

    private sealed class CancellingResearchAgent : IResearchAgent
    {
        private readonly CancellationTokenSource _cts;

        public CancellingResearchAgent(CancellationTokenSource cts) => _cts = cts;

        public Task<ResearchCollectionResult> CollectAsync(ResearchPlan plan, CancellationToken cancellationToken = default)
        {
            _cts.Cancel();
            throw new OperationCanceledException(_cts.Token);
        }
    }

    private sealed class ThrowingAnalysisAgent : IAnalysisAgent
    {
        public Task<AnalysisResult> AnalyzeAsync(
            ResearchPlan plan,
            ResearchCollectionResult collection,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("分析階段發生未預期錯誤");
    }
}
