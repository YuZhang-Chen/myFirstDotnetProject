using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;

namespace myFirstDotnetProject.Services.DataSources.Models;

public record SourceSearchRequest(
    string Topic,
    IReadOnlyList<string> Keywords,
    int MaxResults,
    DateTimeOffset? PreferPublishedAfter,
    bool IncludeHistoricalFallback = true);

public record SourceCollectionBatch(
    string CollectorName,
    DataSourceType PrimarySourceType,
    bool IsSuccess,
    IReadOnlyList<CollectedSourceDraft> Items,
    string? ErrorMessage = null);

public record WebSearchResultItem(
    string Title,
    string Url,
    string Snippet,
    DateTimeOffset? PublishedAt = null);
