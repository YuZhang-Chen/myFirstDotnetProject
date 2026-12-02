using myFirstDotnetProject.Services.Reporting;
using Xunit;

namespace myFirstDotnetProject.Tests;

public class MarkdownReportRendererTests
{
    private readonly MarkdownReportRenderer _renderer = new();

    [Fact]
    public void RenderToHtml_ShouldRenderTablesWithBootstrapClassesAndExternalLinksWithTargetBlank()
    {
        var markdown = """
            # SAP BTP 報告

            參考 [SAP Help](https://help.sap.com/btp) 進行評估。

            | 方案 | 特色 |
            | :--- | :--- |
            | ABAP Cloud | 內建擴充 |
            | SAP CAP | Side-by-Side |

            > 重要提醒：維持 Clean Core。
            """;

        var html = _renderer.RenderToHtml(markdown);

        Assert.Contains("<h1", html);
        Assert.Contains("class=\"overflow-x-auto my-4 rounded-lg border border-slate-200\"", html);
        Assert.Contains("class=\"report-table w-full border-collapse text-sm text-left\"", html);
        Assert.Contains("target=\"_blank\"", html);
        Assert.Contains("rel=\"noopener noreferrer\"", html);
        Assert.Contains("class=\"report-blockquote\"", html);
    }

    [Fact]
    public void RenderToHtml_ShouldNeutralizeRawScriptTagsAndJavascriptLinks()
    {
        var markdown = """
            正常內容 <script>alert('xss')</script>

            [危險連結](javascript:alert(1))
            """;

        var html = _renderer.RenderToHtml(markdown);

        Assert.DoesNotContain("<script>", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;script&gt;", html);
        Assert.DoesNotContain("javascript:alert", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RenderToHtml_WhenNullOrWhitespace_ShouldReturnEmptyString()
    {
        Assert.Equal(string.Empty, _renderer.RenderToHtml(null));
        Assert.Equal(string.Empty, _renderer.RenderToHtml("   "));
    }
}
