using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.DataSources.Collectors;
using myFirstDotnetProject.Services.DataSources.Interfaces;
using myFirstDotnetProject.Services.DataSources.Models;
using myFirstDotnetProject.Services.DataSources.WebSearch;
using Xunit;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace myFirstDotnetProject.Tests;

public class SourceCollectorsTests
{
    private static SourceSearchRequest CreateRequest(string topic = "SAP S/4HANA Clean Core") =>
        new(
            Topic: topic,
            Keywords: ["SAP S/4HANA Clean Core", "ABAP Cloud"],
            MaxResults: 4,
            PreferPublishedAfter: DateTimeOffset.UtcNow.AddDays(-365),
            IncludeHistoricalFallback: true);

    [Fact]
    public async Task SapHelpPortalCollector_ShouldParseJsonResultsAndResolveRelativeUrl()
    {
        var json = """
            {
              "data": {
                "results": [
                  {
                    "title": "<b>Clean Core</b> Extensibility Guide",
                    "url": "/docs/SAP_S4HANA_CLOUD/clean-core.html",
                    "snippet": "Learn how to keep your <em>SAP S/4HANA</em> core clean.",
                    "date": "2026-06-15",
                    "product": "SAP S/4HANA Cloud",
                    "version": "2602"
                  }
                ]
              }
            }
            """;

        var factory = new StubHttpClientFactory(_ => JsonResponse(json));
        var collector = new SapHelpPortalCollector(
            factory,
            OptionsFactory.Create(new ResearchDataSourcesOptions()),
            NullLogger<SapHelpPortalCollector>.Instance);

        var batch = await collector.CollectAsync(CreateRequest());

        Assert.True(batch.IsSuccess);
        var item = Assert.Single(batch.Items);
        Assert.Equal(DataSourceType.SapOfficialDocs, item.SourceType);
        Assert.Equal("Clean Core Extensibility Guide", item.Title);
        Assert.Equal("https://help.sap.com/docs/SAP_S4HANA_CLOUD/clean-core.html", item.Url);
        Assert.Contains("SAP S/4HANA Cloud (2602)", item.RawSnippet);
        Assert.NotNull(item.PublishedAt);
    }

