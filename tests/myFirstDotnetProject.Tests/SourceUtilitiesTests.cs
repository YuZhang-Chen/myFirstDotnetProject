using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Services.DataSources;
using myFirstDotnetProject.Services.DataSources.Models;
using Xunit;

namespace myFirstDotnetProject.Tests;

public class SourceUtilitiesTests
{
    [Theory]
    [InlineData("https://help.sap.com/docs/SAP_S4HANA_CLOUD/abc", DataSourceType.SapOfficialDocs)]
    [InlineData("https://developers.sap.com/tutorials/cap-node.html", DataSourceType.SapOfficialDocs)]
    [InlineData("https://community.sap.com/t5/technology-blogs/post/123", DataSourceType.SapCommunity)]
    [InlineData("https://www.sap.com/products/erp/s4hana.html", DataSourceType.SapOfficialWebsite)]
    [InlineData("https://news.sap.com/2026/01/sap-joule/", DataSourceType.SapOfficialWebsite)]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", DataSourceType.YouTube)]
    [InlineData("https://youtu.be/abc12345", DataSourceType.YouTube)]
    [InlineData("https://stackoverflow.com/questions/12345/sap-abap", DataSourceType.TechForum)]
    [InlineData("https://www.zdnet.com/article/sap-btp-update/", DataSourceType.TechNews)]
    [InlineData("https://example.org/custom-article", DataSourceType.Other)]
    public void Classify_ShouldMapKnownDomainsCorrectly(string url, DataSourceType expected)
    {
        var result = SourceUrlClassifier.Classify(url);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void NormalizeUrlForDeduplication_ShouldStripTrackingParamsAndTrailingSlash()
    {
        var url1 = "https://www.help.sap.com/docs/SAP_BTP/?utm_source=google&utm_medium=cpc&id=42";
        var url2 = "https://help.sap.com/docs/SAP_BTP?id=42";

        Assert.Equal(
            SourceUrlClassifier.NormalizeUrlForDeduplication(url2),
            SourceUrlClassifier.NormalizeUrlForDeduplication(url1));
    }

    [Fact]
    public void HtmlSnippetCleaner_ShouldStripTagsDecodeEntitiesAndTruncate()
    {
        var raw = "<p>SAP <b>S/4HANA</b> &amp; Clean Core&nbsp;&nbsp;guide</p>";
        var cleaned = HtmlSnippetCleaner.Clean(raw, 200);

        Assert.Equal("SAP S/4HANA & Clean Core guide", cleaned);

        var truncated = HtmlSnippetCleaner.Clean(raw, 11);
        Assert.Equal("SAP S/4HANA…", truncated);
    }

    [Fact]
    public void SourceQueryBuilder_ShouldEnsureSapPrefixAndScoreRelevance()
    {
        var request = new SourceSearchRequest(
            Topic: "Clean Core",
            Keywords: ["Clean Core", "ABAP Cloud"],
            MaxResults: 4,
            PreferPublishedAfter: null);

        Assert.Equal("SAP Clean Core", SourceQueryBuilder.BuildPrimaryQuery(request, ensureSapPrefix: true));
        Assert.Equal("Clean Core", SourceQueryBuilder.BuildPrimaryQuery(request, ensureSapPrefix: false));

        var tokens = SourceQueryBuilder.ExtractMatchTokens(request);
        var highScore = SourceQueryBuilder.CalculateRelevanceScore("SAP Clean Core with ABAP Cloud", "overview", tokens);
        var zeroScore = SourceQueryBuilder.CalculateRelevanceScore("Cooking Pasta", "Italian recipe", tokens);

        Assert.True(highScore > 0);
        Assert.Equal(0, zeroScore);
    }
}
