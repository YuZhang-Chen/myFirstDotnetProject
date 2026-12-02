using myFirstDotnetProject.Orchestrator.Interfaces;
using myFirstDotnetProject.Services.Interfaces;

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
        _logger.LogInformation("ResearchWorkerService 已啟動，正在檢查中斷的研究任務並等待佇列。");

        try
        {
            using var recoveryScope = _scopeFactory.CreateScope();
            var historyService = recoveryScope.ServiceProvider.GetRequiredService<IResearchHistoryService>();
            var recoveredCount = await historyService.RecoverInterruptedSessionsAsync(stoppingToken);
            if (recoveredCount > 0)
            {
                _logger.LogInformation("已完成啟動復原，共標記 {Count} 筆先前中斷的研究任務。", recoveredCount);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "啟動時復原中斷研究任務失敗（資料庫可能尚未就緒），將於佇列啟動後繼續運作。");
        }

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
