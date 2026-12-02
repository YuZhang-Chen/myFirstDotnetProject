using System.Text;
using Microsoft.Extensions.Options;
using myFirstDotnetProject.Agents.Interfaces;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.Interfaces;
using myFirstDotnetProject.Services.Reporting.Interfaces;

namespace myFirstDotnetProject.Agents;

public class ReportAgent : IReportAgent
{
    private const string SystemPrompt = """
        你是 SAP Intelligence Hub 的 Report Agent，專精於撰寫企業級 SAP 技術研究報告。
        請根據研究計畫與 Analysis Agent 的分析結果，撰寫一份結構嚴謹、內容詳盡、具可追溯來源引用的繁體中文 Markdown 研究報告。

        撰寫規範：
        1. 語言風格（NFR09）：全文使用繁體中文，精準保留 SAP 專有名詞與英文技術術語（如 SAP S/4HANA、SAP BTP、Clean Core、Joule、ABAP Cloud、RAP、CAP、SAP Datasphere 等）。
        2. 輸出格式：直接輸出純 Markdown 內容，切勿使用 ```markdown 程式碼區塊包裹整份報告；主標題使用單一 `#`，各主要章節使用 `##`，子章節使用 `###`。
        3. 動態章節（FR15–FR19）：依研究主題與建議章節動態規劃報告架構，確保涵蓋：
           - 執行摘要與關鍵發現
           - 近期發展動態（FR16）
           - 技術架構、原理與核心應用分析（FR17）
           - 技術與方案比較（FR18，優先以 Markdown 表格呈現比較維度）
           - 發展趨勢與企業導入建議（FR19）
        4. 可追溯引用（FR13 / NFR04）：在論述事證、數據或技術特性時，以行內編號（如 `[1]`、`[2]`）對應輸入的「可引用資料來源」清單。
        5. 禁止幻覺：絕對不可編造輸入資料中不存在的數據、版本號、發布日期或網址；若資料有限，請誠實說明研究範圍與限制。
        6. 文末「資料來源引用」表格將由系統依據實際引用來源自動補齊，請將篇幅專注於高品質的技術分析與見解撰寫。
        """;

    private readonly ILlmClientService _llmClient;
    private readonly IReportMarkdownPostProcessor _postProcessor;
    private readonly ReportOptions _options;
    private readonly ILogger<ReportAgent> _logger;

    public ReportAgent(
        ILlmClientService llmClient,
        IReportMarkdownPostProcessor postProcessor,
        IOptions<ReportOptions> options,
        ILogger<ReportAgent> logger)
    {
        _llmClient = llmClient;
        _postProcessor = postProcessor;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<ReportResult> GenerateReportAsync(
        ResearchPlan plan,
        AnalysisResult analysis,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(analysis);

        var maxSources = Math.Max(1, _options.MaxSourcesInPrompt);
        var activeSources = analysis.AnalyzedSources
            .Where(s => !s.IsDuplicate && s.Source.FetchStatus == SourceFetchStatus.Succeeded)
            .OrderByDescending(s => (int)s.Credibility)
            .ThenByDescending(s => s.Source.PublishedAt ?? DateTimeOffset.MinValue)
            .Take(maxSources)
            .ToList();

        var userPrompt = BuildUserPrompt(plan, analysis, activeSources);

        _logger.LogInformation(
            "ReportAgent 開始撰寫主題「{Topic}」之研究報告（有效引用來源：{ActiveCount} 筆）。",
            plan.NormalizedTopic,
            activeSources.Count);

        var rawMarkdown = await _llmClient.CompleteAsync(
            SystemPrompt,
            userPrompt,
            new LlmRequestOptions(
                Temperature: _options.Temperature,
                MaxOutputTokens: _options.MaxOutputTokens > 0 ? _options.MaxOutputTokens : null),
            cancellationToken);

        var result = _postProcessor.Process(
            rawMarkdown,
            plan.NormalizedTopic,
            activeSources,
            _options.AppendDeterministicReferencesSection);

        _logger.LogInformation(
            "ReportAgent 完成主題「{Topic}」報告撰寫，共產出 {SectionCount} 個主要章節、{Length} 字元。",
            plan.NormalizedTopic,
            result.SectionTitles.Count,
            result.ReportMarkdown.Length);

        return result;
    }

    private static string BuildUserPrompt(
        ResearchPlan plan,
        AnalysisResult analysis,
        IReadOnlyList<AnalyzedSourceItem> activeSources)
    {
        var sourcesBlock = new StringBuilder();
        if (activeSources.Count == 0)
        {
            sourcesBlock.AppendLine("（目前無有效外部來源可引用，請保守彙整既有分析並明確說明資料限制，切勿虛構來源與數據。）");
        }
        else
        {
            for (var i = 0; i < activeSources.Count; i++)
            {
                var item = activeSources[i];
                var published = item.Source.PublishedAt.HasValue
                    ? item.Source.PublishedAt.Value.ToString("yyyy-MM-dd")
                    : "未知日期";
                var reasonPart = string.IsNullOrWhiteSpace(item.CredibilityReason)
                    ? string.Empty
                    : $"（{item.CredibilityReason}）";

                sourcesBlock.AppendLine(
                    $"- [{i + 1}] {item.Source.Title} | 類型：{item.Source.SourceType.ToDisplayName()} | 可信度：{item.Credibility.ToDisplayName()}{reasonPart} | 發布日期：{published} | 網址：{item.Source.Url} | 摘要：{item.Summary}");
            }
        }

        var subQuestionsBlock = plan.SubQuestions.Count > 0
            ? string.Join("\n", plan.SubQuestions.Select((q, idx) => $"{idx + 1}. {q}"))
            : "（無額外子問題）";

        var recommendedSections = plan.RecommendedSections
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();
        var sectionsText = recommendedSections.Count > 0
            ? string.Join("、", recommendedSections)
            : "執行摘要、最新發展動態、技術架構與核心分析、方案與產品比較、發展趨勢與企業導入建議";

        var recentDevelopmentsBlock = string.IsNullOrWhiteSpace(analysis.RecentDevelopments)
            ? "（本次蒐集來源中無特定近期動態摘要，請依關鍵發現與來源時間軸整合說明）"
            : analysis.RecentDevelopments;

        var keyFindingsBlock = analysis.KeyFindings.Count > 0
            ? string.Join("\n", analysis.KeyFindings.Select(f => $"- {f}"))
            : "- （無獨立條列之關鍵發現，請由執行摘要與技術分析歸納）";

        return $"""
            研究主題：{plan.NormalizedTopic}
            原始提問：{plan.OriginalTopic}
            研究目標：{plan.ResearchObjective}
            建議動態章節：{sectionsText}

            【子研究問題】
            {subQuestionsBlock}

            【執行摘要】
            {analysis.ExecutiveSummary}

            【最新消息整理（FR16）】
            {recentDevelopmentsBlock}

            【關鍵發現】
            {keyFindingsBlock}

            【技術分析（FR17）】
            {analysis.TechnicalAnalysis}

            【技術比較（FR18）】
            {analysis.TechnicalComparison}

            【趨勢分析（FR19）】
            {analysis.TrendAnalysis}

            【可引用資料來源（共 {activeSources.Count} 筆，已排除重複與失敗來源並依可信度排序）】
            {sourcesBlock}

            請整合以上資料，撰寫一份完整、深入且結構清晰的繁體中文 Markdown 研究報告（正文請使用 `[1]`、`[2]` 等行內引用標記對應上述來源）。
            """;
    }
}
