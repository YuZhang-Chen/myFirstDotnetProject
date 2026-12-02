using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.DataSources.Interfaces;
using myFirstDotnetProject.Services.DataSources.Models;

namespace myFirstDotnetProject.Services.DataSources.Collectors;

public class SapHelpPortalCollector : ISourceCollector
{
    public const string HttpClientName = "DataSource.SapHelpPortal";

    private static readonly Uri BaseHelpUri = new("https://help.sap.com");

    private readonly HttpClient _httpClient;
    private readonly ResearchDataSourcesOptions _options;
    private readonly ILogger<SapHelpPortalCollector> _logger;

    public SapHelpPortalCollector(
        IHttpClientFactory httpClientFactory,
        IOptions<ResearchDataSourcesOptions> options,
        ILogger<SapHelpPortalCollector> logger)
    {
        _httpClient = httpClientFactory.CreateClient(HttpClientName);
        _options = options.Value;
        _logger = logger;
    }

    public string Name => "SAP Help Portal 官方文件";

    public DataSourceType PrimarySourceType => DataSourceType.SapOfficialDocs;

    public bool IsEnabled => _options.EnableSapHelpPortal;

    public async Task<SourceCollectionBatch> CollectAsync(
        SourceSearchRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var query = SourceQueryBuilder.BuildPrimaryQuery(request, ensureSapPrefix: false);
            var max = Math.Clamp(request.MaxResults, 1, 10);
            var endpoint = $"https://help.sap.com/http.svc/search?q={Uri.EscapeDataString(query)}&language=en-US&format=json&to={max}&state=PRODUCTION";

            using var response = await _httpClient.GetAsync(endpoint, cancellationToken);
            response.EnsureSuccessStatusCode();

            var payload = await response.Content.ReadFromJsonAsync<SapHelpSearchResponse>(cancellationToken);
            var results = payload?.Data?.Results;
            if (results is null || results.Count == 0)
            {
                return new SourceCollectionBatch(Name, PrimarySourceType, IsSuccess: true, Items: []);
            }

            var drafts = new List<CollectedSourceDraft>(results.Count);
            foreach (var item in results)
            {
                var title = HtmlSnippetCleaner.Clean(item.Title, 300);
                var resolvedUrl = ResolveHelpUrl(item.Url);
                if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(resolvedUrl))
                {
                    continue;
                }

                var snippetParts = new List<string>();
                if (!string.IsNullOrWhiteSpace(item.Product))
                {
                    var productInfo = string.IsNullOrWhiteSpace(item.Version)
                        ? item.Product.Trim()
                        : $"{item.Product.Trim()} ({item.Version.Trim()})";
                    snippetParts.Add($"產品：{productInfo}");
                }

                var cleanedSnippet = HtmlSnippetCleaner.Clean(item.Snippet, 420);
                if (!string.IsNullOrWhiteSpace(cleanedSnippet))
                {
                    snippetParts.Add(cleanedSnippet);
                }

                DateTimeOffset? publishedAt = DateTimeOffset.TryParse(item.Date, out var parsedDate)
                    ? parsedDate.ToUniversalTime()
                    : null;

                drafts.Add(new CollectedSourceDraft(
                    SourceType: DataSourceType.SapOfficialDocs,
                    Title: HtmlSnippetCleaner.Truncate(title, 500),
                    Url: HtmlSnippetCleaner.Truncate(resolvedUrl, 2048),
                    PublishedAt: publishedAt,
                    FetchStatus: SourceFetchStatus.Succeeded,
                    RawSnippet: string.Join(" — ", snippetParts)));
            }

            return new SourceCollectionBatch(Name, PrimarySourceType, IsSuccess: true, Items: drafts);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SAP Help Portal 搜尋失敗。");
            return new SourceCollectionBatch(
                Name,
                PrimarySourceType,
                IsSuccess: false,
                Items: [],
                ErrorMessage: $"{Name} 無法取得資料（{ex.Message}）");
        }
    }

    private static string? ResolveHelpUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return null;
        }

        var trimmed = rawUrl.Trim();
        if (SourceUrlClassifier.TryValidateHttpUrl(trimmed, out var absoluteUrl))
        {
            return absoluteUrl;
        }

        if (Uri.TryCreate(BaseHelpUri, trimmed, out var combined) &&
            (combined.Scheme == Uri.UriSchemeHttp || combined.Scheme == Uri.UriSchemeHttps))
        {
            return combined.ToString();
        }

        return null;
    }

    private sealed class SapHelpSearchResponse
    {
        [JsonPropertyName("data")]
        public SapHelpSearchData? Data { get; set; }
    }

    private sealed class SapHelpSearchData
    {
        [JsonPropertyName("results")]
        public List<SapHelpResultItem>? Results { get; set; }
    }

    private sealed class SapHelpResultItem
    {
        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("url")]
        public string? Url { get; set; }

        [JsonPropertyName("snippet")]
        public string? Snippet { get; set; }

        [JsonPropertyName("date")]
        public string? Date { get; set; }

        [JsonPropertyName("product")]
        public string? Product { get; set; }

        [JsonPropertyName("version")]
        public string? Version { get; set; }
    }
}
