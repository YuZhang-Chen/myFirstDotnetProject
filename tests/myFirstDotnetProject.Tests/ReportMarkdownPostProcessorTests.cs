using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Services.Reporting;
using Xunit;

namespace myFirstDotnetProject.Tests;

public class ReportMarkdownPostProcessorTests
{
    private readonly ReportMarkdownPostProcessor _processor = new();

    private static AnalyzedSourceItem CreateSource(
        string title,
        string url,
        DataSourceType type = DataSourceType.SapOfficialDocs,
        CredibilityLevel credibility = CredibilityLevel.High,
        DateTimeOffset? publishedAt = null)
    {
        var draft = new CollectedSourceDraft(
            type,
            title,
            url,
            publishedAt,
            SourceFetchStatus.Succeeded,
            "raw snippet");
        return new AnalyzedSourceItem(draft, credibility, IsDuplicate: false, Summary: "摘要內容");
    }

    [Fact]
    public void Process_ShouldStripOuterMarkdownFenceAndEnsureH1Heading()
    {
        var raw = """
            ```markdown
            ## 執行摘要
            SAP Clean Core 是 S/4HANA 轉型核心策略 [1]。

            ## 技術分析
            透過 SAP BTP Side-by-Side 擴充維持核心潔淨。
            ```
            """;

        var sources = new List<AnalyzedSourceItem>
        {
            CreateSource("SAP Clean Core 指南", "https://help.sap.com/clean-core", publishedAt: new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero))
        };

        var result = _processor.Process(raw, "SAP Clean Core", sources);

        Assert.StartsWith("# SAP Clean Core 研究報告", result.ReportMarkdown);
        Assert.DoesNotContain("```markdown", result.ReportMarkdown);
        Assert.Contains("## 資料來源引用", result.ReportMarkdown);
        Assert.Contains("[SAP Clean Core 指南](https://help.sap.com/clean-core)", result.ReportMarkdown);
        Assert.Contains("2026-05-01", result.ReportMarkdown);
        Assert.Equal(["執行摘要", "技術分析", "資料來源引用"], result.SectionTitles);
    }

    [Fact]
    public void Process_ShouldReplaceTrailingLlmReferencesWithDeterministicTable()
    {
        var raw = """
            # SAP BTP 研究報告

            ## 執行摘要
            重點摘要 [1]。

            ## 資料來源引用
            - [1] 幻覺網址 https://fake.example.com
            """;

        var sources = new List<AnalyzedSourceItem>
        {
            CreateSource("SAP BTP 官方文件 | 總覽", "https://help.sap.com/btp", DataSourceType.SapOfficialDocs, CredibilityLevel.High)
        };

        var result = _processor.Process(raw, "SAP BTP", sources);

        Assert.DoesNotContain("https://fake.example.com", result.ReportMarkdown);
        Assert.Contains("https://help.sap.com/btp", result.ReportMarkdown);
        Assert.Contains("SAP BTP 官方文件 \\| 總覽", result.ReportMarkdown);
        Assert.Equal(1, result.SectionTitles.Count(t => t == "資料來源引用"));
    }

    [Fact]
    public void Process_WhenNoActiveSources_ShouldAppendDataLimitationNoticeWithoutFabrication()
    {
        var raw = "# SAP Joule 研究報告\n\n## 執行摘要\n目前資料有限。";

        var result = _processor.Process(raw, "SAP Joule", []);

        Assert.Contains("## 資料來源引用", result.ReportMarkdown);
        Assert.Contains("未能取得足夠的有效外部資料來源", result.ReportMarkdown);
        Assert.DoesNotContain("| 編號 |", result.ReportMarkdown);
    }

    [Fact]
    public void Process_ShouldIgnoreH2InsideFencedCodeBlocksWhenExtractingHeadings()
    {
        var raw = """
            # SAP CAP 研究報告

            ## 技術分析
            ```bash
            ## not-a-heading
            cds init my-app
            ```

            ## 趨勢分析
            持續成長。
            """;

        var result = _processor.Process(raw, "SAP CAP", [], appendDeterministicReferences: false);

        Assert.Equal(["技術分析", "趨勢分析"], result.SectionTitles);
    }
}
