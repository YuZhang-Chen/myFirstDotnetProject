namespace myFirstDotnetProject.Options;

public class ResearchDataSourcesOptions
{
    public const string SectionName = "ResearchDataSources";

    /// <summary>
    /// 網路搜尋 API 提供者：None、Tavily。
    /// </summary>
    public string WebSearchProvider { get; set; } = "None";

    public string WebSearchApiKey { get; set; } = string.Empty;

    public string YouTubeApiKey { get; set; } = string.Empty;

    public int HttpTimeoutSeconds { get; set; } = 15;

    public int MaxResultsPerSource { get; set; } = 4;

    public int MaxTotalSources { get; set; } = 18;

    /// <summary>
    /// FR09 優先蒐集近期資訊的天數窗口（預設 365 天）。
    /// </summary>
    public int RecentDaysWindow { get; set; } = 365;

    /// <summary>
    /// 若近期來源少於此門檻，將保留或補充歷史資料。
    /// </summary>
    public int MinRecentSourcesBeforeHistoricalFallback { get; set; } = 3;

    public bool EnableWebSearch { get; set; } = true;

    public bool EnableSapHelpPortal { get; set; } = true;

    public bool EnableSapRss { get; set; } = true;

    public bool EnableStackOverflow { get; set; } = true;

    public bool EnableGoogleNewsRss { get; set; } = true;

    public bool EnableYouTube { get; set; } = true;

    public string UserAgent { get; set; } = "SAPIntelligenceHub/1.0 (+https://sap-intelligence-hub.local)";

    public string ResolvedWebSearchProvider
    {
        get
        {
            var provider = WebSearchProvider?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(provider) ||
                string.Equals(provider, "None", StringComparison.OrdinalIgnoreCase))
            {
                return "None";
            }

            return provider;
        }
    }

    public bool HasWebSearchKey =>
        EnableWebSearch &&
        !string.Equals(ResolvedWebSearchProvider, "None", StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(WebSearchApiKey);

    public bool HasYouTubeApiKey =>
        EnableYouTube && !string.IsNullOrWhiteSpace(YouTubeApiKey);
}
