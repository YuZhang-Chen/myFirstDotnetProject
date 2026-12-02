namespace myFirstDotnetProject.Services.Reporting.Interfaces;

public interface IMarkdownReportRenderer
{
    string RenderToHtml(string? markdown);
}
