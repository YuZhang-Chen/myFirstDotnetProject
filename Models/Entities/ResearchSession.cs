using myFirstDotnetProject.Models.Enums;

namespace myFirstDotnetProject.Models.Entities;

public class ResearchSession
{
    public int Id { get; set; }

    public string ClientId { get; set; } = string.Empty;

    public string Topic { get; set; } = string.Empty;

    public ResearchStatus Status { get; set; } = ResearchStatus.Pending;

    public ResearchStage CurrentStage { get; set; } = ResearchStage.NotStarted;

    public int ProgressPercentage { get; set; }

    public string? ReportMarkdown { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? CompletedAt { get; set; }

    public ICollection<ResearchSource> Sources { get; set; } = [];
}
