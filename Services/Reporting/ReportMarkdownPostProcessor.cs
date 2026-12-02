using System.Text;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Services.Reporting.Interfaces;

namespace myFirstDotnetProject.Services.Reporting;

public class ReportMarkdownPostProcessor : IReportMarkdownPostProcessor
{
    private static readonly string[] ReferenceHeadingKeywords =
    [
        "資料來源引用",
        "資料來源",
        "參考資料",
        "參考來源",
        "引用來源",
        "references",
        "sources"
    ];

    public ReportResult Process(
        string rawMarkdown,
        string normalizedTopic,
        IReadOnlyList<AnalyzedSourceItem> activeSources,
        bool appendDeterministicReferences = true)
    {
        ArgumentNullException.ThrowIfNull(activeSources);

        var topic = string.IsNullOrWhiteSpace(normalizedTopic) ? "SAP 技術" : normalizedTopic.Trim();
        var cleaned = StripOuterMarkdownFence(rawMarkdown ?? string.Empty)
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Trim();

        cleaned = EnsureTopLevelHeading(cleaned, topic);

        if (appendDeterministicReferences)
        {
            cleaned = RemoveTrailingReferenceSection(cleaned);
            cleaned = AppendReferencesSection(cleaned, activeSources);
        }

        var sectionTitles = ExtractH2Headings(cleaned);

        return new ReportResult(
            ReportMarkdown: cleaned,
            SectionTitles: sectionTitles);
    }

    internal static string StripOuterMarkdownFence(string content)
    {
        var trimmed = content.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            return trimmed;
        }

        var firstNewLine = trimmed.IndexOf('\n');
        if (firstNewLine < 0)
        {
            return trimmed;
        }

        var fenceHeader = trimmed[..firstNewLine].Trim();
        // 僅剝除頂層 markdown / md / 空語言標籤的圍欄，避免誤刪一般程式碼區塊
        var lang = fenceHeader[3..].Trim();
        if (!string.IsNullOrEmpty(lang) &&
            !lang.Equals("markdown", StringComparison.OrdinalIgnoreCase) &&
            !lang.Equals("md", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        var body = trimmed[(firstNewLine + 1)..];
        var lastFenceIndex = body.LastIndexOf("```", StringComparison.Ordinal);
        if (lastFenceIndex >= 0 && string.IsNullOrWhiteSpace(body[(lastFenceIndex + 3)..]))
        {
            body = body[..lastFenceIndex];
        }

        return body.Trim();
    }

    private static string EnsureTopLevelHeading(string markdown, string topic)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return $"# {topic} 研究報告";
        }

        var lines = markdown.Split('\n');
        var firstNonEmpty = lines.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l))?.TrimStart();
        if (firstNonEmpty is not null && firstNonEmpty.StartsWith("# ", StringComparison.Ordinal))
        {
            return markdown;
        }

        return $"# {topic} 研究報告\n\n{markdown}";
    }

    private static string RemoveTrailingReferenceSection(string markdown)
    {
        var lines = markdown.Split('\n');
        var inCodeFence = false;
        var lastH2Index = -1;
        var lastH2Title = string.Empty;

        for (var i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                inCodeFence = !inCodeFence;
                continue;
            }

            if (inCodeFence)
            {
                continue;
            }

            if (trimmed.StartsWith("## ", StringComparison.Ordinal))
            {
                lastH2Index = i;
                lastH2Title = trimmed[3..].Trim();
            }
        }

        if (lastH2Index >= 0 && IsReferenceHeading(lastH2Title))
        {
            return string.Join('\n', lines[..lastH2Index]).TrimEnd();
        }

        return markdown;
    }

    private static bool IsReferenceHeading(string headingTitle)
    {
        var normalized = headingTitle
            .Trim()
            .TrimStart('#', '0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '.', '、', ' ', '一', '二', '三', '四', '五', '六', '七', '八', '九', '十');

        foreach (var keyword in ReferenceHeadingKeywords)
        {
            if (normalized.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string AppendReferencesSection(
        string markdown,
        IReadOnlyList<AnalyzedSourceItem> activeSources)
    {
        var sb = new StringBuilder(markdown.TrimEnd());
        sb.AppendLine();
        sb.AppendLine();
        sb.AppendLine("## 資料來源引用");
        sb.AppendLine();

        if (activeSources.Count == 0)
        {
            sb.AppendLine("> 本次研究未能取得足夠的有效外部資料來源，請審慎解讀上述內容，或調整研究關鍵字後重新執行。");
            return sb.ToString().TrimEnd();
        }

        sb.AppendLine("| 編號 | 來源標題 | 來源類型 | 可信度 | 發布日期 |");
        sb.AppendLine("| :--- | :--- | :--- | :--- | :--- |");

        for (var i = 0; i < activeSources.Count; i++)
        {
            var item = activeSources[i];
            var title = EscapeMarkdownTableCell(string.IsNullOrWhiteSpace(item.Source.Title)
                ? item.Source.Url
                : item.Source.Title.Trim());
            var url = item.Source.Url?.Trim() ?? string.Empty;
            var titleCell = IsSafeHttpUrl(url)
                ? $"[{EscapeMarkdownLinkText(title)}]({url})"
                : title;

            var sourceType = EscapeMarkdownTableCell(item.Source.SourceType.ToDisplayName());
            var credibility = EscapeMarkdownTableCell(item.Credibility.ToDisplayName());
            var publishedDate = item.Source.PublishedAt.HasValue
                ? item.Source.PublishedAt.Value.ToString("yyyy-MM-dd")
                : "未知日期";

            sb.AppendLine($"| [{i + 1}] | {titleCell} | {sourceType} | {credibility} | {publishedDate} |");
        }

        return sb.ToString().TrimEnd();
    }

    private static IReadOnlyList<string> ExtractH2Headings(string markdown)
    {
        var headings = new List<string>();
        var inCodeFence = false;

        foreach (var rawLine in markdown.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                inCodeFence = !inCodeFence;
                continue;
            }

            if (!inCodeFence && line.StartsWith("## ", StringComparison.Ordinal))
            {
                var title = line[3..].Trim();
                if (!string.IsNullOrEmpty(title))
                {
                    headings.Add(title);
                }
            }
        }

        return headings;
    }

    private static bool IsSafeHttpUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        (uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
         uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase));

    private static string EscapeMarkdownTableCell(string text) =>
        text.Replace("|", "\\|").Replace("\n", " ").Replace("\r", " ");

    private static string EscapeMarkdownLinkText(string text) =>
        text.Replace("[", "\\[").Replace("]", "\\]");
}
