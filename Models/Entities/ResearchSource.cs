using myFirstDotnetProject.Models.Enums;

namespace myFirstDotnetProject.Models.Entities;

public class ResearchSource
{
    public int Id { get; set; }

    public int ResearchSessionId { get; set; }

    public DataSourceType SourceType { get; set; } = DataSourceType.Other;

    public string Title { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;

    public DateTimeOffset? PublishedAt { get; set; }

    public SourceFetchStatus FetchStatus { get; set; } = SourceFetchStatus.Succeeded;

    public CredibilityLevel Credibility { get; set; } = CredibilityLevel.Unassessed;

    public bool IsDuplicate { get; set; }

    public string? Summary { get; set; }

    public ResearchSession ResearchSession { get; set; } = null!;
}
