using myFirstDotnetProject.Agents.Models;

namespace myFirstDotnetProject.Services.Reporting.Interfaces;

public interface IReportMarkdownPostProcessor
{
    ReportResult Process(
        string rawMarkdown,
        string normalizedTopic,
        IReadOnlyList<AnalyzedSourceItem> activeSources,
        bool appendDeterministicReferences = true);
}
