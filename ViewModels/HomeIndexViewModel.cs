namespace myFirstDotnetProject.ViewModels;

public class HomeIndexViewModel
{
    public bool IsDatabaseConnected { get; init; }
    public string DatabaseStatusMessage { get; init; } = string.Empty;
    public bool IsLlmConfigured { get; init; }
    public string LlmStatusMessage { get; init; } = string.Empty;
    public CreateResearchInputModel Input { get; init; } = new();
    public IReadOnlyList<ResearchHistoryItemViewModel> RecentSessions { get; init; } = [];
}
