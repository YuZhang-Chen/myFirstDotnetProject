using Microsoft.Extensions.Options;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.Analysis.Interfaces;
using myFirstDotnetProject.Services.Analysis.Models;

namespace myFirstDotnetProject.Services.Analysis;

public class CredibilityEvaluator : ICredibilityEvaluator
{
    private static readonly string[] OfficialSapDocHosts =
    [
        "help.sap.com",
        "developers.sap.com",
        "learning.sap.com",
        "api.sap.com",
        "discovery-center.cloud.sap",
        "me.sap.com"
    ];

    private static readonly string[] SapCommunityHosts =
    [
        "community.sap.com",
        "blogs.sap.com",
        "answers.sap.com"
    ];

    private static readonly string[] EstablishedTechNewsHosts =
    [
        "sapinsider.org",
        "diginomica.com",
        "erp.today",
        "infoq.com",
        "zdnet.com",
        "techcrunch.com",
        "reuters.com",
        "bloomberg.com",
        "infoworld.com",
        "computerworld.com",
        "ciodive.com",
        "techtarget.com",
        "theverge.com",
        "ithome.com.tw",
        "technews.tw",
        "bnext.com.tw"
    ];

    private static readonly string[] OfficialYouTubeMarkers =
    [
        "sap developers",
        "sap technology",
        "sap teched",
        "sap community",
        "sap official",
        "sap btp official"
    ];

    private readonly AnalysisOptions _options;

    public CredibilityEvaluator(IOptions<AnalysisOptions> options)
    {
        _options = options.Value;
    }

    public CredibilityAssessment Evaluate(CollectedSourceDraft source, DateTimeOffset? utcNow = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (source.FetchStatus == SourceFetchStatus.Failed)
        {
            return new CredibilityAssessment(
                BaselineLevel: CredibilityLevel.Low,
                MinAllowedLevel: CredibilityLevel.Low,
                MaxAllowedLevel: CredibilityLevel.Low,
                Score: 0,
                Reason: "來源抓取失敗");
        }

        var now = utcNow ?? DateTimeOffset.UtcNow;
        Uri.TryCreate(source.Url?.Trim(), UriKind.Absolute, out var uri);
        var host = NormalizeHost(uri?.Host);
        var reasons = new List<string>();

        var (baseScore, minLevel, maxLevel, authorityReason) = EvaluateAuthority(source, host);
        var score = baseScore;
        reasons.Add(authorityReason);

        if (uri is not null && uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            score += 3;
        }

        if (source.PublishedAt.HasValue)
        {
            score += 5;
            var recentDays = Math.Max(_options.RecentDaysForCredibilityBoost, 30);
            var ageDays = (now - source.PublishedAt.Value).TotalDays;
            if (ageDays <= recentDays && ageDays >= -7)
            {
                score += 7;
                reasons.Add("近期發布");
            }
            else if (ageDays > 365 * 3)
            {
                score -= 5;
                reasons.Add("歷史較舊資料");
            }
        }

        var snippetLength = source.RawSnippet?.Trim().Length ?? 0;
        if (snippetLength >= 80)
        {
            score += 5;
        }
        else if (snippetLength < 20)
        {
            score -= 10;
            reasons.Add("摘要資訊不足");
        }

        score = Math.Clamp(score, 0, 100);

        var rawLevel = score switch
        {
            >= 80 => CredibilityLevel.High,
            >= 48 => CredibilityLevel.Medium,
            _ => CredibilityLevel.Low
        };

        var baselineLevel = ClampLevel(rawLevel, minLevel, maxLevel);
        return new CredibilityAssessment(
            BaselineLevel: baselineLevel,
            MinAllowedLevel: minLevel,
            MaxAllowedLevel: maxLevel,
            Score: score,
            Reason: string.Join("、", reasons));
    }

