using myFirstDotnetProject.Models.Enums;

namespace myFirstDotnetProject.Agents.Models;

public record ResearchPlan(
    string OriginalTopic,
    string NormalizedTopic,
    string ResearchObjective,
    IReadOnlyList<string> SubQuestions,
    IReadOnlyList<string> SearchKeywords,
    IReadOnlyList<string> RecommendedSections);

public record CollectedSourceDraft(
    DataSourceType SourceType,
    string Title,
    string Url,
    DateTimeOffset? PublishedAt,
    SourceFetchStatus FetchStatus,
    string RawSnippet,
    string? ErrorNote = null);

public record ResearchCollectionResult(
    IReadOnlyList<CollectedSourceDraft> Sources,
    IReadOnlyList<string> FailedSourceNotes,
    bool HasPartialFailures);

public record AnalyzedSourceItem(
    CollectedSourceDraft Source,
    CredibilityLevel Credibility,
    bool IsDuplicate,
    string Summary,
    string? CredibilityReason = null,
    int? DuplicateOfIndex = null);

public record AnalysisResult(
    IReadOnlyList<AnalyzedSourceItem> AnalyzedSources,
    string ExecutiveSummary,
    IReadOnlyList<string> KeyFindings,
    string TechnicalAnalysis,
    string TechnicalComparison,
    string TrendAnalysis,
    string RecentDevelopments = "");

public record ReportResult(
    string ReportMarkdown,
    IReadOnlyList<string> SectionTitles);
