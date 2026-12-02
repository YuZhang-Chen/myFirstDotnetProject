using System.ServiceModel.Syndication;
using System.Xml;
using Microsoft.Extensions.Options;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.DataSources.Interfaces;
using myFirstDotnetProject.Services.DataSources.Models;

namespace myFirstDotnetProject.Services.DataSources.Collectors;

public class GoogleNewsRssCollector : ISourceCollector
{
    public const string HttpClientName = "DataSource.Rss";

    private readonly HttpClient _httpClient;
    private readonly ResearchDataSourcesOptions _options;
    private readonly ILogger<GoogleNewsRssCollector> _logger;

    public GoogleNewsRssCollector(
        IHttpClientFactory httpClientFactory,
        IOptions<ResearchDataSourcesOptions> options,
        ILogger<GoogleNewsRssCollector> logger)
    {
        _httpClient = httpClientFactory.CreateClient(HttpClientName);
        _options = options.Value;
        _logger = logger;
    }

    public string Name => "Google News 科技新聞 RSS";

    public DataSourceType PrimarySourceType => DataSourceType.TechNews;

    public bool IsEnabled => _options.EnableGoogleNewsRss;

    public async Task<SourceCollectionBatch> CollectAsync(
        SourceSearchRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var baseQuery = SourceQueryBuilder.BuildPrimaryQuery(request, ensureSapPrefix: true);
            var max = Math.Clamp(request.MaxResults, 1, 10);

            var recentQuery = request.PreferPublishedAfter.HasValue
                ? $"{baseQuery} when:1y"
                : baseQuery;

            var items = await FetchNewsFeedAsync(recentQuery, max, cancellationToken);

            if (items.Count == 0 && request.PreferPublishedAfter.HasValue && request.IncludeHistoricalFallback)
            {
                items = await FetchNewsFeedAsync(baseQuery, max, cancellationToken);
            }

            return new SourceCollectionBatch(Name, PrimarySourceType, IsSuccess: true, Items: items);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Google News RSS 搜尋失敗。");
            return new SourceCollectionBatch(
                Name,
                PrimarySourceType,
                IsSuccess: false,
                Items: [],
                ErrorMessage: $"{Name} 無法取得資料（{ex.Message}）");
        }
    }

    private async Task<List<CollectedSourceDraft>> FetchNewsFeedAsync(
        string query,
        int maxResults,
        CancellationToken cancellationToken)
    {
        var url = $"https://news.google.com/rss/search?q={Uri.EscapeDataString(query)}&hl=en-US&gl=US&ceid=US:en";
        using var response = await _httpClient.GetAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            Async = true
        };

        using var reader = XmlReader.Create(stream, settings);
        var feed = SyndicationFeed.Load(reader);
        if (feed?.Items is null)
        {
            return [];
        }

        var drafts = new List<CollectedSourceDraft>();
        foreach (var item in feed.Items.Take(maxResults))
        {
            var title = HtmlSnippetCleaner.Clean(item.Title?.Text, 300);
            var link = item.Links.FirstOrDefault(l => l.Uri is not null)?.Uri?.ToString();
            if (string.IsNullOrWhiteSpace(title) ||
                !SourceUrlClassifier.TryValidateHttpUrl(link, out var validUrl))
            {
                continue;
            }

            var summary = HtmlSnippetCleaner.Clean(item.Summary?.Text, 450);
            DateTimeOffset? publishedAt = item.PublishDate != DateTimeOffset.MinValue
                ? item.PublishDate.ToUniversalTime()
                : null;

            drafts.Add(new CollectedSourceDraft(
                SourceType: DataSourceType.TechNews,
                Title: HtmlSnippetCleaner.Truncate(title, 500),
                Url: HtmlSnippetCleaner.Truncate(validUrl, 2048),
                PublishedAt: publishedAt,
                FetchStatus: SourceFetchStatus.Succeeded,
                RawSnippet: string.IsNullOrWhiteSpace(summary) ? title : summary));
        }

        return drafts;
    }
}
