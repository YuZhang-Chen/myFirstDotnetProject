using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.DataSources.Interfaces;
using myFirstDotnetProject.Services.DataSources.Models;

namespace myFirstDotnetProject.Services.DataSources.Collectors;

public class StackOverflowSourceCollector : ISourceCollector
{
    public const string HttpClientName = "DataSource.StackOverflow";

    private readonly HttpClient _httpClient;
    private readonly ResearchDataSourcesOptions _options;
    private readonly ILogger<StackOverflowSourceCollector> _logger;

    public StackOverflowSourceCollector(
        IHttpClientFactory httpClientFactory,
        IOptions<ResearchDataSourcesOptions> options,
        ILogger<StackOverflowSourceCollector> logger)
    {
        _httpClient = httpClientFactory.CreateClient(HttpClientName);
        _options = options.Value;
        _logger = logger;
    }

    public string Name => "Stack Overflow 技術論壇";

    public DataSourceType PrimarySourceType => DataSourceType.TechForum;

    public bool IsEnabled => _options.EnableStackOverflow;

    public async Task<SourceCollectionBatch> CollectAsync(
        SourceSearchRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var max = Math.Clamp(request.MaxResults, 1, 10);
            var primaryQuery = SourceQueryBuilder.BuildPrimaryQuery(request, ensureSapPrefix: false);

            var items = await QueryStackExchangeAsync(
                primaryQuery,
                tagged: "sap",
                maxResults: max,
                fromDate: request.PreferPublishedAfter,
                cancellationToken);

            // 若加上 sap tag 與時間篩選後筆數不足，放寬條件補充（FR09 歷史補充）
            if (items.Count == 0 && request.IncludeHistoricalFallback)
            {
                var fallbackQuery = SourceQueryBuilder.BuildPrimaryQuery(request, ensureSapPrefix: true);
                items = await QueryStackExchangeAsync(
                    fallbackQuery,
                    tagged: null,
                    maxResults: max,
                    fromDate: null,
                    cancellationToken);
            }

            return new SourceCollectionBatch(Name, PrimarySourceType, IsSuccess: true, Items: items);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Stack Overflow API 查詢失敗。");
            return new SourceCollectionBatch(
                Name,
                PrimarySourceType,
                IsSuccess: false,
                Items: [],
                ErrorMessage: $"{Name} 無法取得資料（{ex.Message}）");
        }
    }

    private async Task<List<CollectedSourceDraft>> QueryStackExchangeAsync(
        string query,
        string? tagged,
        int maxResults,
        DateTimeOffset? fromDate,
        CancellationToken cancellationToken)
    {
        var url = $"https://api.stackexchange.com/2.3/search/advanced?order=desc&sort=relevance&q={Uri.EscapeDataString(query)}&site=stackoverflow&pagesize={maxResults}";
        if (!string.IsNullOrWhiteSpace(tagged))
        {
            url += $"&tagged={Uri.EscapeDataString(tagged)}";
        }

        if (fromDate.HasValue)
        {
            url += $"&fromdate={fromDate.Value.ToUnixTimeSeconds()}";
        }

        using var response = await _httpClient.GetAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadFromJsonAsync<StackExchangeResponse>(cancellationToken);
        if (payload?.Items is null || payload.Items.Count == 0)
        {
            return [];
        }

        var drafts = new List<CollectedSourceDraft>(payload.Items.Count);
        foreach (var item in payload.Items)
        {
            var title = HtmlSnippetCleaner.Clean(item.Title, 300);
            if (string.IsNullOrWhiteSpace(title) ||
                !SourceUrlClassifier.TryValidateHttpUrl(item.Link, out var validUrl))
            {
                continue;
            }

            var epoch = item.LastActivityDate > 0 ? item.LastActivityDate : item.CreationDate;
            DateTimeOffset? publishedAt = epoch > 0
                ? DateTimeOffset.FromUnixTimeSeconds(epoch)
                : null;

            var tagText = item.Tags is { Count: > 0 } ? string.Join(", ", item.Tags.Take(5)) : "sap";
            var answeredText = item.IsAnswered ? "已有解答" : "討論中";
            var snippet = $"Stack Overflow 技術討論（標籤：{tagText}；狀態：{answeredText}；評分：{item.Score}；回覆數：{item.AnswerCount}）。";

            drafts.Add(new CollectedSourceDraft(
                SourceType: DataSourceType.TechForum,
                Title: HtmlSnippetCleaner.Truncate(title, 500),
                Url: HtmlSnippetCleaner.Truncate(validUrl, 2048),
                PublishedAt: publishedAt,
                FetchStatus: SourceFetchStatus.Succeeded,
                RawSnippet: snippet));
        }

        return drafts;
    }

    private sealed class StackExchangeResponse
    {
        [JsonPropertyName("items")]
        public List<StackExchangeItem>? Items { get; set; }
    }

    private sealed class StackExchangeItem
    {
        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("link")]
        public string? Link { get; set; }

        [JsonPropertyName("tags")]
        public List<string>? Tags { get; set; }

        [JsonPropertyName("is_answered")]
        public bool IsAnswered { get; set; }

        [JsonPropertyName("score")]
        public int Score { get; set; }

        [JsonPropertyName("answer_count")]
        public int AnswerCount { get; set; }

        [JsonPropertyName("creation_date")]
        public long CreationDate { get; set; }

        [JsonPropertyName("last_activity_date")]
        public long LastActivityDate { get; set; }
    }
}
