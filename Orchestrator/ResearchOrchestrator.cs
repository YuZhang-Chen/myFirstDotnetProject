using Microsoft.EntityFrameworkCore;
using myFirstDotnetProject.Agents.Interfaces;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Data;
using myFirstDotnetProject.Models.Entities;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Orchestrator.Interfaces;
using myFirstDotnetProject.Services.Exceptions;
using myFirstDotnetProject.Services.Interfaces;

namespace myFirstDotnetProject.Orchestrator;

public class ResearchOrchestrator : IResearchOrchestrator
{
    private const int ProgressAnalyzingTopic = 15;
    private const int ProgressCollectingDataStart = 35;
    private const int ProgressCollectingDataDone = 55;
    private const int ProgressAnalyzingDataStart = 60;
    private const int ProgressAnalyzingDataDone = 80;
    private const int ProgressGeneratingReport = 85;
    private const int ProgressCompleted = 100;

    private const string TopicPlannerSystemPrompt = """
        你是 SAP Intelligence Hub 的研究任務規劃師（Orchestrator Planner）。
        請分析使用者輸入的 SAP 研究主題，拆解為結構化的研究計畫。

        規則：
        1. 全文以繁體中文撰寫，保留英文 SAP 專有名詞與技術術語。
        2. 僅輸出合法 JSON 物件，不要加上額外說明文字。

        回傳 JSON 格式：
        {
          "normalizedTopic": "精煉後的研究主題名稱",
          "researchObjective": "一句話說明本次研究的核心目標",
          "subQuestions": ["子研究問題 1", "子研究問題 2", "子研究問題 3"],
          "searchKeywords": ["關鍵字 1", "關鍵字 2", "關鍵字 3", "關鍵字 4"],
          "recommendedSections": ["執行摘要", "最新發展動態", "技術架構與核心分析", "方案與產品比較", "發展趨勢與建議", "資料來源引用"]
        }
        """;

    private readonly AppDbContext _dbContext;
    private readonly ILlmClientService _llmClient;
    private readonly IResearchAgent _researchAgent;
    private readonly IAnalysisAgent _analysisAgent;
    private readonly IReportAgent _reportAgent;
    private readonly ILogger<ResearchOrchestrator> _logger;

    public ResearchOrchestrator(
        AppDbContext dbContext,
        ILlmClientService llmClient,
        IResearchAgent researchAgent,
        IAnalysisAgent analysisAgent,
        IReportAgent reportAgent,
        ILogger<ResearchOrchestrator> logger)
    {
        _dbContext = dbContext;
        _llmClient = llmClient;
        _researchAgent = researchAgent;
        _analysisAgent = analysisAgent;
        _reportAgent = reportAgent;
        _logger = logger;
    }

    public async Task ExecuteAsync(int sessionId, CancellationToken cancellationToken = default)
    {
        var session = await _dbContext.ResearchSessions
            .Include(s => s.Sources)
            .FirstOrDefaultAsync(s => s.Id == sessionId, cancellationToken);

        if (session is null)
        {
            _logger.LogWarning("找不到研究紀錄 #{SessionId}，略過 Orchestrator 執行。", sessionId);
            return;
        }

        _logger.LogInformation("開始執行研究任務 #{SessionId}，主題：{Topic}", session.Id, session.Topic);

        try
        {
            // 階段 1：分析研究主題（15%）
            await UpdateProgressAsync(session, ResearchStatus.Running, ResearchStage.AnalyzingTopic, ProgressAnalyzingTopic, null, cancellationToken);
            var plan = await PlanTopicAsync(session.Topic, cancellationToken);

            // 階段 2：蒐集相關資料（35% → 寫入後 55%）
            await UpdateProgressAsync(session, ResearchStatus.Running, ResearchStage.CollectingData, ProgressCollectingDataStart, null, cancellationToken);
            var collection = await _researchAgent.CollectAsync(plan, cancellationToken);

            if (collection.Sources.Count == 0)
            {
                var failureDetail = collection.FailedSourceNotes.Count > 0
                    ? $"（失敗來源：{string.Join("；", collection.FailedSourceNotes)}）"
                    : string.Empty;
                await MarkFailedAsync(
                    session,
                    $"找不到足夠的 SAP 相關資料，系統不產生不實結論，請嘗試調整或補充研究主題關鍵字。{failureDetail}");
                return;
            }

            if (session.Sources.Count > 0)
            {
                _dbContext.ResearchSources.RemoveRange(session.Sources);
                session.Sources.Clear();
            }

            var persistedSources = new List<ResearchSource>(collection.Sources.Count);
            foreach (var draft in collection.Sources)
            {
                var entity = new ResearchSource
                {
                    ResearchSessionId = session.Id,
                    SourceType = draft.SourceType,
                    Title = draft.Title,
                    Url = draft.Url,
                    PublishedAt = draft.PublishedAt,
                    FetchStatus = draft.FetchStatus,
                    Credibility = CredibilityLevel.Unassessed,
                    IsDuplicate = false,
                    Summary = draft.RawSnippet
                };
                persistedSources.Add(entity);
                session.Sources.Add(entity);
            }

            session.ProgressPercentage = ProgressCollectingDataDone;
            await _dbContext.SaveChangesAsync(cancellationToken);

            // 階段 3：分析及整理資料（60% → 寫入後 80%）
            await UpdateProgressAsync(session, ResearchStatus.Running, ResearchStage.AnalyzingData, ProgressAnalyzingDataStart, null, cancellationToken);
            var analysis = await _analysisAgent.AnalyzeAsync(plan, collection, cancellationToken);

            for (var i = 0; i < persistedSources.Count && i < analysis.AnalyzedSources.Count; i++)
            {
                var analyzed = analysis.AnalyzedSources[i];
                persistedSources[i].Credibility = analyzed.Credibility;
                persistedSources[i].IsDuplicate = analyzed.IsDuplicate;
                persistedSources[i].Summary = analyzed.Summary;
            }

            session.ProgressPercentage = ProgressAnalyzingDataDone;
            await _dbContext.SaveChangesAsync(cancellationToken);

            // 階段 4：產生研究報告（85%）
            await UpdateProgressAsync(session, ResearchStatus.Running, ResearchStage.GeneratingReport, ProgressGeneratingReport, null, cancellationToken);
            var report = await _reportAgent.GenerateReportAsync(plan, analysis, cancellationToken);

            // 階段 5：完成研究（100%）
            session.ReportMarkdown = report.ReportMarkdown;
            session.CompletedAt = DateTimeOffset.UtcNow;
            session.CurrentStage = ResearchStage.Completed;
            session.ProgressPercentage = ProgressCompleted;
            session.Status = collection.HasPartialFailures
                ? ResearchStatus.PartiallyCompleted
                : ResearchStatus.Completed;
            session.ErrorMessage = collection.HasPartialFailures && collection.FailedSourceNotes.Count > 0
                ? Truncate($"部分資料來源未能取得：{string.Join("；", collection.FailedSourceNotes)}", 1000)
                : null;

            await _dbContext.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "研究任務 #{SessionId} 執行完成，最終狀態：{Status}，來源數：{SourceCount}",
                session.Id,
                session.Status,
                persistedSources.Count);
        }
        catch (LlmUnavailableException ex)
        {
            _logger.LogError(ex, "研究任務 #{SessionId} 因 LLM 服務無法使用而失敗。", session.Id);
            await MarkFailedAsync(session, ex.Message);
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("研究任務 #{SessionId} 執行遭到中斷。", session.Id);
            await MarkFailedAsync(session, "研究任務已中斷，請重新啟動研究。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "研究任務 #{SessionId} 發生未預期錯誤。", session.Id);
            await MarkFailedAsync(session, $"執行研究任務時發生未預期錯誤：{ex.Message}");
        }
    }

