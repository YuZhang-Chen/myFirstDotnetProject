using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using myFirstDotnetProject.Agents.Interfaces;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.Analysis.Interfaces;
using myFirstDotnetProject.Services.Analysis.Models;
using myFirstDotnetProject.Services.Interfaces;

namespace myFirstDotnetProject.Agents;

public class AnalysisAgent : IAnalysisAgent
{
    private const string SourceAssessmentSystemPrompt = """
        你是 SAP Intelligence Hub 的 Analysis Agent（階段 A：來源整理、去重與可信度校準）。
        你的任務是針對每一筆輸入資料來源：
        1. 產出精簡、客觀、可直接引用的繁體中文摘要（約 60～120 字，保留英文 SAP 專有名詞與版本號）。
        2. 參考系統規則預判的 baselineCredibility 與 ruleDuplicateOfIndex，評估可信度（High、Medium、Low）。
        3. 若不同來源其實在報導同一則事件或內容高度重疊（包含中英文翻譯或改寫轉載），可將較不完整或非官方來源標記為 isDuplicate: true 並指定 duplicateOfIndex；若該筆已是獨立且有價值的來源，請設為 false。

        重要規則：
        1. 僅輸出合法 JSON 物件，不要加上額外說明文字。
        2. sourceIndex 必須完全對應輸入陣列中的 sourceIndex。
        3. credibility 只能是 High、Medium 或 Low。
        4. 不可編造輸入資料中不存在的數據、日期或結論。

        回傳 JSON 格式：
        {
          "sourceAssessments": [
            {
              "sourceIndex": 0,
              "credibility": "High",
              "isDuplicate": false,
              "duplicateOfIndex": null,
              "summary": "精簡繁體中文摘要"
            }
          ]
        }
        """;

    private const string DeepAnalysisSystemPrompt = """
        你是 SAP Intelligence Hub 的 Analysis Agent（階段 B：深度技術分析）。
        請嚴格依據提供的去重後有效資料來源，完成結構化的 SAP 深度分析。

        重要規則：
        1. 全文使用繁體中文，保留 SAP 專有名詞與英文技術術語（如 SAP S/4HANA、BTP、Clean Core、Joule、ABAP Cloud、CAP、RAP 等）。
        2. 僅輸出合法 JSON 物件，不要加上額外說明文字。
        3. 分析內容應以來源編號（如 [1]、[2]）標註依據，確保可追溯性。
        4. 優先採信高可信度（高）與近期發布之官方來源；對低可信度或單一論壇觀點應審慎表述。
        5. 不可編造來源中不存在的數據、版本號或網址；若某面向資料有限，應如實說明。

        回傳 JSON 格式：
        {
          "executiveSummary": "整體研究核心結論摘要（2～4 句繁體中文）",
          "recentDevelopments": "最新消息與近期發展整理，按時間或重點說明並標註來源編號 [n]",
          "keyFindings": [
            "關鍵發現 1 [1]",
            "關鍵發現 2 [2]",
            "關鍵發現 3 [3]"
          ],
          "technicalAnalysis": "技術原理、架構特色、核心元件與應用場景深度分析（含來源編號 [n]）",
          "technicalComparison": "相關技術、版本差異或 SAP 產品/方案比較分析（可使用條列或 Markdown 表格，含來源編號 [n]）",
          "trendAnalysis": "近期演進脈絡、未來發展趨勢與企業導入建議（含來源編號 [n]）"
        }
        """;

    private static readonly JsonSerializerOptions PromptJsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly ILlmClientService _llmClient;
    private readonly ICredibilityEvaluator _credibilityEvaluator;
    private readonly ISourceDeduplicator _sourceDeduplicator;
    private readonly AnalysisOptions _options;
    private readonly ILogger<AnalysisAgent> _logger;

