using System.Net.Http.Json;
using System.ServiceModel.Syndication;
using System.Text.Json.Serialization;
using System.Xml;
using Microsoft.Extensions.Options;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.DataSources.Interfaces;
using myFirstDotnetProject.Services.DataSources.Models;

namespace myFirstDotnetProject.Services.DataSources.Collectors;

public class YouTubeSourceCollector : ISourceCollector
{
    public const string HttpClientName = "DataSource.YouTube";

    // SAP 官方 YouTube 頻道 Atom RSS（免 API Key 降級方案）
    private static readonly (string ChannelName, string ChannelId)[] OfficialSapChannels =
    [
        ("SAP Developers", "UCNfmelKDrvRmjYwSi9yvrMg")
    ];

    private readonly HttpClient _httpClient;
    private readonly IWebSearchClient _webSearchClient;
    private readonly ResearchDataSourcesOptions _options;
    private readonly ILogger<YouTubeSourceCollector> _logger;

    public YouTubeSourceCollector(
        IHttpClientFactory httpClientFactory,
        IWebSearchClient webSearchClient,
        IOptions<ResearchDataSourcesOptions> options,
        ILogger<YouTubeSourceCollector> logger)
    {
        _httpClient = httpClientFactory.CreateClient(HttpClientName);
        _webSearchClient = webSearchClient;
        _options = options.Value;
        _logger = logger;
    }

    public string Name => "YouTube SAP 技術影片";

    public DataSourceType PrimarySourceType => DataSourceType.YouTube;

    public bool IsEnabled => _options.EnableYouTube;

