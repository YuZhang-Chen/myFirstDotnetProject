using System.Net;
using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace myFirstDotnetProject.Services.DataSources;

public static partial class HtmlSnippetCleaner
{
    public static string Clean(string? htmlOrText, int maxLength = 500)
    {
        if (string.IsNullOrWhiteSpace(htmlOrText))
        {
            return string.Empty;
        }

        var doc = new HtmlDocument();
        doc.LoadHtml(htmlOrText);

        var innerText = doc.DocumentNode.InnerText ?? string.Empty;
        var decoded = WebUtility.HtmlDecode(innerText);
        var normalized = WhitespaceRegex().Replace(decoded, " ").Trim();

        if (maxLength > 0 && normalized.Length > maxLength)
        {
            return normalized[..maxLength].TrimEnd() + "…";
        }

        return normalized;
    }

    public static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }

    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex WhitespaceRegex();
}
