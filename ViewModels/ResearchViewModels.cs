using System.ComponentModel.DataAnnotations;
using myFirstDotnetProject.Models.Enums;

namespace myFirstDotnetProject.ViewModels;

public class CreateResearchInputModel
{
    [Required(ErrorMessage = "請輸入 SAP 相關研究主題。")]
    [StringLength(300, MinimumLength = 2, ErrorMessage = "研究主題長度需介於 2 至 300 字元之間。")]
    [Display(Name = "研究主題")]
    public string Topic { get; set; } = string.Empty;
}

public class ResearchHistoryItemViewModel
{
    public int Id { get; init; }
    public string Topic { get; init; } = string.Empty;
    public ResearchStatus Status { get; init; }
    public ResearchStage CurrentStage { get; init; }
    public int ProgressPercentage { get; init; }
    public int SourceCount { get; init; }
    public bool HasReport { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; init; }
}

public class ResearchHistoryPageViewModel
{
    public IReadOnlyList<ResearchHistoryItemViewModel> Sessions { get; init; } = [];
    public string? SearchKeyword { get; init; }
    public ResearchStatus? StatusFilter { get; init; }
    public int TotalCount { get; init; }
    public string? ErrorMessage { get; init; }

    public bool HasActiveFilters =>
        !string.IsNullOrWhiteSpace(SearchKeyword) || StatusFilter.HasValue;
}

public class ResearchSourceViewModel
{
    public int Id { get; init; }
    public DataSourceType SourceType { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Url { get; init; } = string.Empty;
    public DateTimeOffset? PublishedAt { get; init; }
    public SourceFetchStatus FetchStatus { get; init; }
    public CredibilityLevel Credibility { get; init; }
    public bool IsDuplicate { get; init; }
    public string? Summary { get; init; }
}

public class ResearchDetailViewModel
{
    public int Id { get; init; }
    public string Topic { get; init; } = string.Empty;
    public ResearchStatus Status { get; init; }
    public ResearchStage CurrentStage { get; init; }
    public int ProgressPercentage { get; init; }
    public string? ReportMarkdown { get; init; }
    public string? ReportHtml { get; set; }
    public string? ErrorMessage { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; init; }
    public IReadOnlyList<ResearchSourceViewModel> Sources { get; init; } = [];
}

public class ResearchStatusViewModel
{
    public int Id { get; init; }
    public string Status { get; init; } = string.Empty;
    public string StatusDisplay { get; init; } = string.Empty;
    public string StatusBadgeClass { get; init; } = string.Empty;
    public string CurrentStage { get; init; } = string.Empty;
    public int StageNumber { get; init; }
    public string StageDisplay { get; init; } = string.Empty;
    public int ProgressPercentage { get; init; }
    public int SourceCount { get; init; }
    public int ActiveSourceCount { get; init; }
    public bool HasReport { get; init; }
    public string? ErrorMessage { get; init; }
    public string? CompletedAtDisplay { get; init; }
    public bool IsTerminal { get; init; }
}
