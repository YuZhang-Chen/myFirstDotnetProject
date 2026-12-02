using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.DataSources.Interfaces;
using myFirstDotnetProject.Services.DataSources.Models;

namespace myFirstDotnetProject.Services.DataSources.WebSearch;

public class TavilyWebSearchClient : IWebSearchClient
{
    public const string HttpClientName = "WebSearch.Tavily";

    private readonly HttpClient _httpClient;
    private readonly ResearchDataSourcesOptions _options;

    public TavilyWebSearchClient(
        IHttpClientFactory httpClientFactory,
        IOptions<ResearchDataSourcesOptions> options)
    {
        _httpClient = httpClientFactory.CreateClient(HttpClientName);
        _options = options.Value;
    }

    public string ProviderName => "Tavily";

    public bool IsConfigured =>
        _options.HasWebSearchKey &&
        string.Equals(_options.ResolvedWebSearchProvider, "Tavily", StringComparison.OrdinalIgnoreCase);

    public async Task<IReadOnlyList<WebSearchResultItem>> SearchAsync(
        string query,
        int maxResults,
        DateTimeOffset? publishedAfter = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsConfigured || string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        int? days = null;
        if (publishedAfter.HasValue)
        {
            var spanDays = (int)Math.Ceiling((DateTimeOffset.UtcNow - publishedAfter.Value).TotalDays);
            if (spanDays > 0)
            {
                days = Math.Clamp(spanDays, 1, 365);
            }
        }

        var requestBody = new
        {
            api_key = _options.WebSearchApiKey.Trim(),
            query = query.Trim(),
            search_depth = "basic",
            max_results = Math.Clamp(maxResults, 1, 10),
            include_answer = false,
            include_raw_content = false,
            days
        };

        using var response = await _httpClient.PostAsJsonAsync(
            "https://api.tavily.com/search",
            requestBody,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadFromJsonAsync<TavilyResponse>(cancellationToken);
        if (payload?.Results is null || payload.Results.Count == 0)
        {
            return [];
        }

        var items = new List<WebSearchResultItem>(payload.Results.Count);
        foreach (var result in payload.Results)
        {
            if (string.IsNullOrWhiteSpace(result.Title) ||
                !SourceUrlClassifier.TryValidateHttpUrl(result.Url, out var validUrl))
            {
                continue;
            }

            DateTimeOffset? publishedAt = DateTimeOffset.TryParse(result.PublishedDate, out var parsed)
                ? parsed.ToUniversalTime()
                : null;

            items.Add(new WebSearchResultItem(
                Title: HtmlSnippetCleaner.Clean(result.Title, 300),
                Url: validUrl,
                Snippet: HtmlSnippetCleaner.Clean(result.Content, 500),
                PublishedAt: publishedAt));
        }

        return items;
    }

    private sealed class TavilyResponse
    {
        [JsonPropertyName("results")]
        public List<TavilyResultItem>? Results { get; set; }
    }

    private sealed class TavilyResultItem
    {
        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("url")]
        public string? Url { get; set; }

        [JsonPropertyName("content")]
        public string? Content { get; set; }

        [JsonPropertyName("published_date")]
        public string? PublishedDate { get; set; }
    }
}
