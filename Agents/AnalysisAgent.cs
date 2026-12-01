using System.Text.Json;
using myFirstDotnetProject.Agents.Interfaces;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Services.Interfaces;

namespace myFirstDotnetProject.Agents;

public class AnalysisAgent : IAnalysisAgent
{
    private const string SystemPrompt = """
        你是 SAP Intelligence Hub 的 Analysis Agent。
        你的任務是整理 Research Agent 蒐集到的資料、辨識重複項目、評估每個來源的可信度（High、Medium、Low），並產出結構化的技術分析、技術比較與趨勢分析。

        重要規則：
        1. 語言以繁體中文為主，保留英文技術名詞。
        2. 僅輸出合法 JSON 物件，不要加上額外說明。
        3. credibility 只能是 High、Medium 或 Low（SAP 官方網站與官方文件通常為 High，官方社群與主流科技媒體通常為 Medium，一般論壇或未驗證來源為 Low）。
        4. sourceIndex 必須對應輸入來源陣列的索引值（從 0 開始）。

        回傳 JSON 格式：
        {
          "sourceAssessments": [
            {
              "sourceIndex": 0,
              "credibility": "High",
              "isDuplicate": false,
              "summary": "精簡繁體中文摘要"
            }
          ],
          "executiveSummary": "整體研究核心結論摘要（繁體中文）",
          "keyFindings": ["關鍵發現 1", "關鍵發現 2", "關鍵發現 3"],
          "technicalAnalysis": "技術原理、架構特色與應用場景分析（繁體中文）",
          "technicalComparison": "相關技術、版本或 SAP 產品比較（繁體中文）",
          "trendAnalysis": "近期動態與未來發展趨勢分析（繁體中文）"
        }
        """;

    private readonly ILlmClientService _llmClient;
    private readonly ILogger<AnalysisAgent> _logger;

    public AnalysisAgent(ILlmClientService llmClient, ILogger<AnalysisAgent> logger)
    {
        _llmClient = llmClient;
        _logger = logger;
    }

    public async Task<AnalysisResult> AnalyzeAsync(
        ResearchPlan plan,
        ResearchCollectionResult collection,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(collection);

        var serializedSources = JsonSerializer.Serialize(
            collection.Sources.Select((s, index) => new
            {
                sourceIndex = index,
                sourceType = s.SourceType.ToString(),
                title = s.Title,
                url = s.Url,
                publishedAt = s.PublishedAt?.ToString("yyyy-MM-dd"),
                snippet = s.RawSnippet
            }),
            new JsonSerializerOptions { WriteIndented = true });

        var userPrompt = $"""
            研究主題：{plan.NormalizedTopic}
            研究目標：{plan.ResearchObjective}
            子問題：{string.Join("；", plan.SubQuestions)}

            蒐集到的原始資料來源：
            {serializedSources}

            請完成來源可信度評估、去重標記與深度技術分析。
            """;

        _logger.LogInformation(
            "AnalysisAgent 開始分析主題「{Topic}」，共 {SourceCount} 筆來源。",
            plan.NormalizedTopic,
            collection.Sources.Count);

        var payload = await _llmClient.CompleteJsonAsync<AnalysisAgentPayload>(
            SystemPrompt,
            userPrompt,
            new LlmRequestOptions(Temperature: 0.25f),
            cancellationToken);

        var assessmentByIndex = (payload.SourceAssessments ?? [])
            .GroupBy(a => a.SourceIndex)
            .ToDictionary(g => g.Key, g => g.First());

        var analyzedSources = new List<AnalyzedSourceItem>(collection.Sources.Count);
        for (var i = 0; i < collection.Sources.Count; i++)
        {
            var source = collection.Sources[i];
            if (assessmentByIndex.TryGetValue(i, out var assessment))
            {
                analyzedSources.Add(new AnalyzedSourceItem(
                    Source: source,
                    Credibility: ParseCredibility(assessment.Credibility, source.SourceType),
                    IsDuplicate: assessment.IsDuplicate,
                    Summary: string.IsNullOrWhiteSpace(assessment.Summary) ? source.RawSnippet : assessment.Summary.Trim()));
            }
            else
            {
                analyzedSources.Add(new AnalyzedSourceItem(
                    Source: source,
                    Credibility: DefaultCredibility(source.SourceType),
                    IsDuplicate: false,
                    Summary: source.RawSnippet));
            }
        }

        var keyFindings = (payload.KeyFindings ?? [])
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Select(f => f.Trim())
            .ToList();

        return new AnalysisResult(
            AnalyzedSources: analyzedSources,
            ExecutiveSummary: payload.ExecutiveSummary?.Trim() ?? string.Empty,
            KeyFindings: keyFindings,
            TechnicalAnalysis: payload.TechnicalAnalysis?.Trim() ?? string.Empty,
            TechnicalComparison: payload.TechnicalComparison?.Trim() ?? string.Empty,
            TrendAnalysis: payload.TrendAnalysis?.Trim() ?? string.Empty);
    }

    private static CredibilityLevel ParseCredibility(string? raw, DataSourceType fallbackSourceType)
    {
        if (Enum.TryParse<CredibilityLevel>(raw?.Trim(), ignoreCase: true, out var parsed) &&
            parsed != CredibilityLevel.Unassessed)
        {
            return parsed;
        }

        return DefaultCredibility(fallbackSourceType);
    }

    private static CredibilityLevel DefaultCredibility(DataSourceType sourceType) => sourceType switch
    {
        DataSourceType.SapOfficialWebsite or DataSourceType.SapOfficialDocs => CredibilityLevel.High,
        DataSourceType.SapCommunity or DataSourceType.TechNews => CredibilityLevel.Medium,
        _ => CredibilityLevel.Low
    };

    private sealed class AnalysisAgentPayload
    {
        public List<SourceAssessmentPayload>? SourceAssessments { get; set; }
        public string? ExecutiveSummary { get; set; }
        public List<string>? KeyFindings { get; set; }
        public string? TechnicalAnalysis { get; set; }
        public string? TechnicalComparison { get; set; }
        public string? TrendAnalysis { get; set; }
    }

    private sealed class SourceAssessmentPayload
    {
        public int SourceIndex { get; set; }
        public string? Credibility { get; set; }
        public bool IsDuplicate { get; set; }
        public string? Summary { get; set; }
    }
}
