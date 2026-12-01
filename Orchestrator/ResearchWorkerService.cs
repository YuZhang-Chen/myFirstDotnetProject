using myFirstDotnetProject.Orchestrator.Interfaces;

namespace myFirstDotnetProject.Orchestrator;

public class ResearchWorkerService : BackgroundService
{
    private readonly IResearchTaskQueue _taskQueue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ResearchWorkerService> _logger;

    public ResearchWorkerService(
        IResearchTaskQueue taskQueue,
        IServiceScopeFactory scopeFactory,
        ILogger<ResearchWorkerService> logger)
    {
        _taskQueue = taskQueue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("ResearchWorkerService 已啟動，等待研究任務進入佇列。");

        while (!stoppingToken.IsCancellationRequested)
        {
            int sessionId;
            try
            {
                sessionId = await _taskQueue.DequeueAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var orchestrator = scope.ServiceProvider.GetRequiredService<IResearchOrchestrator>();
                await orchestrator.ExecuteAsync(sessionId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "背景處理研究任務 #{SessionId} 時發生未捕獲例外。", sessionId);
            }
        }

        _logger.LogInformation("ResearchWorkerService 已停止。");
    }
}