    [Fact]
    public async Task SapHelpPortalCollector_WhenHttpFails_ShouldReturnFailedBatchWithoutThrowing()
    {
        var factory = new StubHttpClientFactory(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var collector = new SapHelpPortalCollector(
            factory,
            OptionsFactory.Create(new ResearchDataSourcesOptions()),
            NullLogger<SapHelpPortalCollector>.Instance);

        var batch = await collector.CollectAsync(CreateRequest());

        Assert.False(batch.IsSuccess);
        Assert.Empty(batch.Items);
        Assert.NotNull(batch.ErrorMessage);
    }

    [Fact]
    public async Task StackOverflowSourceCollector_ShouldParseQuestionsAndFallbackWhenEmpty()
    {
        var callCount = 0;
        var fallbackJson = """
            {
              "items": [
                {
                  "title": "How to implement SAP Clean Core with RAP?",
                  "link": "https://stackoverflow.com/questions/99999/sap-clean-core-rap",
                  "tags": ["sap", "abap", "sap-btp"],
                  "is_answered": true,
                  "score": 12,
                  "answer_count": 3,
                  "creation_date": 1767225600,
                  "last_activity_date": 1767312000
                }
              ]
            }
            """;

        var factory = new StubHttpClientFactory(_ =>
        {
            callCount++;
            return callCount == 1
                ? JsonResponse("""{"items":[]}""")
                : JsonResponse(fallbackJson);
        });

        var collector = new StackOverflowSourceCollector(
            factory,
            OptionsFactory.Create(new ResearchDataSourcesOptions()),
            NullLogger<StackOverflowSourceCollector>.Instance);

        var batch = await collector.CollectAsync(CreateRequest());

        Assert.Equal(2, callCount);
        Assert.True(batch.IsSuccess);
        var item = Assert.Single(batch.Items);
        Assert.Equal(DataSourceType.TechForum, item.SourceType);
        Assert.Contains("已有解答", item.RawSnippet);
        Assert.NotNull(item.PublishedAt);
    }

    [Fact]
    public async Task GoogleNewsRssCollector_ShouldParseRssFeedItems()
    {
        var rssXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <rss version="2.0">
              <channel>
                <title>Google News</title>
                <link>https://news.google.com</link>
                <description>News</description>
                <item>
                  <title>SAP announces new S/4HANA Clean Core AI capabilities</title>
                  <link>https://news.google.com/rss/articles/sap-clean-core-2026</link>
                  <pubDate>Tue, 01 Dec 2026 08:00:00 GMT</pubDate>
                  <description><![CDATA[<a href="https://example.com">SAP</a> expands Clean Core tooling.]]></description>
                </item>
              </channel>
            </rss>
            """;

        var factory = new StubHttpClientFactory(_ => XmlResponse(rssXml));
        var collector = new GoogleNewsRssCollector(
            factory,
            OptionsFactory.Create(new ResearchDataSourcesOptions()),
            NullLogger<GoogleNewsRssCollector>.Instance);

        var batch = await collector.CollectAsync(CreateRequest());

        Assert.True(batch.IsSuccess);
        var item = Assert.Single(batch.Items);
        Assert.Equal(DataSourceType.TechNews, item.SourceType);
        Assert.Contains("Clean Core", item.Title);
        Assert.Equal("SAP expands Clean Core tooling.", item.RawSnippet);
        Assert.NotNull(item.PublishedAt);
    }

    [Fact]
    public async Task SapRssSourceCollector_ShouldFilterRelevantItemsAcrossFeeds()
    {
        var rssXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <rss version="2.0">
              <channel>
                <title>SAP News</title>
                <link>https://news.sap.com</link>
                <description>SAP</description>
                <item>
                  <title>Accelerating SAP S/4HANA Clean Core with ABAP Cloud</title>
                  <link>https://news.sap.com/2026/11/clean-core-abap-cloud/</link>
                  <pubDate>Mon, 30 Nov 2026 10:00:00 GMT</pubDate>
                  <description>Deep dive into Clean Core architecture.</description>
                </item>
                <item>
                  <title>Unrelated Sports Sponsorship Announcement</title>
                  <link>https://news.sap.com/2026/11/sports/</link>
                  <pubDate>Mon, 30 Nov 2026 10:00:00 GMT</pubDate>
                  <description>Tennis tournament update.</description>
                </item>
              </channel>
            </rss>
            """;

        var factory = new StubHttpClientFactory(req =>
            req.RequestUri!.Host.Contains("news.sap.com", StringComparison.OrdinalIgnoreCase)
                ? XmlResponse(rssXml)
                : new HttpResponseMessage(HttpStatusCode.NotFound));

        var collector = new SapRssSourceCollector(
            factory,
            OptionsFactory.Create(new ResearchDataSourcesOptions()),
            NullLogger<SapRssSourceCollector>.Instance);

        var batch = await collector.CollectAsync(CreateRequest());

        // 一個 feed 成功、一個 feed 404 → 保留成功來源並回報部分失敗註記
        Assert.False(batch.IsSuccess);
        Assert.NotNull(batch.ErrorMessage);
        var item = Assert.Single(batch.Items);
        Assert.Equal(DataSourceType.SapOfficialWebsite, item.SourceType);
        Assert.Contains("Clean Core", item.Title);
    }

    [Fact]
    public async Task YouTubeSourceCollector_WhenApiKeyConfigured_ShouldUseDataApiV3()
    {
        var ytJson = """
            {
              "items": [
                {
                  "id": { "videoId": "abc123XYZ" },
                  "snippet": {
                    "title": "SAP S/4HANA Clean Core Deep Dive",
                    "description": "Official walkthrough of ABAP Cloud and Clean Core.",
                    "channelTitle": "SAP Developers",
                    "publishedAt": "2026-10-15T12:00:00Z"
                  }
                }
              ]
            }
            """;

        var factory = new StubHttpClientFactory(_ => JsonResponse(ytJson));
        var options = new ResearchDataSourcesOptions { YouTubeApiKey = "test-yt-key" };
        var collector = new YouTubeSourceCollector(
            factory,
            new StubWebSearchClient(configured: false),
            OptionsFactory.Create(options),
            NullLogger<YouTubeSourceCollector>.Instance);

        var batch = await collector.CollectAsync(CreateRequest());

        Assert.True(batch.IsSuccess);
        var item = Assert.Single(batch.Items);
        Assert.Equal(DataSourceType.YouTube, item.SourceType);
        Assert.Equal("https://www.youtube.com/watch?v=abc123XYZ", item.Url);
        Assert.Contains("SAP Developers", item.RawSnippet);
    }

    [Fact]
    public async Task YouTubeSourceCollector_WhenNoYtKeyButWebSearchConfigured_ShouldFallbackToWebSearch()
    {
        var factory = new StubHttpClientFactory(_ => throw new InvalidOperationException("Should not call HTTP directly"));
        var webSearch = new StubWebSearchClient(
            configured: true,
            items:
            [
                new WebSearchResultItem(
                    "SAP Joule & Clean Core Demo",
                    "https://www.youtube.com/watch?v=demo001",
                    "Video demo of SAP Joule",
                    DateTimeOffset.UtcNow.AddDays(-10))
            ]);

        var collector = new YouTubeSourceCollector(
            factory,
            webSearch,
            OptionsFactory.Create(new ResearchDataSourcesOptions()),
            NullLogger<YouTubeSourceCollector>.Instance);

        var batch = await collector.CollectAsync(CreateRequest());

        Assert.True(batch.IsSuccess);
        var item = Assert.Single(batch.Items);
        Assert.Equal(DataSourceType.YouTube, item.SourceType);
        Assert.Equal("https://www.youtube.com/watch?v=demo001", item.Url);
    }

    [Fact]
    public async Task YouTubeSourceCollector_WhenZeroKeyMode_ShouldUseOfficialChannelAtomFeed()
    {
        var atomXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <feed xmlns="http://www.w3.org/2005/Atom">
              <title>SAP Developers</title>
              <entry>
                <id>yt:video:feed123</id>
                <title>ABAP Cloud and Clean Core Best Practices</title>
                <link rel="alternate" href="https://www.youtube.com/watch?v=feed123"/>
                <published>2026-11-20T09:00:00+00:00</published>
                <summary>Learn Clean Core patterns.</summary>
              </entry>
            </feed>
            """;

        var factory = new StubHttpClientFactory(_ => XmlResponse(atomXml));
        var collector = new YouTubeSourceCollector(
            factory,
            new StubWebSearchClient(configured: false),
            OptionsFactory.Create(new ResearchDataSourcesOptions()),
            NullLogger<YouTubeSourceCollector>.Instance);

        var batch = await collector.CollectAsync(CreateRequest());

        Assert.True(batch.IsSuccess);
        Assert.NotEmpty(batch.Items);
        Assert.Equal("https://www.youtube.com/watch?v=feed123", batch.Items[0].Url);
    }

    [Fact]
    public async Task TavilyWebSearchClient_ShouldParseResponseCorrectly()
    {
        var tavilyJson = """{"results":[{"title":"Tavily SAP Doc","url":"https://help.sap.com/t1","content":"Tavily snippet","published_date":"2026-11-01"}]}""";

        var tavily = new TavilyWebSearchClient(
            new StubHttpClientFactory(_ => JsonResponse(tavilyJson)),
            OptionsFactory.Create(new ResearchDataSourcesOptions { WebSearchProvider = "Tavily", WebSearchApiKey = "k" }));

        var tRes = await tavily.SearchAsync("SAP BTP", 3);

        var item = Assert.Single(tRes);
        Assert.Equal("https://help.sap.com/t1", item.Url);
        Assert.Equal("Tavily SAP Doc", item.Title);
        Assert.Equal("Tavily snippet", item.Snippet);
        Assert.NotNull(item.PublishedAt);
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private static HttpResponseMessage XmlResponse(string xml) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(xml, Encoding.UTF8, "application/xml")
        };

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHttpClientFactory(Func<HttpRequestMessage, HttpResponseMessage> responder) =>
            _responder = responder;

        public HttpClient CreateClient(string name) =>
            new(new StubHttpMessageHandler(_responder));
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) =>
            _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_responder(request));
    }

    private sealed class StubWebSearchClient : IWebSearchClient
    {
        private readonly IReadOnlyList<WebSearchResultItem> _items;

        public StubWebSearchClient(bool configured, IReadOnlyList<WebSearchResultItem>? items = null)
        {
            IsConfigured = configured;
            _items = items ?? [];
        }

        public string ProviderName => "StubSearch";
        public bool IsConfigured { get; }

        public Task<IReadOnlyList<WebSearchResultItem>> SearchAsync(
            string query,
            int maxResults,
            DateTimeOffset? publishedAfter = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(_items);
    }
}
