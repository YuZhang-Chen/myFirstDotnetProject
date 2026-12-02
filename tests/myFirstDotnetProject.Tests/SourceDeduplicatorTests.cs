using Microsoft.Extensions.Options;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.Analysis;
using Xunit;

namespace myFirstDotnetProject.Tests;

public class SourceDeduplicatorTests
{
    private static (CredibilityEvaluator Evaluator, SourceDeduplicator Deduplicator) CreateServices()
    {
        var options = Microsoft.Extensions.Options.Options.Create(new AnalysisOptions());
        return (new CredibilityEvaluator(options), new SourceDeduplicator(options));
    }

    [Fact]
    public void Deduplicate_SameNormalizedUrl_ShouldKeepHigherQualitySource()
    {
        var (evaluator, deduplicator) = CreateServices();
        var sources = new List<CollectedSourceDraft>
        {
            new(
                DataSourceType.TechNews,
                "SAP Joule Overview",
                "https://news.sap.com/2026/11/sap-joule/?utm_source=rss",
                null,
                SourceFetchStatus.Succeeded,
                "Short snippet"),
            new(
                DataSourceType.SapOfficialWebsite,
                "SAP Joule Overview",
                "https://www.news.sap.com/2026/11/sap-joule/",
                DateTimeOffset.UtcNow.AddDays(-3),
                SourceFetchStatus.Succeeded,
                "Detailed official SAP News Center announcement explaining SAP Joule capabilities across S/4HANA and BTP.")
        };

        var assessments = sources.Select(s => evaluator.Evaluate(s)).ToList();
        var decisions = deduplicator.Deduplicate(sources, assessments);

        Assert.Equal(2, decisions.Count);
        Assert.True(decisions[0].IsDuplicate);
        Assert.Equal(1, decisions[0].DuplicateOfIndex);
        Assert.False(decisions[1].IsDuplicate);
        Assert.Null(decisions[1].DuplicateOfIndex);
    }

    [Fact]
    public void Deduplicate_SimilarTitleWithDifferentPublisherSuffix_ShouldDetectDuplicateAndPreferOfficial()
    {
        var (evaluator, deduplicator) = CreateServices();
        var sources = new List<CollectedSourceDraft>
        {
            new(
                DataSourceType.TechNews,
                "SAP Launches Next-Generation Joule AI Agents for S/4HANA Cloud - Google News",
                "https://news.google.com/rss/articles/abc123",
                DateTimeOffset.UtcNow.AddDays(-2),
                SourceFetchStatus.Succeeded,
                "SAP Launches Next-Generation Joule AI Agents for S/4HANA Cloud."),
            new(
                DataSourceType.SapOfficialWebsite,
                "SAP Launches Next-Generation Joule AI Agents for S/4HANA Cloud - SAP News Center",
                "https://news.sap.com/2026/11/joule-ai-agents/",
                DateTimeOffset.UtcNow.AddDays(-2),
                SourceFetchStatus.Succeeded,
                "Official release describing collaborative AI agents in SAP Joule integrated with SAP BTP and S/4HANA Cloud.")
        };

        var assessments = sources.Select(s => evaluator.Evaluate(s)).ToList();
        var decisions = deduplicator.Deduplicate(sources, assessments);

        Assert.True(decisions[0].IsDuplicate);
        Assert.Equal(1, decisions[0].DuplicateOfIndex);
        Assert.False(decisions[1].IsDuplicate);
    }

    [Fact]
    public void Deduplicate_ChineseSimilarTitleAndSnippet_ShouldDetectDuplicate()
    {
        var (evaluator, deduplicator) = CreateServices();
        var sources = new List<CollectedSourceDraft>
        {
            new(
                DataSourceType.TechNews,
                "SAP 發表新一代 S/4HANA Clean Core 雲端擴充架構指南 - iThome",
                "https://www.ithome.com.tw/news/100001",
                DateTimeOffset.UtcNow.AddDays(-4),
                SourceFetchStatus.Succeeded,
                "SAP 正式發布新一代 S/4HANA Clean Core 雲端擴充架構指南，協助企業降低升級成本並加速導入 BTP 擴充開發。"),
            new(
                DataSourceType.Other,
                "SAP 發表新一代 S/4HANA Clean Core 雲端擴充架構指南 - 科技新報",
                "https://tech-repost.example.com/sap-clean-core",
                DateTimeOffset.UtcNow.AddDays(-4),
                SourceFetchStatus.Succeeded,
                "SAP 正式發布新一代 S/4HANA Clean Core 雲端擴充架構指南，協助企業降低升級成本並加速導入 BTP 擴充開發。")
        };

        var assessments = sources.Select(s => evaluator.Evaluate(s)).ToList();
        var decisions = deduplicator.Deduplicate(sources, assessments);

        Assert.False(decisions[0].IsDuplicate);
        Assert.True(decisions[1].IsDuplicate);
        Assert.Equal(0, decisions[1].DuplicateOfIndex);
    }

    [Fact]
    public void Deduplicate_DistinctSapTopics_ShouldNotFalsePositive()
    {
        var (evaluator, deduplicator) = CreateServices();
        var sources = new List<CollectedSourceDraft>
        {
            new(
                DataSourceType.SapOfficialDocs,
                "SAP BTP Cloud Application Programming Model (CAP) Overview",
                "https://help.sap.com/docs/btp/cap-overview",
                DateTimeOffset.UtcNow.AddDays(-10),
                SourceFetchStatus.Succeeded,
                "CAP provides a framework of languages, libraries, and tools for building enterprise-grade services on SAP BTP."),
            new(
                DataSourceType.SapOfficialDocs,
                "ABAP RESTful Application Programming Model (RAP) Architecture",
                "https://help.sap.com/docs/abap/rap-architecture",
                DateTimeOffset.UtcNow.AddDays(-10),
                SourceFetchStatus.Succeeded,
                "RAP defines the architecture for efficient end-to-end development of SAP Fiori apps and OData services in ABAP Cloud.")
        };

        var assessments = sources.Select(s => evaluator.Evaluate(s)).ToList();
        var decisions = deduplicator.Deduplicate(sources, assessments);

        Assert.False(decisions[0].IsDuplicate);
        Assert.False(decisions[1].IsDuplicate);
    }
}
