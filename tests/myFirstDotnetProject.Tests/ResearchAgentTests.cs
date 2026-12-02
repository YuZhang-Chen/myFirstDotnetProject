using Microsoft.Extensions.Logging.Abstractions;
using myFirstDotnetProject.Agents;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.DataSources.Interfaces;
using myFirstDotnetProject.Services.DataSources.Models;
using Xunit;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace myFirstDotnetProject.Tests;

public class ResearchAgentTests
{
    private static ResearchPlan CreatePlan() =>
        new(
            OriginalTopic: "SAP Joule",
            NormalizedTopic: "SAP Joule",
            ResearchObjective: "了解 SAP Joule 最新進展與架構",
            SubQuestions: ["SAP Joule 支援哪些產品？"],
            SearchKeywords: ["SAP Joule", "SAP Business AI"],
            RecommendedSections: ["執行摘要", "技術分析"]);

    [Fact]
    public async Task CollectAsync_ShouldDeduplicateUrlsAndKeepRicherItem()
    {
        var now = DateTimeOffset.UtcNow;
        var collector1 = new FakeCollector("C1", DataSourceType.SapOfficialDocs, true,
            new SourceCollectionBatch("C1", DataSourceType.SapOfficialDocs, true,
            [
                new CollectedSourceDraft(
                    DataSourceType.SapOfficialDocs,
                    "SAP Joule Overview",
                    "https://www.help.sap.com/docs/joule/?utm_source=test",
                    null,
                    SourceFetchStatus.Succeeded,
                    "Short")
            ]));

        var collector2 = new FakeCollector("C2", DataSourceType.SapOfficialDocs, true,
            new SourceCollectionBatch("C2", DataSourceType.SapOfficialDocs, true,
            [
                new CollectedSourceDraft(
                    DataSourceType.SapOfficialDocs,
                    "SAP Joule Overview",
                    "https://help.sap.com/docs/joule",
                    now.AddDays(-5),
                    SourceFetchStatus.Succeeded,
                    "Much richer official documentation snippet about SAP Joule capabilities.")
            ]));

        var agent = new ResearchAgent(
            [collector1, collector2],
            OptionsFactory.Create(new ResearchDataSourcesOptions()),
            NullLogger<ResearchAgent>.Instance);

        var result = await agent.CollectAsync(CreatePlan());

        Assert.False(result.HasPartialFailures);
        var source = Assert.Single(result.Sources);
        Assert.NotNull(source.PublishedAt);
        Assert.Contains("Much richer", source.RawSnippet);
    }

    [Fact]
    public async Task CollectAsync_WhenOneCollectorFails_ShouldContinueOthersAndMarkPartialFailure()
    {
        var okCollector = new FakeCollector("SAP Help", DataSourceType.SapOfficialDocs, true,
            new SourceCollectionBatch("SAP Help", DataSourceType.SapOfficialDocs, true,
            [
                new CollectedSourceDraft(
                    DataSourceType.SapOfficialDocs,
                    "SAP Joule Guide",
                    "https://help.sap.com/docs/joule",
                    DateTimeOffset.UtcNow.AddDays(-3),
                    SourceFetchStatus.Succeeded,
                    "Official guide")
            ]));

        var throwingCollector = new ThrowingCollector("YouTube", DataSourceType.YouTube);

        var agent = new ResearchAgent(
            [okCollector, throwingCollector],
            OptionsFactory.Create(new ResearchDataSourcesOptions()),
            NullLogger<ResearchAgent>.Instance);

        var result = await agent.CollectAsync(CreatePlan());

        Assert.True(result.HasPartialFailures);
        Assert.Single(result.FailedSourceNotes);
        Assert.Contains("YouTube", result.FailedSourceNotes[0]);
        Assert.Single(result.Sources);
    }

    [Fact]
    public async Task CollectAsync_ShouldPrioritizeRecentAndIncludeHistoricalOnlyWhenRecentInsufficient()
    {
        var now = DateTimeOffset.UtcNow;
        var recent1 = new CollectedSourceDraft(DataSourceType.TechNews, "Recent 1", "https://news.sap.com/r1", now.AddDays(-10), SourceFetchStatus.Succeeded, "r1");
        var recent2 = new CollectedSourceDraft(DataSourceType.TechNews, "Recent 2", "https://news.sap.com/r2", now.AddDays(-20), SourceFetchStatus.Succeeded, "r2");
        var recent3 = new CollectedSourceDraft(DataSourceType.TechNews, "Recent 3", "https://news.sap.com/r3", now.AddDays(-30), SourceFetchStatus.Succeeded, "r3");
        var old1 = new CollectedSourceDraft(DataSourceType.TechForum, "Old 1", "https://stackoverflow.com/q/1", now.AddDays(-600), SourceFetchStatus.Succeeded, "old1");

        // 情境 1：近期資料已達門檻（3 筆）→ 排除過舊歷史資料
        var collectorEnough = new FakeCollector("C", DataSourceType.TechNews, true,
            new SourceCollectionBatch("C", DataSourceType.TechNews, true, [old1, recent2, recent1, recent3]));

        var agentEnough = new ResearchAgent(
            [collectorEnough],
            OptionsFactory.Create(new ResearchDataSourcesOptions
            {
                RecentDaysWindow = 365,
                MinRecentSourcesBeforeHistoricalFallback = 3
            }),
            NullLogger<ResearchAgent>.Instance);

        var resEnough = await agentEnough.CollectAsync(CreatePlan());
        Assert.Equal(3, resEnough.Sources.Count);
        Assert.Equal("Recent 1", resEnough.Sources[0].Title);
        Assert.DoesNotContain(resEnough.Sources, s => s.Title == "Old 1");

        // 情境 2：近期資料不足（僅 1 筆 < 門檻 3）→ 自動補充歷史資料
        var collectorSparse = new FakeCollector("C", DataSourceType.TechNews, true,
            new SourceCollectionBatch("C", DataSourceType.TechNews, true, [old1, recent1]));

        var agentSparse = new ResearchAgent(
            [collectorSparse],
            OptionsFactory.Create(new ResearchDataSourcesOptions
            {
                RecentDaysWindow = 365,
                MinRecentSourcesBeforeHistoricalFallback = 3
            }),
            NullLogger<ResearchAgent>.Instance);

        var resSparse = await agentSparse.CollectAsync(CreatePlan());
        Assert.Equal(2, resSparse.Sources.Count);
        Assert.Equal("Recent 1", resSparse.Sources[0].Title);
        Assert.Equal("Old 1", resSparse.Sources[1].Title);
    }

    private sealed class FakeCollector : ISourceCollector
    {
        private readonly SourceCollectionBatch _batch;

        public FakeCollector(string name, DataSourceType type, bool isEnabled, SourceCollectionBatch batch)
        {
            Name = name;
            PrimarySourceType = type;
            IsEnabled = isEnabled;
            _batch = batch;
        }

        public string Name { get; }
        public DataSourceType PrimarySourceType { get; }
        public bool IsEnabled { get; }

        public Task<SourceCollectionBatch> CollectAsync(SourceSearchRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(_batch);
    }

    private sealed class ThrowingCollector : ISourceCollector
    {
        public ThrowingCollector(string name, DataSourceType type)
        {
            Name = name;
            PrimarySourceType = type;
        }

        public string Name { get; }
        public DataSourceType PrimarySourceType { get; }
        public bool IsEnabled => true;

        public Task<SourceCollectionBatch> CollectAsync(SourceSearchRequest request, CancellationToken cancellationToken = default) =>
            throw new HttpRequestException("Simulated network timeout");
    }
}