    public AnalysisAgent(
        ILlmClientService llmClient,
        ICredibilityEvaluator credibilityEvaluator,
        ISourceDeduplicator sourceDeduplicator,
        IOptions<AnalysisOptions> options,
        ILogger<AnalysisAgent> logger)
    {
        _llmClient = llmClient;
        _credibilityEvaluator = credibilityEvaluator;
        _sourceDeduplicator = sourceDeduplicator;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<AnalysisResult> AnalyzeAsync(
        ResearchPlan plan,
        ResearchCollectionResult collection,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(collection);

        if (collection.Sources.Count == 0)
        {
            _logger.LogWarning("AnalysisAgent 收到空來源清單，略過分析主題「{Topic}」。", plan.NormalizedTopic);
            return CreateInsufficientDataResult([], plan.NormalizedTopic);
        }

        _logger.LogInformation(
            "AnalysisAgent 開始分析主題「{Topic}」，原始來源 {SourceCount} 筆。",
            plan.NormalizedTopic,
            collection.Sources.Count);

        // Step 1：確定性規則評估（可信度基準與護欄 + 多層去重）
        var credibilityAssessments = collection.Sources
            .Select(s => _credibilityEvaluator.Evaluate(s))
            .ToList();

        var dedupDecisions = _sourceDeduplicator.Deduplicate(collection.Sources, credibilityAssessments);

        // Step 2：Stage A — 透過 LLM 批次產生繁體中文摘要、語意去重補充與可信度校準
        var llmAssessmentsByIndex = await RunSourceAssessmentStageAsync(
            plan,
            collection.Sources,
            credibilityAssessments,
            dedupDecisions,
            cancellationToken);

        var analyzedSources = BuildAnalyzedSources(
            collection.Sources,
            credibilityAssessments,
            dedupDecisions,
            llmAssessmentsByIndex);

        EnsureAtLeastOneActiveSource(analyzedSources, credibilityAssessments);

        var activeSources = SelectActiveSourcesForDeepAnalysis(analyzedSources);
        var duplicateCount = analyzedSources.Count(s => s.IsDuplicate);

        _logger.LogInformation(
            "AnalysisAgent 完成階段 A 整理：總計 {TotalCount} 筆、重複 {DuplicateCount} 筆、進入深度分析 {ActiveCount} 筆（高={HighCount}、中={MediumCount}、低={LowCount}）。",
            analyzedSources.Count,
            duplicateCount,
            activeSources.Count,
            analyzedSources.Count(s => s.Credibility == CredibilityLevel.High),
            analyzedSources.Count(s => s.Credibility == CredibilityLevel.Medium),
            analyzedSources.Count(s => s.Credibility == CredibilityLevel.Low));

        if (activeSources.Count == 0)
        {
            _logger.LogWarning("主題「{Topic}」無任何成功抓取之有效來源，略過階段 B 深度分析。", plan.NormalizedTopic);
            return CreateInsufficientDataResult(analyzedSources, plan.NormalizedTopic);
        }

        // Step 3：Stage B — 僅使用去重後之有效來源進行深度分析（FR11、FR16–FR19）
        var deepAnalysis = await RunDeepAnalysisStageAsync(
            plan,
            collection,
            activeSources,
            cancellationToken);

        var keyFindings = (deepAnalysis.KeyFindings ?? [])
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Select(f => f.Trim())
            .ToList();

        return new AnalysisResult(
            AnalyzedSources: analyzedSources,
            ExecutiveSummary: deepAnalysis.ExecutiveSummary?.Trim() ?? string.Empty,
            KeyFindings: keyFindings,
            TechnicalAnalysis: deepAnalysis.TechnicalAnalysis?.Trim() ?? string.Empty,
            TechnicalComparison: deepAnalysis.TechnicalComparison?.Trim() ?? string.Empty,
            TrendAnalysis: deepAnalysis.TrendAnalysis?.Trim() ?? string.Empty,
            RecentDevelopments: deepAnalysis.RecentDevelopments?.Trim() ?? string.Empty);
    }

    private async Task<Dictionary<int, SourceAssessmentPayload>> RunSourceAssessmentStageAsync(
        ResearchPlan plan,
        IReadOnlyList<CollectedSourceDraft> sources,
        IReadOnlyList<CredibilityAssessment> credibilityAssessments,
        IReadOnlyList<DeduplicationDecision> dedupDecisions,
        CancellationToken cancellationToken)
    {
        var succeededIndices = Enumerable.Range(0, sources.Count)
            .Where(i => sources[i].FetchStatus == SourceFetchStatus.Succeeded)
            .ToList();

        var results = new Dictionary<int, SourceAssessmentPayload>();
        if (succeededIndices.Count == 0)
        {
            return results;
        }

        var batchSize = Math.Clamp(_options.SourceAssessmentBatchSize, 1, 20);
        var maxSnippetChars = Math.Clamp(_options.MaxSnippetCharsForPrompt, 150, 2000);

        for (var offset = 0; offset < succeededIndices.Count; offset += batchSize)
        {
            var batchIndices = succeededIndices.Skip(offset).Take(batchSize).ToList();
            var serializedBatch = JsonSerializer.Serialize(
                batchIndices.Select(i =>
                {
                    var s = sources[i];
                    var cred = credibilityAssessments[i];
                    var dedup = dedupDecisions[i];
                    return new
                    {
                        sourceIndex = i,
                        sourceType = s.SourceType.ToString(),
                        title = s.Title,
                        url = s.Url,
                        publishedAt = s.PublishedAt?.ToString("yyyy-MM-dd"),
                        snippet = Truncate(s.RawSnippet, maxSnippetChars),
                        baselineCredibility = cred.BaselineLevel.ToString(),
                        baselineReason = cred.Reason,
                        ruleIsDuplicate = dedup.IsDuplicate,
                        ruleDuplicateOfIndex = dedup.DuplicateOfIndex
                    };
                }),
                PromptJsonOptions);

            var userPrompt = $"""
                研究主題：{plan.NormalizedTopic}
                研究目標：{plan.ResearchObjective}

                待整理資料來源批次（共 {batchIndices.Count} 筆）：
                {serializedBatch}

                請為以上來源產出精簡繁體中文摘要、可信度評估與去重標記。
                """;

            var payload = await _llmClient.CompleteJsonAsync<SourceAssessmentBatchPayload>(
                SourceAssessmentSystemPrompt,
                userPrompt,
                new LlmRequestOptions(Temperature: 0.2f, RequireJsonObject: true),
                cancellationToken);

            foreach (var item in payload.SourceAssessments ?? [])
            {
                if (item.SourceIndex >= 0 && item.SourceIndex < sources.Count && !results.ContainsKey(item.SourceIndex))
                {
                    results[item.SourceIndex] = item;
                }
            }
        }

        return results;
    }

    private List<AnalyzedSourceItem> BuildAnalyzedSources(
        IReadOnlyList<CollectedSourceDraft> sources,
        IReadOnlyList<CredibilityAssessment> credibilityAssessments,
        IReadOnlyList<DeduplicationDecision> dedupDecisions,
        Dictionary<int, SourceAssessmentPayload> llmAssessmentsByIndex)
    {
        var analyzedSources = new List<AnalyzedSourceItem>(sources.Count);

        for (var i = 0; i < sources.Count; i++)
        {
            var source = sources[i];
            var baseline = credibilityAssessments[i];
            var dedup = dedupDecisions[i];

            if (source.FetchStatus == SourceFetchStatus.Failed)
            {
                var failureSummary = string.IsNullOrWhiteSpace(source.ErrorNote)
                    ? "來源抓取失敗，無法取得內容。"
                    : $"來源抓取失敗：{source.ErrorNote.Trim()}";

                analyzedSources.Add(new AnalyzedSourceItem(
                    Source: source,
                    Credibility: CredibilityLevel.Low,
                    IsDuplicate: dedup.IsDuplicate,
                    Summary: failureSummary,
                    CredibilityReason: baseline.Reason,
                    DuplicateOfIndex: dedup.DuplicateOfIndex));
                continue;
            }

            llmAssessmentsByIndex.TryGetValue(i, out var llmItem);

            var llmSuggestedCredibility = ParseCredibilityOrNull(llmItem?.Credibility);
            var calibratedCredibility = _credibilityEvaluator.Calibrate(baseline, llmSuggestedCredibility);

            var isDuplicate = dedup.IsDuplicate;
            var duplicateOfIndex = dedup.DuplicateOfIndex;

            if (!isDuplicate &&
                _options.EnableLlmSemanticDeduplication &&
                llmItem?.IsDuplicate == true)
            {
                var candidateTarget = ValidateDuplicateOfIndex(llmItem.DuplicateOfIndex, i, sources.Count);
                // 若未指定合法主來源或指向一個已確定重複之項目，僅於目標有效且未造成循環時採納
                if (!candidateTarget.HasValue || !dedupDecisions[candidateTarget.Value].IsDuplicate)
                {
                    isDuplicate = true;
                    duplicateOfIndex = candidateTarget;
                }
            }

            var summary = !string.IsNullOrWhiteSpace(llmItem?.Summary)
                ? llmItem.Summary.Trim()
                : Truncate(source.RawSnippet, 300);

            analyzedSources.Add(new AnalyzedSourceItem(
                Source: source,
                Credibility: calibratedCredibility,
                IsDuplicate: isDuplicate,
                Summary: summary,
                CredibilityReason: baseline.Reason,
                DuplicateOfIndex: duplicateOfIndex));
        }

        return analyzedSources;
    }

    private static void EnsureAtLeastOneActiveSource(
        List<AnalyzedSourceItem> analyzedSources,
        IReadOnlyList<CredibilityAssessment> credibilityAssessments)
    {
        var hasActive = analyzedSources.Any(s => !s.IsDuplicate && s.Source.FetchStatus == SourceFetchStatus.Succeeded);
        if (hasActive)
        {
            return;
        }

        var bestIndex = Enumerable.Range(0, analyzedSources.Count)
            .Where(i => analyzedSources[i].Source.FetchStatus == SourceFetchStatus.Succeeded)
            .OrderByDescending(i => credibilityAssessments[i].Score)
            .ThenBy(i => i)
            .Cast<int?>()
            .FirstOrDefault();

        if (bestIndex.HasValue)
        {
            var idx = bestIndex.Value;
            analyzedSources[idx] = analyzedSources[idx] with
            {
                IsDuplicate = false,
                DuplicateOfIndex = null
            };
        }
    }

    private List<AnalyzedSourceItem> SelectActiveSourcesForDeepAnalysis(List<AnalyzedSourceItem> analyzedSources)
    {
        var maxForDeep = Math.Clamp(_options.MaxSourcesForDeepAnalysis, 1, 30);

        return analyzedSources
            .Where(s => !s.IsDuplicate && s.Source.FetchStatus == SourceFetchStatus.Succeeded)
            .OrderByDescending(s => (int)s.Credibility)
            .ThenByDescending(s => s.Source.PublishedAt ?? DateTimeOffset.MinValue)
            .Take(maxForDeep)
            .ToList();
    }

    private async Task<DeepAnalysisPayload> RunDeepAnalysisStageAsync(
        ResearchPlan plan,
        ResearchCollectionResult collection,
        IReadOnlyList<AnalyzedSourceItem> activeSources,
        CancellationToken cancellationToken)
    {
        var sourcesBlock = new StringBuilder();
        for (var i = 0; i < activeSources.Count; i++)
        {
            var item = activeSources[i];
            var published = item.Source.PublishedAt.HasValue
                ? item.Source.PublishedAt.Value.ToString("yyyy-MM-dd")
                : "未知日期";
            sourcesBlock.AppendLine(
                $"[{i + 1}] {item.Source.Title} | 類型：{item.Source.SourceType.ToDisplayName()} | 可信度：{item.Credibility.ToDisplayName()}（{item.CredibilityReason ?? "一般評估"}） | 發布日期：{published} | 網址：{item.Source.Url}");
            sourcesBlock.AppendLine($"    摘要：{item.Summary}");
        }

        var partialFailureNotice = collection.HasPartialFailures && collection.FailedSourceNotes.Count > 0
            ? $"\n部分資料來源未能取得（分析時請注意資料涵蓋範圍）：{string.Join("；", collection.FailedSourceNotes)}"
            : string.Empty;

        var userPrompt = $"""
            研究主題：{plan.NormalizedTopic}
            研究目標：{plan.ResearchObjective}
            子問題：{string.Join("；", plan.SubQuestions)}
            {partialFailureNotice}

            以下為去重並完成可信度評估後的有效資料來源（共 {activeSources.Count} 筆，已依可信度與時間排序）：
            {sourcesBlock}

            請依據以上有效來源產出執行摘要、最新消息整理、關鍵發現、技術分析、技術比較與趨勢分析。
            """;

        return await _llmClient.CompleteJsonAsync<DeepAnalysisPayload>(
            DeepAnalysisSystemPrompt,
            userPrompt,
            new LlmRequestOptions(Temperature: 0.25f, RequireJsonObject: true),
            cancellationToken);
    }

    private static AnalysisResult CreateInsufficientDataResult(
        IReadOnlyList<AnalyzedSourceItem> analyzedSources,
        string topic)
    {
        var message = $"目前針對主題「{topic}」缺乏足夠的有效資料來源，系統不產生未經佐證之技術結論。";
        return new AnalysisResult(
            AnalyzedSources: analyzedSources,
            ExecutiveSummary: message,
            KeyFindings: [],
            TechnicalAnalysis: message,
            TechnicalComparison: string.Empty,
            TrendAnalysis: string.Empty,
            RecentDevelopments: string.Empty);
    }

    private static CredibilityLevel? ParseCredibilityOrNull(string? raw)
    {
        if (Enum.TryParse<CredibilityLevel>(raw?.Trim(), ignoreCase: true, out var parsed) &&
            parsed != CredibilityLevel.Unassessed)
        {
            return parsed;
        }

        return null;
    }

    private static int? ValidateDuplicateOfIndex(int? candidate, int currentIndex, int totalCount)
    {
        if (!candidate.HasValue)
        {
            return null;
        }

        var value = candidate.Value;
        return value >= 0 && value < totalCount && value != currentIndex ? value : null;
    }

    private static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength] + "...";
    }

    private sealed class SourceAssessmentBatchPayload
    {
        public List<SourceAssessmentPayload>? SourceAssessments { get; set; }
    }

    private sealed class SourceAssessmentPayload
    {
        public int SourceIndex { get; set; }
        public string? Credibility { get; set; }
        public bool IsDuplicate { get; set; }
        public int? DuplicateOfIndex { get; set; }
        public string? Summary { get; set; }
    }

    private sealed class DeepAnalysisPayload
    {
        public string? ExecutiveSummary { get; set; }
        public string? RecentDevelopments { get; set; }
        public List<string>? KeyFindings { get; set; }
        public string? TechnicalAnalysis { get; set; }
        public string? TechnicalComparison { get; set; }
        public string? TrendAnalysis { get; set; }
    }
}
