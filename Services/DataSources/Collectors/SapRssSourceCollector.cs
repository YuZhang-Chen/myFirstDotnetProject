using System.ServiceModel.Syndication;
using System.Xml;
using Microsoft.Extensions.Options;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.DataSources.Interfaces;
using myFirstDotnetProject.Services.DataSources.Models;

namespace myFirstDotnetProject.Services.DataSources.Collectors;

public class SapRssSourceCollector : ISourceCollector
{
    public const string HttpClientName = "DataSource.Rss";

    private static readonly (string FeedName, string Url, DataSourceType SourceType)[] DefaultFeeds =
    [
        ("SAP News Center", "https://news.sap.com/feed/", DataSourceType.SapOfficialWebsite),
        ("SAP Community Technology Blog", "https://community.sap.com/khhcw49343/rss/board?board.id=technology-blog-sap", DataSourceType.SapCommunity)
    ];

    private readonly HttpClient _httpClient;
    private readonly ResearchDataSourcesOptions _options;
    private readonly ILogger<SapRssSourceCollector> _logger;

    public SapRssSourceCollector(
        IHttpClientFactory httpClientFactory,
        IOptions<ResearchDataSourcesOptions> options,
        ILogger<SapRssSourceCollector> logger)
    {
        _httpClient = httpClientFactory.CreateClient(HttpClientName);
        _options = options.Value;
        _logger = logger;
    }

    public string Name => "SAP 官方新聞與 Community RSS";

    public DataSourceType PrimarySourceType => DataSourceType.SapCommunity;

    public bool IsEnabled => _options.EnableSapRss;

    public async Task<SourceCollectionBatch> CollectAsync(
        SourceSearchRequest request,
        CancellationToken cancellationToken = default)
    {
        var tokens = SourceQueryBuilder.ExtractMatchTokens(request);
        var scoredItems = new List<(int Score, DateTimeOffset? PublishedAt, CollectedSourceDraft Draft)>();
        var errors = new List<string>();
        var succeededFeeds = 0;

        foreach (var (feedName, url, sourceType) in DefaultFeeds)
        {
            try
            {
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
                succeededFeeds++;

                if (feed?.Items is null)
                {
                    continue;
                }

                foreach (var item in feed.Items)
                {
                    var title = HtmlSnippetCleaner.Clean(item.Title?.Text, 300);
                    var link = item.Links.FirstOrDefault(l => l.Uri is not null)?.Uri?.ToString();
                    if (string.IsNullOrWhiteSpace(title) ||
                        !SourceUrlClassifier.TryValidateHttpUrl(link, out var validUrl))
                    {
                        continue;
                    }

                    var summary = HtmlSnippetCleaner.Clean(item.Summary?.Text, 450);
                    var score = SourceQueryBuilder.CalculateRelevanceScore(title, summary, tokens);
                    if (score <= 0)
                    {
                        continue;
                    }

                    DateTimeOffset? publishedAt = item.PublishDate != DateTimeOffset.MinValue
                        ? item.PublishDate.ToUniversalTime()
                        : item.LastUpdatedTime != DateTimeOffset.MinValue
                            ? item.LastUpdatedTime.ToUniversalTime()
                            : null;

                    var draft = new CollectedSourceDraft(
                        SourceType: SourceUrlClassifier.Classify(validUrl, sourceType),
                        Title: HtmlSnippetCleaner.Truncate(title, 500),
                        Url: HtmlSnippetCleaner.Truncate(validUrl, 2048),
                        PublishedAt: publishedAt,
                        FetchStatus: SourceFetchStatus.Succeeded,
                        RawSnippet: string.IsNullOrWhiteSpace(summary) ? $"{feedName} 相關文章：{title}" : summary);

                    scoredItems.Add((score, publishedAt, draft));
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "讀取 {FeedName} RSS 失敗。", feedName);
                errors.Add($"{feedName} RSS 無法存取");
            }
        }

        if (succeededFeeds == 0)
        {
            return new SourceCollectionBatch(
                Name,
                PrimarySourceType,
                IsSuccess: false,
                Items: [],
                ErrorMessage: $"{Name} 無法取得資料（{string.Join("、", errors)}）");
        }

        var selected = scoredItems
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.PublishedAt ?? DateTimeOffset.MinValue)
            .Take(Math.Clamp(request.MaxResults, 1, 10))
            .Select(x => x.Draft)
            .ToList();

        return new SourceCollectionBatch(
            Name,
            PrimarySourceType,
            IsSuccess: errors.Count == 0,
            Items: selected,
            ErrorMessage: errors.Count > 0 ? string.Join("、", errors) : null);
    }
}
