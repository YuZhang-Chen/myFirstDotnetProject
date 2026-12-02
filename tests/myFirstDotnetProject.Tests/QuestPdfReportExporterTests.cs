using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.Reporting;
using myFirstDotnetProject.ViewModels;
using Xunit;

namespace myFirstDotnetProject.Tests;

public class QuestPdfReportExporterTests
{
    private static QuestPdfReportExporter CreateExporter() => new(
        Microsoft.Extensions.Options.Options.Create(new ReportOptions()),
        NullLogger<QuestPdfReportExporter>.Instance);

    [Fact]
    public void Export_WithRichTraditionalChineseMarkdownAndTables_ShouldGenerateValidPdfBytes()
    {
        var exporter = CreateExporter();
        var detail = new ResearchDetailViewModel
        {
            Id = 42,
            Topic = "SAP S/4HANA Clean Core 與 BTP 擴充策略",
            Status = ResearchStatus.PartiallyCompleted,
            CurrentStage = ResearchStage.Completed,
            ProgressPercentage = 100,
            ErrorMessage = "部分資料來源未能取得：YouTube API 逾時",
            CreatedAt = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(8)),
            CompletedAt = new DateTimeOffset(2026, 12, 1, 10, 3, 25, TimeSpan.FromHours(8)),
            ReportMarkdown = """
                # SAP S/4HANA Clean Core 與 BTP 擴充策略 研究報告

                ## 執行摘要
                本報告深入分析 **SAP S/4HANA** 之 *Clean Core* 架構原則與 `ABAP Cloud` 導入實務 [1]。

                > Clean Core 的核心價值在於降低升級成本與技術債。

                ## 技術比較
                | 擴充模式 | 適用場景 | 耦合度 |
                | :--- | :--- | :--- |
                | Key User Extensibility | 輕量欄位與表單調整 | 低 |
                | Developer Extensibility (ABAP Cloud) | 核心資料緊密整合 | 中 |
                | Side-by-Side (SAP BTP) | 獨立微服務與跨系統整合 | 極低 |

                ## 範例程式碼與清單
                1. 評估現有客製程式碼
                2. 規劃分階段遷移至 BTP
                   - 優先採用標準 API
                   - 使用 SAP Build 或 CAP

                ```abap
                SELECT * FROM i_product INTO TABLE @DATA(lt_products) UP TO 10 ROWS.
                ```

                ---

                ## 資料來源引用

                | 編號 | 來源標題 | 來源類型 | 可信度 | 發布日期 |
                | :--- | :--- | :--- | :--- | :--- |
                | [1] | [SAP Clean Core 官方文件](https://help.sap.com/clean-core) | SAP 官方文件 | 高 | 2026-11-15 |
                """,
            Sources =
            [
                new ResearchSourceViewModel
                {
                    Id = 1,
                    SourceType = DataSourceType.SapOfficialDocs,
                    Title = "SAP Clean Core 官方文件",
                    Url = "https://help.sap.com/clean-core",
                    Credibility = CredibilityLevel.High,
                    FetchStatus = SourceFetchStatus.Succeeded,
                    IsDuplicate = false,
                    PublishedAt = new DateTimeOffset(2026, 11, 15, 0, 0, 0, TimeSpan.Zero)
                }
            ]
        };

        var result = exporter.Export(detail);

        Assert.Equal("application/pdf", result.ContentType);
        Assert.StartsWith("SAP_Report_42_", result.FileName);
        Assert.EndsWith(".pdf", result.FileName);
        Assert.NotNull(result.Content);
        Assert.True(result.Content.Length > 1000, "產生的 PDF 內容過小，可能未正確渲染。");

        var header = Encoding.ASCII.GetString(result.Content, 0, 5);
        Assert.Equal("%PDF-", header);
    }

    [Fact]
    public void Export_WhenReportMarkdownIsEmpty_ShouldThrowInvalidOperationException()
    {
        var exporter = CreateExporter();
        var detail = new ResearchDetailViewModel
        {
            Id = 7,
            Topic = "SAP Joule",
            ReportMarkdown = "   "
        };

        Assert.Throws<InvalidOperationException>(() => exporter.Export(detail));
    }

    [Fact]
    public void BuildSafeFileName_ShouldRemoveInvalidCharactersAndLimitLength()
    {
        var timestamp = new DateTimeOffset(2026, 12, 2, 19, 0, 0, TimeSpan.FromHours(8));
        var fileName = QuestPdfReportExporter.BuildSafeFileName(
            15,
            "SAP S/4HANA: Clean Core? *Ultra Long Topic Name Exceeding Forty Characters Limit*",
            timestamp);

        Assert.StartsWith("SAP_Report_15_", fileName);
        Assert.EndsWith("_20261202.pdf", fileName);
        Assert.DoesNotContain("/", fileName);
        Assert.DoesNotContain(":", fileName);
        Assert.DoesNotContain("?", fileName);
        Assert.DoesNotContain("*", fileName);
    }
}
