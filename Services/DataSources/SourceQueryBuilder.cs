using System.Text.RegularExpressions;
using myFirstDotnetProject.Services.DataSources.Models;

namespace myFirstDotnetProject.Services.DataSources;

public static partial class SourceQueryBuilder
{
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "with", "from", "that", "this", "into", "about", "what", "how", "sap"
    };

    public static string BuildPrimaryQuery(SourceSearchRequest request, bool ensureSapPrefix = true)
    {
        var primary = request.Keywords
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim())
            .FirstOrDefault() ?? request.Topic.Trim();

        if (ensureSapPrefix && !primary.Contains("SAP", StringComparison.OrdinalIgnoreCase))
        {
            return $"SAP {primary}";
        }

        return primary;
    }

    public static string BuildCombinedQuery(SourceSearchRequest request, int maxKeywords = 3, bool ensureSapPrefix = true)
    {
        var terms = request.Keywords
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(maxKeywords)
            .ToList();

        var combined = terms.Count > 0 ? string.Join(" ", terms) : request.Topic.Trim();

        if (ensureSapPrefix && !combined.Contains("SAP", StringComparison.OrdinalIgnoreCase))
        {
            combined = $"SAP {combined}";
        }

        return combined;
    }

    public static IReadOnlyList<string> ExtractMatchTokens(SourceSearchRequest request)
    {
        var raw = string.Join(" ", request.Keywords.Prepend(request.Topic));
        var tokens = TokenSplitRegex()
            .Split(raw)
            .Select(t => t.Trim())
            .Where(t => t.Length >= 2 && !StopWords.Contains(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (tokens.Count == 0 && !string.IsNullOrWhiteSpace(request.Topic))
        {
            tokens.Add(request.Topic.Trim());
        }

        return tokens;
    }

    public static int CalculateRelevanceScore(string title, string summary, IReadOnlyList<string> tokens)
    {
        if (tokens.Count == 0)
        {
            return 0;
        }

        var score = 0;
        foreach (var token in tokens)
        {
            if (title.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                score += 3;
            }
            else if (summary.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                score += 1;
            }
        }

        return score;
    }

    [GeneratedRegex(@"[\s,;/|()\[\]""'：；、，。！？]+", RegexOptions.Compiled)]
    private static partial Regex TokenSplitRegex();
}