    public CredibilityLevel Calibrate(CredibilityAssessment baseline, CredibilityLevel? llmSuggested)
    {
        ArgumentNullException.ThrowIfNull(baseline);

        if (!llmSuggested.HasValue || llmSuggested.Value == CredibilityLevel.Unassessed)
        {
            return baseline.BaselineLevel;
        }

        return ClampLevel(llmSuggested.Value, baseline.MinAllowedLevel, baseline.MaxAllowedLevel);
    }

    private static (int BaseScore, CredibilityLevel MinLevel, CredibilityLevel MaxLevel, string Reason)
        EvaluateAuthority(CollectedSourceDraft source, string host)
    {
        if (MatchesHost(host, OfficialSapDocHosts) || source.SourceType == DataSourceType.SapOfficialDocs)
        {
            return (85, CredibilityLevel.Medium, CredibilityLevel.High, "SAP 官方技術文件");
        }

        if (MatchesHost(host, SapCommunityHosts) || source.SourceType == DataSourceType.SapCommunity)
        {
            return (58, CredibilityLevel.Low, CredibilityLevel.High, "SAP 官方社群與專家文章");
        }

        if (IsOfficialSapWebsiteHost(host) || source.SourceType == DataSourceType.SapOfficialWebsite)
        {
            return (82, CredibilityLevel.Medium, CredibilityLevel.High, "SAP 官方網站/新聞中心");
        }

        if (source.SourceType == DataSourceType.YouTube ||
            host == "youtube.com" ||
            host.EndsWith(".youtube.com", StringComparison.Ordinal) ||
            host == "youtu.be")
        {
            var combinedText = $"{source.Title} {source.RawSnippet}".ToLowerInvariant();
            if (OfficialYouTubeMarkers.Any(m => combinedText.Contains(m, StringComparison.Ordinal)))
            {
                return (74, CredibilityLevel.Medium, CredibilityLevel.High, "SAP 官方相關 YouTube 頻道");
            }

            return (50, CredibilityLevel.Low, CredibilityLevel.Medium, "YouTube 技術教學影片");
        }

        if (MatchesHost(host, EstablishedTechNewsHosts) || source.SourceType == DataSourceType.TechNews)
        {
            if (host == "news.google.com")
            {
                return (52, CredibilityLevel.Low, CredibilityLevel.Medium, "Google News 聚合新聞");
            }

            return (55, CredibilityLevel.Low, CredibilityLevel.High, "主流科技與 SAP 媒體");
        }

        if (source.SourceType == DataSourceType.TechForum ||
            host == "stackoverflow.com" ||
            host.EndsWith(".stackexchange.com", StringComparison.Ordinal) ||
            host == "github.com")
        {
            return (38, CredibilityLevel.Low, CredibilityLevel.Medium, "開發者問答與技術論壇");
        }

        return (28, CredibilityLevel.Low, CredibilityLevel.Medium, "一般外部或未驗證來源");
    }

    private static bool IsOfficialSapWebsiteHost(string host)
    {
        if (string.IsNullOrEmpty(host))
        {
            return false;
        }

        if (MatchesHost(host, SapCommunityHosts))
        {
            return false;
        }

        return host == "sap.com" || host == "news.sap.com" || host.EndsWith(".sap.com", StringComparison.Ordinal);
    }

    private static bool MatchesHost(string host, IEnumerable<string> candidates)
    {
        if (string.IsNullOrEmpty(host))
        {
            return false;
        }

        return candidates.Any(c => host == c || host.EndsWith("." + c, StringComparison.Ordinal));
    }

    private static string NormalizeHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return string.Empty;
        }

        var normalized = host.Trim().ToLowerInvariant();
        return normalized.StartsWith("www.", StringComparison.Ordinal) ? normalized[4..] : normalized;
    }

    private static CredibilityLevel ClampLevel(
        CredibilityLevel value,
        CredibilityLevel min,
        CredibilityLevel max)
    {
        var clamped = Math.Clamp((int)value, (int)min, (int)max);
        return (CredibilityLevel)clamped;
    }
}
