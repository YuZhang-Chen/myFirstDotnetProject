using Microsoft.Extensions.Options;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.DataSources.Interfaces;
using myFirstDotnetProject.Services.DataSources.Models;

namespace myFirstDotnetProject.Services.DataSources.Collectors;

public class WebSearchSourceCollector : ISourceCollector
{
    private readonly IWebSearchClient _webSearchClient;
    private readonly ResearchDataSourcesOptions _options;
    private readonly ILogger<WebSearchSourceCollector> _logger;

    public WebSearchSourceCollector(
        IWebSearchClient webSearchClient,
        IOptions<ResearchDataSourcesOptions> options,
        ILogger<WebSearchSourceCollector> logger)
    {
        _webSearchClient = webSearchClient;
        _options = options.Value;
        _logger = logger;
    }

    public string Name => $"網路搜尋 API ({_webSearchClient.ProviderName})";

    public DataSourceType PrimarySourceType => DataSourceType.SapOfficialWebsite;

    public bool IsEnabled => _options.EnableWebSearch && _webSearchClient.IsConfigured;

    public async Task<SourceCollectionBatch> CollectAsync(
        SourceSearchRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!IsEnabled)
        {
            return new SourceCollectionBatch(Name, PrimarySourceType, IsSuccess: true, Items: []);
        }

        try
        {
            var max = Math.Clamp(request.MaxResults, 1, 10);
            var query = SourceQueryBuilder.BuildCombinedQuery(request, maxKeywords: 3, ensureSapPrefix: true);

            var results = await _webSearchClient.SearchAsync(
                query,
                max,
                request.PreferPublishedAfter,
                cancellationToken);

            if (results.Count == 0 && request.PreferPublishedAfter.HasValue && request.IncludeHistoricalFallback)
            {
                results = await _webSearchClient.SearchAsync(
                    query,
                    max,
                    publishedAfter: null,
                    cancellationToken);
            }

            var drafts = results
                .Select(r => new CollectedSourceDraft(
                    SourceType: SourceUrlClassifier.Classify(r.Url, DataSourceType.Other),
                    Title: HtmlSnippetCleaner.Truncate(r.Title, 500),
                    Url: HtmlSnippetCleaner.Truncate(r.Url, 2048),
                    PublishedAt: r.PublishedAt,
                    FetchStatus: SourceFetchStatus.Succeeded,
                    RawSnippet: r.Snippet))
                .ToList();

            return new SourceCollectionBatch(Name, PrimarySourceType, IsSuccess: true, Items: drafts);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "網路搜尋 API（{Provider}）查詢失敗。", _webSearchClient.ProviderName);
            return new SourceCollectionBatch(
                Name,
                PrimarySourceType,
                IsSuccess: false,
                Items: [],
                ErrorMessage: $"{Name} 無法取得資料（{ex.Message}）");
        }
    }
}
