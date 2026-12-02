using Microsoft.Extensions.Options;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.Analysis;
using Xunit;

namespace myFirstDotnetProject.Tests;

public class CredibilityEvaluatorTests
{
    private static CredibilityEvaluator CreateEvaluator(AnalysisOptions? options = null) =>
        new(Microsoft.Extensions.Options.Options.Create(options ?? new AnalysisOptions()));

    [Fact]
    public void Evaluate_OfficialSapDocs_ShouldBeHighAndGuardAgainstDowngradeToLow()
    {
        var evaluator = CreateEvaluator();
        var now = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var source = new CollectedSourceDraft(
            DataSourceType.SapOfficialDocs,
            "SAP S/4HANA Clean Core Extensibility Guide",
            "https://help.sap.com/docs/SAP_S4HANA_CLOUD/clean-core",
            now.AddDays(-30),
            SourceFetchStatus.Succeeded,
            "Official SAP documentation describing Clean Core extensibility levels, ABAP Cloud, and side-by-side BTP extensions.");

        var assessment = evaluator.Evaluate(source, now);

        Assert.Equal(CredibilityLevel.High, assessment.BaselineLevel);
        Assert.Equal(CredibilityLevel.Medium, assessment.MinAllowedLevel);
        Assert.Equal(CredibilityLevel.High, assessment.MaxAllowedLevel);
        Assert.Equal(CredibilityLevel.Medium, evaluator.Calibrate(assessment, CredibilityLevel.Low));
        Assert.Equal(CredibilityLevel.High, evaluator.Calibrate(assessment, CredibilityLevel.High));
    }

    [Fact]
    public void Evaluate_SapCommunityAndTechNews_ShouldBeMediumByDefault()
    {
        var evaluator = CreateEvaluator();
        var now = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var community = new CollectedSourceDraft(
            DataSourceType.SapCommunity,
            "Implementing Clean Core in S/4HANA",
            "https://community.sap.com/t5/blogs/clean-core",
            now.AddDays(-60),
            SourceFetchStatus.Succeeded,
            "Community blog sharing practical lessons learned from migrating classic custom ABAP code to ABAP Cloud.");

        var techNews = new CollectedSourceDraft(
            DataSourceType.TechNews,
            "SAP Expands Joule AI Capabilities",
            "https://www.zdnet.com/article/sap-joule-ai/",
            now.AddDays(-10),
            SourceFetchStatus.Succeeded,
            "SAP announced new Joule copilot integrations across S/4HANA Cloud and SuccessFactors.");

        Assert.Equal(CredibilityLevel.Medium, evaluator.Evaluate(community, now).BaselineLevel);
        Assert.Equal(CredibilityLevel.Medium, evaluator.Evaluate(techNews, now).BaselineLevel);
    }

    [Fact]
    public void Evaluate_UnknownSourceOrFailedFetch_ShouldBeLowAndGuardAgainstUpgradeToHigh()
    {
        var evaluator = CreateEvaluator();
        var now = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

        var unknown = new CollectedSourceDraft(
            DataSourceType.Other,
            "Random blog post about SAP",
            "http://example-random-blog.org/sap-tips",
            null,
            SourceFetchStatus.Succeeded,
            "Short note.");

        var failed = new CollectedSourceDraft(
            DataSourceType.SapOfficialDocs,
            "Unreachable SAP Help page",
            "https://help.sap.com/broken",
            null,
            SourceFetchStatus.Failed,
            string.Empty,
            "HTTP 503");

        var unknownAssessment = evaluator.Evaluate(unknown, now);
        var failedAssessment = evaluator.Evaluate(failed, now);

        Assert.Equal(CredibilityLevel.Low, unknownAssessment.BaselineLevel);
        Assert.Equal(CredibilityLevel.Medium, evaluator.Calibrate(unknownAssessment, CredibilityLevel.High));

        Assert.Equal(CredibilityLevel.Low, failedAssessment.BaselineLevel);
        Assert.Equal(CredibilityLevel.Low, evaluator.Calibrate(failedAssessment, CredibilityLevel.High));
    }

    [Fact]
    public void Calibrate_WhenLlmReturnsNullOrUnassessed_ShouldReturnBaselineLevel()
    {
        var evaluator = CreateEvaluator();
        var source = new CollectedSourceDraft(
            DataSourceType.SapOfficialWebsite,
            "SAP News Center: SAP Business AI",
            "https://news.sap.com/2026/11/sap-business-ai/",
            DateTimeOffset.UtcNow.AddDays(-5),
            SourceFetchStatus.Succeeded,
            "SAP introduces new Business AI capabilities integrated across enterprise cloud applications.");

        var assessment = evaluator.Evaluate(source);

        Assert.Equal(assessment.BaselineLevel, evaluator.Calibrate(assessment, null));
        Assert.Equal(assessment.BaselineLevel, evaluator.Calibrate(assessment, CredibilityLevel.Unassessed));
    }
}
