using System.Text;
using myFirstDotnetProject.Agents.Interfaces;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Services.Interfaces;

namespace myFirstDotnetProject.Agents;

public class ReportAgent : IReportAgent
{
    private const string SystemPrompt = """
        你是 SAP Intelligence Hub 的 Report Agent。
        請根據研究計畫與 Analysis Agent 的分析結果，撰寫一份結構清晰、專業且具可追溯來源引用的繁體中文 Markdown 研究報告。

        撰寫規範：
        1. 全文使用繁體中文，保留 SAP 專有名詞與英文技術術語（如 SAP S/4HANA、BTP、Clean Core、Joule、ABAP Cloud 等）。
        2. 直接輸出 Markdown 內容，不要用 ```markdown 程式碼區塊包裹整份報告。
        3. 依據研究主題動態安排合適的章節（建議涵蓋：執行摘要、近期發展與關鍵發現、技術分析、技術比較、趨勢分析與導入建議、資料來源引用）。
        4. 在「資料來源引用」章節中，清楚列出所引用的來源標題、來源類型、可信度與網址，方便讀者追溯。
        5. 不可編造輸入資料中不存在的數據或網址。
        """;

    private readonly ILlmClientService _llmClient;
    private readonly ILogger<ReportAgent> _logger;

    public ReportAgent(ILlmClientService llmClient, ILogger<ReportAgent> logger)
    {
        _llmClient = llmClient;
        _logger = logger;
    }

    public async Task<ReportResult> GenerateReportAsync(
        ResearchPlan plan,
        AnalysisResult analysis,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(analysis);

        var sourcesBlock = new StringBuilder();
        var activeSources = analysis.AnalyzedSources
            .Where(s => !s.IsDuplicate && s.Source.FetchStatus == SourceFetchStatus.Succeeded)
            .OrderByDescending(s => (int)s.Credibility)
            .ThenByDescending(s => s.Source.PublishedAt ?? DateTimeOffset.MinValue)
            .ToList();
        for (var i = 0; i < activeSources.Count; i++)
        {
            var item = activeSources[i];
            var published = item.Source.PublishedAt.HasValue
                ? item.Source.PublishedAt.Value.ToString("yyyy-MM-dd")
                : "未知日期";
            sourcesBlock.AppendLine(
                $"- [{i + 1}] {item.Source.Title} | 類型：{item.Source.SourceType.ToDisplayName()} | 可信度：{item.Credibility.ToDisplayName()} | 發布日期：{published} | 網址：{item.Source.Url} | 摘要：{item.Summary}");
        }

        var recentDevelopmentsBlock = string.IsNullOrWhiteSpace(analysis.RecentDevelopments)
            ? "（本次蒐集來源中無特定近期動態摘要，請依關鍵發現整合）"
            : analysis.RecentDevelopments;

        var userPrompt = $"""
            研究主題：{plan.NormalizedTopic}
            研究目標：{plan.ResearchObjective}
            建議章節：{string.Join("、", plan.RecommendedSections)}

            【執行摘要】
            {analysis.ExecutiveSummary}

            【最新消息整理】
            {recentDevelopmentsBlock}

            【關鍵發現】
            {string.Join("\n", analysis.KeyFindings.Select(f => $"- {f}"))}

            【技術分析】
            {analysis.TechnicalAnalysis}

            【技術比較】
            {analysis.TechnicalComparison}

            【趨勢分析】
            {analysis.TrendAnalysis}

            【可引用資料來源】
            {sourcesBlock}

            請整合以上內容產出完整的研究報告（Markdown 格式）。
            """;

        _logger.LogInformation("ReportAgent 開始撰寫主題「{Topic}」之研究報告。", plan.NormalizedTopic);

        var markdown = await _llmClient.CompleteAsync(
            SystemPrompt,
            userPrompt,
            new LlmRequestOptions(Temperature: 0.35f),
            cancellationToken);

        var sectionTitles = ExtractHeadings(markdown);

        return new ReportResult(
            ReportMarkdown: markdown.Trim(),
            SectionTitles: sectionTitles);
    }

    private static IReadOnlyList<string> ExtractHeadings(string markdown)
    {
        return markdown
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("## ", StringComparison.Ordinal))
            .Select(line => line[3..].Trim())
            .ToList();
    }
}
