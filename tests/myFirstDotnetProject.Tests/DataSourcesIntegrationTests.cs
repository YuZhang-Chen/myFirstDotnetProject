using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using myFirstDotnetProject.Agents;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.DataSources.Collectors;
using myFirstDotnetProject.Services.DataSources.Interfaces;
using myFirstDotnetProject.Services.DataSources.Models;
using Xunit;
using Xunit.Abstractions;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace myFirstDotnetProject.Tests;

[Trait("Category", "Integration")]
public class DataSourcesIntegrationTests
{
    private readonly ITestOutputHelper _output;

    public DataSourcesIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task ResearchAgent_ZeroKeyPublicSources_ShouldCollectRealSapSources()
    {
        var options = OptionsFactory.Create(new ResearchDataSourcesOptions
        {
            HttpTimeoutSeconds = 15,
            MaxResultsPerSource = 3,
            MaxTotalSources = 12
        });

        var httpFactory = new LiveHttpClientFactory();
        var collectors = new ISourceCollector[]
        {
            new SapHelpPortalCollector(httpFactory, options, NullLogger<SapHelpPortalCollector>.Instance),
            new SapRssSourceCollector(httpFactory, options, NullLogger<SapRssSourceCollector>.Instance),
            new StackOverflowSourceCollector(httpFactory, options, NullLogger<StackOverflowSourceCollector>.Instance),
            new GoogleNewsRssCollector(httpFactory, options, NullLogger<GoogleNewsRssCollector>.Instance),
            new YouTubeSourceCollector(httpFactory, new DisabledWebSearchClient(), options, NullLogger<YouTubeSourceCollector>.Instance)
        };

        var agent = new ResearchAgent(collectors, options, NullLogger<ResearchAgent>.Instance);
        var plan = new ResearchPlan(
            OriginalTopic: "SAP S/4HANA Clean Core",
            NormalizedTopic: "SAP S/4HANA Clean Core",
            ResearchObjective: "了解 SAP S/4HANA Clean Core 策略與實務",
            SubQuestions: ["什麼是 Clean Core？"],
            SearchKeywords: ["SAP S/4HANA Clean Core", "ABAP Cloud"],
            RecommendedSections: ["執行摘要", "技術分析"]);

        var result = await agent.CollectAsync(plan);

        _output.WriteLine($"共取得 {result.Sources.Count} 筆真實來源，失敗註記 {result.FailedSourceNotes.Count} 筆。");
        foreach (var src in result.Sources)
        {
            _output.WriteLine($"[{src.SourceType}] {src.Title} ({src.PublishedAt:yyyy-MM-dd}) -> {src.Url}");
        }

        foreach (var note in result.FailedSourceNotes)
        {
            _output.WriteLine($"[WARN] {note}");
        }

        Assert.NotEmpty(result.Sources);
    }

    private sealed class LiveHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            var client = new HttpClient(new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.All
            })
            {
                Timeout = TimeSpan.FromSeconds(15)
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("SAPIntelligenceHub-IntegrationTest/1.0");
            return client;
        }
    }

    private sealed class DisabledWebSearchClient : IWebSearchClient
    {
        public string ProviderName => "None";
        public bool IsConfigured => false;

        public Task<IReadOnlyList<WebSearchResultItem>> SearchAsync(
            string query,
            int maxResults,
            DateTimeOffset? publishedAfter = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<WebSearchResultItem>>([]);
    }
}
