using System.Text.Json;
using myFirstDotnetProject.Agents.Interfaces;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Services.Interfaces;

namespace myFirstDotnetProject.Agents;

public class ResearchAgent : IResearchAgent
{
    private const string SystemPrompt = """
        你是 SAP Intelligence Hub 的 Research Agent，專精於 SAP ERP、SAP S/4HANA、SAP BTP、SAP Joule、ABAP Cloud、CAP、Fiori 等 SAP 技術領域。
        你的任務是根據研究計畫，整理來自多個 SAP 資料來源類別的研究素材清單。

        重要規則：
        1. 語言以繁體中文為主，保留英文技術名詞。
        2. 僅輸出合法 JSON 物件，不要加上額外解說文字。
        3. sourceType 只能使用以下值之一：SapOfficialWebsite、SapOfficialDocs、SapCommunity、YouTube、TechForum、TechNews、Other。
        4. url 請填寫對應平台的公開官方網址或明確可信入口（例如 https://www.sap.com、https://help.sap.com、https://community.sap.com、https://developers.sap.com、https://www.youtube.com/@SAP 等），切勿編造不存在的假深層文章連結。
        5. 若該主題與 SAP 完全無關或資料不足，sources 請回傳空陣列，不要編造不實內容。

        回傳 JSON 格式：
        {
          "sources": [
            {
              "sourceType": "SapOfficialDocs",
              "title": "資料標題",
              "url": "https://help.sap.com",
              "publishedDate": "2025-01-01 或 null",
              "rawSnippet": "該來源與研究主題相關的重點資訊摘要（繁體中文，100-200字）"
            }
          ],
          "failedSourceNotes": []
        }
        """;

    private readonly ILlmClientService _llmClient;
    private readonly ILogger<ResearchAgent> _logger;

    public ResearchAgent(ILlmClientService llmClient, ILogger<ResearchAgent> logger)
    {
        _llmClient = llmClient;
        _logger = logger;
    }

    public async Task<ResearchCollectionResult> CollectAsync(
        ResearchPlan plan,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var userPrompt = $"""
            研究主題：{plan.NormalizedTopic}
            研究目標：{plan.ResearchObjective}
            子問題：{string.Join("；", plan.SubQuestions)}
            搜尋關鍵字：{string.Join(", ", plan.SearchKeywords)}

            請針對此研究主題整理 4 至 6 筆涵蓋不同來源類別（如 SAP 官方文件、SAP 官方網站、SAP Community、技術論壇、科技新聞、YouTube）的研究素材。
            """;

        _logger.LogInformation("ResearchAgent 開始蒐集主題「{Topic}」之研究素材。", plan.NormalizedTopic);

        var payload = await _llmClient.CompleteJsonAsync<ResearchAgentPayload>(
            SystemPrompt,
            userPrompt,
            new LlmRequestOptions(Temperature: 0.2f),
            cancellationToken);

        var drafts = new List<CollectedSourceDraft>();
        foreach (var item in payload.Sources ?? [])
        {
            if (string.IsNullOrWhiteSpace(item.Title))
            {
                continue;
            }

            var sourceType = ParseSourceType(item.SourceType);
            var url = NormalizeUrl(item.Url, sourceType);
            DateTimeOffset? publishedAt = DateTimeOffset.TryParse(item.PublishedDate, out var parsedDate)
                ? parsedDate.ToUniversalTime()
                : null;

            drafts.Add(new CollectedSourceDraft(
                SourceType: sourceType,
                Title: Truncate(item.Title.Trim(), 500),
                Url: Truncate(url, 2048),
                PublishedAt: publishedAt,
                FetchStatus: SourceFetchStatus.Succeeded,
                RawSnippet: item.RawSnippet?.Trim() ?? string.Empty));
        }

        var failedNotes = (payload.FailedSourceNotes ?? [])
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => n.Trim())
            .ToList();

        _logger.LogInformation(
            "ResearchAgent 完成素材蒐集，共取得 {Count} 筆來源，失敗註記 {FailedCount} 筆。",
            drafts.Count,
            failedNotes.Count);

        return new ResearchCollectionResult(
            Sources: drafts,
            FailedSourceNotes: failedNotes,
            HasPartialFailures: failedNotes.Count > 0);
    }

    private static DataSourceType ParseSourceType(string? raw)
    {
        if (Enum.TryParse<DataSourceType>(raw?.Trim(), ignoreCase: true, out var parsed))
        {
            return parsed;
        }

        return DataSourceType.Other;
    }

    private static string NormalizeUrl(string? url, DataSourceType sourceType)
    {
        if (!string.IsNullOrWhiteSpace(url) &&
            Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return uri.ToString();
        }

        return sourceType switch
        {
            DataSourceType.SapOfficialWebsite => "https://www.sap.com",
            DataSourceType.SapOfficialDocs => "https://help.sap.com",
            DataSourceType.SapCommunity => "https://community.sap.com",
            DataSourceType.YouTube => "https://www.youtube.com/@SAP",
            DataSourceType.TechForum => "https://community.sap.com/t5/technology-q-a/qa-p/technology-questions",
            DataSourceType.TechNews => "https://news.sap.com",
            _ => "https://www.sap.com"
        };
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    private sealed class ResearchAgentPayload
    {
        public List<SourceItemPayload>? Sources { get; set; }
        public List<string>? FailedSourceNotes { get; set; }
    }

    private sealed class SourceItemPayload
    {
        public string? SourceType { get; set; }
        public string? Title { get; set; }
        public string? Url { get; set; }
        public string? PublishedDate { get; set; }
        public string? RawSnippet { get; set; }
    }
}
