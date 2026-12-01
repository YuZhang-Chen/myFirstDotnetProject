namespace myFirstDotnetProject.ViewModels;

public class HomeIndexViewModel
{
    public bool IsDatabaseConnected { get; init; }
    public string DatabaseStatusMessage { get; init; } = string.Empty;
}