    private async Task<ResearchPlan> PlanTopicAsync(string topic, CancellationToken cancellationToken)
    {
        var userPrompt = $"請為以下 SAP 研究主題制定研究計畫：{topic}";
        var payload = await _llmClient.CompleteJsonAsync<TopicPlanPayload>(
            TopicPlannerSystemPrompt,
            userPrompt,
            new LlmRequestOptions(Temperature: 0.2f),
            cancellationToken);

        var normalizedTopic = string.IsNullOrWhiteSpace(payload.NormalizedTopic)
            ? topic.Trim()
            : payload.NormalizedTopic.Trim();

        var objective = string.IsNullOrWhiteSpace(payload.ResearchObjective)
            ? $"深入研究「{normalizedTopic}」的技術原理、最新發展與應用實務。"
            : payload.ResearchObjective.Trim();

        var subQuestions = (payload.SubQuestions ?? [])
            .Where(q => !string.IsNullOrWhiteSpace(q))
            .Select(q => q.Trim())
            .ToList();
        if (subQuestions.Count == 0)
        {
            subQuestions.Add($"{normalizedTopic} 的核心概念與最新發展為何？");
        }

        var keywords = (payload.SearchKeywords ?? [])
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim())
            .ToList();
        if (keywords.Count == 0)
        {
            keywords.Add(normalizedTopic);
        }

        var sections = (payload.RecommendedSections ?? [])
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .ToList();
        if (sections.Count == 0)
        {
            sections.AddRange(["執行摘要", "技術分析", "技術比較", "趨勢分析", "資料來源引用"]);
        }

        return new ResearchPlan(
            OriginalTopic: topic,
            NormalizedTopic: normalizedTopic,
            ResearchObjective: objective,
            SubQuestions: subQuestions,
            SearchKeywords: keywords,
            RecommendedSections: sections);
    }

    private async Task UpdateProgressAsync(
        ResearchSession session,
        ResearchStatus status,
        ResearchStage stage,
        int progressPercentage,
        string? errorMessage,
        CancellationToken cancellationToken)
    {
        session.Status = status;
        session.CurrentStage = stage;
        session.ProgressPercentage = Math.Clamp(progressPercentage, 0, 100);
        session.ErrorMessage = errorMessage is null ? null : Truncate(errorMessage, 1000);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task MarkFailedAsync(ResearchSession session, string errorMessage)
    {
        session.Status = ResearchStatus.Failed;
        session.ReportMarkdown = null;
        session.ErrorMessage = Truncate(errorMessage, 1000);
        session.CompletedAt = DateTimeOffset.UtcNow;

        await _dbContext.SaveChangesAsync(CancellationToken.None);
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    private sealed class TopicPlanPayload
    {
        public string? NormalizedTopic { get; set; }
        public string? ResearchObjective { get; set; }
        public List<string>? SubQuestions { get; set; }
        public List<string>? SearchKeywords { get; set; }
        public List<string>? RecommendedSections { get; set; }
    }
}