    public async Task<SourceCollectionBatch> CollectAsync(
        SourceSearchRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var max = Math.Clamp(request.MaxResults, 1, 10);

            if (_options.HasYouTubeApiKey)
            {
                var apiItems = await CollectViaDataApiAsync(request, max, cancellationToken);
                return new SourceCollectionBatch(Name, PrimarySourceType, IsSuccess: true, Items: apiItems);
            }

            if (_webSearchClient.IsConfigured)
            {
                var searchItems = await CollectViaWebSearchAsync(request, max, cancellationToken);
                return new SourceCollectionBatch(Name, PrimarySourceType, IsSuccess: true, Items: searchItems);
            }

            return await CollectViaOfficialChannelRssAsync(request, max, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "YouTube 資料蒐集失敗。");
            return new SourceCollectionBatch(
                Name,
                PrimarySourceType,
                IsSuccess: false,
                Items: [],
                ErrorMessage: $"{Name} 無法取得資料（{ex.Message}）");
        }
    }

    private async Task<List<CollectedSourceDraft>> CollectViaDataApiAsync(
        SourceSearchRequest request,
        int maxResults,
        CancellationToken cancellationToken)
    {
        var query = SourceQueryBuilder.BuildPrimaryQuery(request, ensureSapPrefix: true);
        var url = $"https://www.googleapis.com/youtube/v3/search?part=snippet&type=video&order=relevance&q={Uri.EscapeDataString(query)}&maxResults={maxResults}&key={Uri.EscapeDataString(_options.YouTubeApiKey.Trim())}";

        if (request.PreferPublishedAfter.HasValue)
        {
            url += $"&publishedAfter={Uri.EscapeDataString(request.PreferPublishedAfter.Value.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ"))}";
        }

        using var response = await _httpClient.GetAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadFromJsonAsync<YouTubeSearchResponse>(cancellationToken);
        if (payload?.Items is null || payload.Items.Count == 0)
        {
            return [];
        }

        var drafts = new List<CollectedSourceDraft>(payload.Items.Count);
        foreach (var item in payload.Items)
        {
            var videoId = item.Id?.VideoId;
            var title = HtmlSnippetCleaner.Clean(item.Snippet?.Title, 300);
            if (string.IsNullOrWhiteSpace(videoId) || string.IsNullOrWhiteSpace(title))
            {
                continue;
            }

            var channel = HtmlSnippetCleaner.Clean(item.Snippet?.ChannelTitle, 100);
            var description = HtmlSnippetCleaner.Clean(item.Snippet?.Description, 400);
            var snippet = string.IsNullOrWhiteSpace(channel)
                ? description
                : $"頻道：{channel} — {description}";

            DateTimeOffset? publishedAt = DateTimeOffset.TryParse(item.Snippet?.PublishedAt, out var parsed)
                ? parsed.ToUniversalTime()
                : null;

            drafts.Add(new CollectedSourceDraft(
                SourceType: DataSourceType.YouTube,
                Title: HtmlSnippetCleaner.Truncate(title, 500),
                Url: $"https://www.youtube.com/watch?v={Uri.EscapeDataString(videoId)}",
                PublishedAt: publishedAt,
                FetchStatus: SourceFetchStatus.Succeeded,
                RawSnippet: snippet));
        }

        return drafts;
    }

    private async Task<List<CollectedSourceDraft>> CollectViaWebSearchAsync(
        SourceSearchRequest request,
        int maxResults,
        CancellationToken cancellationToken)
    {
        var baseQuery = SourceQueryBuilder.BuildPrimaryQuery(request, ensureSapPrefix: true);
        var results = await _webSearchClient.SearchAsync(
            $"site:youtube.com {baseQuery}",
            maxResults,
            request.PreferPublishedAfter,
            cancellationToken);

        return results
            .Where(r => SourceUrlClassifier.Classify(r.Url) == DataSourceType.YouTube)
            .Select(r => new CollectedSourceDraft(
                SourceType: DataSourceType.YouTube,
                Title: HtmlSnippetCleaner.Truncate(r.Title, 500),
                Url: HtmlSnippetCleaner.Truncate(r.Url, 2048),
                PublishedAt: r.PublishedAt,
                FetchStatus: SourceFetchStatus.Succeeded,
                RawSnippet: string.IsNullOrWhiteSpace(r.Snippet) ? $"YouTube SAP 相關影片：{r.Title}" : r.Snippet))
            .ToList();
    }

    private async Task<SourceCollectionBatch> CollectViaOfficialChannelRssAsync(
        SourceSearchRequest request,
        int maxResults,
        CancellationToken cancellationToken)
    {
        var tokens = SourceQueryBuilder.ExtractMatchTokens(request);
        var scoredItems = new List<(int Score, DateTimeOffset? PublishedAt, CollectedSourceDraft Draft)>();
        var errors = new List<string>();
        var succeededChannels = 0;

        foreach (var (channelName, channelId) in OfficialSapChannels)
        {
            try
            {
                var feedUrl = $"https://www.youtube.com/feeds/videos.xml?channel_id={channelId}";
                using var response = await _httpClient.GetAsync(feedUrl, cancellationToken);
                response.EnsureSuccessStatusCode();

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Ignore,
                    Async = true
                };

                using var reader = XmlReader.Create(stream, settings);
                var feed = SyndicationFeed.Load(reader);
                succeededChannels++;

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

                    var summary = HtmlSnippetCleaner.Clean(item.Summary?.Text, 400);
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
                        SourceType: DataSourceType.YouTube,
                        Title: HtmlSnippetCleaner.Truncate(title, 500),
                        Url: HtmlSnippetCleaner.Truncate(validUrl, 2048),
                        PublishedAt: publishedAt,
                        FetchStatus: SourceFetchStatus.Succeeded,
                        RawSnippet: string.IsNullOrWhiteSpace(summary)
                            ? $"YouTube 官方頻道（{channelName}）影片：{title}"
                            : $"頻道：{channelName} — {summary}");

                    scoredItems.Add((score, publishedAt, draft));
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "讀取 YouTube 頻道 {ChannelName} Atom RSS 失敗。", channelName);
                errors.Add($"YouTube {channelName} 頻道 RSS 無法存取");
            }
        }

        if (succeededChannels == 0)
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
            .Take(maxResults)
            .Select(x => x.Draft)
            .ToList();

        return new SourceCollectionBatch(
            Name,
            PrimarySourceType,
            IsSuccess: errors.Count == 0,
            Items: selected,
            ErrorMessage: errors.Count > 0 ? string.Join("、", errors) : null);
    }

    private sealed class YouTubeSearchResponse
    {
        [JsonPropertyName("items")]
        public List<YouTubeSearchItem>? Items { get; set; }
    }

    private sealed class YouTubeSearchItem
    {
        [JsonPropertyName("id")]
        public YouTubeVideoId? Id { get; set; }

        [JsonPropertyName("snippet")]
        public YouTubeSnippet? Snippet { get; set; }
    }

    private sealed class YouTubeVideoId
    {
        [JsonPropertyName("videoId")]
        public string? VideoId { get; set; }
    }

    private sealed class YouTubeSnippet
    {
        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("channelTitle")]
        public string? ChannelTitle { get; set; }

        [JsonPropertyName("publishedAt")]
        public string? PublishedAt { get; set; }
    }
}
