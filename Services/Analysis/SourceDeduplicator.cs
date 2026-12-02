using System.Text;
using Microsoft.Extensions.Options;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.Analysis.Interfaces;
using myFirstDotnetProject.Services.Analysis.Models;
using myFirstDotnetProject.Services.DataSources;

namespace myFirstDotnetProject.Services.Analysis;

public class SourceDeduplicator : ISourceDeduplicator
{
    private static readonly string[] TitleSuffixSeparators = [" - ", " | ", " — ", " – "];

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "with", "from", "that", "this", "are", "was", "were",
        "your", "into", "about", "how", "what", "why", "can", "will", "new"
    };

    private readonly AnalysisOptions _options;

    public SourceDeduplicator(IOptions<AnalysisOptions> options)
    {
        _options = options.Value;
    }

    public IReadOnlyList<DeduplicationDecision> Deduplicate(
        IReadOnlyList<CollectedSourceDraft> sources,
        IReadOnlyList<CredibilityAssessment> credibilityAssessments)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(credibilityAssessments);

        if (sources.Count == 0)
        {
            return [];
        }

        if (credibilityAssessments.Count != sources.Count)
        {
            throw new ArgumentException("可信度評估數量必須與來源數量一致。", nameof(credibilityAssessments));
        }

        var titleThreshold = Math.Clamp(_options.TitleSimilarityThreshold, 0.4, 1.0);
        var combinedTitleThreshold = Math.Clamp(_options.CombinedTitleSimilarityThreshold, 0.2, 1.0);
        var combinedSnippetThreshold = Math.Clamp(_options.CombinedSnippetSimilarityThreshold, 0.2, 1.0);

        // 依品質分數由高到低排序，確保保留權威性高、資訊最完整之代表來源
        var orderedIndices = Enumerable.Range(0, sources.Count)
            .OrderByDescending(i => ComputeQualityScore(sources[i], credibilityAssessments[i]))
            .ThenBy(i => i)
            .ToList();

        var decisions = new DeduplicationDecision[sources.Count];
        var canonicals = new List<CanonicalEntry>(sources.Count);

        foreach (var index in orderedIndices)
        {
            var source = sources[index];
            var normalizedUrl = SourceUrlClassifier.NormalizeUrlForDeduplication(source.Url);
            var normalizedTitle = StripPublisherSuffix(source.Title);
            var titleTokens = Tokenize(normalizedTitle);
            var snippetTokens = Tokenize(source.RawSnippet);

            var duplicateMatch = FindDuplicateMatch(
                canonicals,
                normalizedUrl,
                titleTokens,
                snippetTokens,
                titleThreshold,
                combinedTitleThreshold,
                combinedSnippetThreshold);

            if (duplicateMatch is not null)
            {
                decisions[index] = new DeduplicationDecision(
                    SourceIndex: index,
                    IsDuplicate: true,
                    DuplicateOfIndex: duplicateMatch.Value.CanonicalIndex,
                    Reason: duplicateMatch.Value.Reason);
            }
            else
            {
                decisions[index] = new DeduplicationDecision(
                    SourceIndex: index,
                    IsDuplicate: false,
                    DuplicateOfIndex: null,
                    Reason: null);

                canonicals.Add(new CanonicalEntry(index, normalizedUrl, titleTokens, snippetTokens));
            }
        }

        return decisions;
    }

    private static (int CanonicalIndex, string Reason)? FindDuplicateMatch(
        List<CanonicalEntry> canonicals,
        string normalizedUrl,
        HashSet<string> titleTokens,
        HashSet<string> snippetTokens,
        double titleThreshold,
        double combinedTitleThreshold,
        double combinedSnippetThreshold)
    {
        foreach (var canonical in canonicals)
        {
            if (!string.IsNullOrEmpty(normalizedUrl) &&
                string.Equals(normalizedUrl, canonical.NormalizedUrl, StringComparison.OrdinalIgnoreCase))
            {
                return (canonical.Index, "正規化網址相同");
            }

            if (titleTokens.Count >= 2 && canonical.TitleTokens.Count >= 2)
            {
                var titleSim = ComputeJaccard(titleTokens, canonical.TitleTokens);
                if (titleSim >= titleThreshold)
                {
                    return (canonical.Index, $"標題高度相似（{titleSim:P0}）");
                }

                if (titleSim >= combinedTitleThreshold &&
                    snippetTokens.Count >= 4 &&
                    canonical.SnippetTokens.Count >= 4)
                {
                    var snippetSim = ComputeJaccard(snippetTokens, canonical.SnippetTokens);
                    if (snippetSim >= combinedSnippetThreshold)
                    {
                        return (canonical.Index, $"標題與摘要內容高度重疊（標題 {titleSim:P0} / 摘要 {snippetSim:P0}）");
                    }
                }
            }
        }

        return null;
    }

    private static int ComputeQualityScore(CollectedSourceDraft source, CredibilityAssessment credibility)
    {
        var score = credibility.Score * 1000;
        if (source.FetchStatus == SourceFetchStatus.Succeeded)
        {
            score += 500;
        }

        if (source.PublishedAt.HasValue)
        {
            score += 200;
        }

        score += Math.Min(source.RawSnippet?.Trim().Length ?? 0, 500);
        return score;
    }

    internal static string StripPublisherSuffix(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        var trimmed = title.Trim();
        foreach (var separator in TitleSuffixSeparators)
        {
            var idx = trimmed.LastIndexOf(separator, StringComparison.Ordinal);
            if (idx >= 12 && trimmed.Length - (idx + separator.Length) <= 45)
            {
                trimmed = trimmed[..idx].Trim();
                break;
            }
        }

        return trimmed;
    }

    internal static HashSet<string> Tokenize(string? text)
    {
        var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(text))
        {
            return tokens;
        }

        var wordBuffer = new StringBuilder();
        var cjkBuffer = new StringBuilder();

        void FlushWord()
        {
            if (wordBuffer.Length >= 2)
            {
                var token = wordBuffer.ToString().ToLowerInvariant();
                if (!StopWords.Contains(token))
                {
                    tokens.Add(token);
                }
            }
            wordBuffer.Clear();
        }

        void FlushCjk()
        {
            if (cjkBuffer.Length == 1)
            {
                tokens.Add(cjkBuffer.ToString());
            }
            else if (cjkBuffer.Length > 1)
            {
                var segment = cjkBuffer.ToString();
                for (var i = 0; i < segment.Length - 1; i++)
                {
                    tokens.Add(segment.Substring(i, 2));
                }
            }
            cjkBuffer.Clear();
        }

        foreach (var ch in text)
        {
            if (IsCjk(ch))
            {
                FlushWord();
                cjkBuffer.Append(ch);
            }
            else if (char.IsAsciiLetterOrDigit(ch))
            {
                FlushCjk();
                wordBuffer.Append(ch);
            }
            else
            {
                FlushWord();
                FlushCjk();
            }
        }

        FlushWord();
        FlushCjk();
        return tokens;
    }

    internal static double ComputeJaccard(HashSet<string> left, HashSet<string> right)
    {
        if (left.Count == 0 || right.Count == 0)
        {
            return 0.0;
        }

        var smaller = left.Count <= right.Count ? left : right;
        var larger = ReferenceEquals(smaller, left) ? right : left;

        var intersection = 0;
        foreach (var token in smaller)
        {
            if (larger.Contains(token))
            {
                intersection++;
            }
        }

        var union = left.Count + right.Count - intersection;
        return union == 0 ? 0.0 : (double)intersection / union;
    }

    private static bool IsCjk(char ch) =>
        (ch >= '\u4E00' && ch <= '\u9FFF') ||
        (ch >= '\u3400' && ch <= '\u4DBF');

    private sealed record CanonicalEntry(
        int Index,
        string NormalizedUrl,
        HashSet<string> TitleTokens,
        HashSet<string> SnippetTokens);
}
