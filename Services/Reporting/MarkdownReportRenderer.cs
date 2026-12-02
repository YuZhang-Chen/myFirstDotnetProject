using HtmlAgilityPack;
using Markdig;
using myFirstDotnetProject.Services.Reporting.Interfaces;

namespace myFirstDotnetProject.Services.Reporting;

public class MarkdownReportRenderer : IMarkdownReportRenderer
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .DisableHtml()
        .Build();

    public string RenderToHtml(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        var rawHtml = Markdown.ToHtml(markdown, Pipeline);
        return EnhanceAndSanitizeHtml(rawHtml);
    }

    private static string EnhanceAndSanitizeHtml(string html)
    {
        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var links = doc.DocumentNode.SelectNodes("//a[@href]");
        if (links is not null)
        {
            foreach (var link in links)
            {
                var href = link.GetAttributeValue("href", string.Empty).Trim();
                if (IsExternalHttpUrl(href))
                {
                    link.SetAttributeValue("target", "_blank");
                    link.SetAttributeValue("rel", "noopener noreferrer");
                }
                else if (!href.StartsWith('#'))
                {
                    // 防護非 http/https/anchor 的不安全連結（例如 javascript: 或 data:）
                    link.Attributes.Remove("href");
                }
            }
        }

        var tables = doc.DocumentNode.SelectNodes("//table");
        if (tables is not null)
        {
            foreach (var table in tables.ToList())
            {
                if (table.ParentNode is null)
                {
                    continue;
                }

                var existingClass = table.GetAttributeValue("class", string.Empty);
                var tableClass = string.IsNullOrWhiteSpace(existingClass)
                    ? "report-table w-full border-collapse text-sm text-left"
                    : $"{existingClass} report-table w-full border-collapse text-sm text-left";
                table.SetAttributeValue("class", tableClass);

                var wrapper = doc.CreateElement("div");
                wrapper.SetAttributeValue("class", "overflow-x-auto my-4 rounded-lg border border-slate-200");
                table.ParentNode.InsertBefore(wrapper, table);
                table.Remove();
                wrapper.AppendChild(table);
            }
        }

        var blockquotes = doc.DocumentNode.SelectNodes("//blockquote");
        if (blockquotes is not null)
        {
            foreach (var quote in blockquotes)
            {
                var existingClass = quote.GetAttributeValue("class", string.Empty);
                var quoteClass = string.IsNullOrWhiteSpace(existingClass)
                    ? "report-blockquote"
                    : $"{existingClass} report-blockquote";
                quote.SetAttributeValue("class", quoteClass);
            }
        }

        return doc.DocumentNode.InnerHtml;
    }

    private static bool IsExternalHttpUrl(string href) =>
        Uri.TryCreate(href, UriKind.Absolute, out var uri) &&
        (uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
         uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase));
}
