using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using myFirstDotnetProject.Data;
using myFirstDotnetProject.Models.Entities;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Orchestrator;
using myFirstDotnetProject.Orchestrator.Interfaces;
using myFirstDotnetProject.Services;
using myFirstDotnetProject.Services.Interfaces;
using Xunit;

namespace myFirstDotnetProject.Tests;

public class ResearchWorkerServiceTests
{
    private const string ClientId = "1111111111111111111111111111111111111111111111111111111111111111";

    [Fact]
    public async Task StartAsync_ShouldRecoverInterruptedSessionsAndProcessQueuedTasks()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(dbName));
        services.AddScoped<IResearchHistoryService>(sp =>
            new ResearchHistoryService(
                sp.GetRequiredService<AppDbContext>(),
                NullLogger<ResearchHistoryService>.Instance));

        var executedSessionIds = new List<int>();
        var secondTaskCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        services.AddScoped<IResearchOrchestrator>(_ =>
            new RecordingOrchestrator(sessionId =>
            {
                lock (executedSessionIds)
                {
                    executedSessionIds.Add(sessionId);
                    if (sessionId == 202)
                    {
                        secondTaskCompleted.TrySetResult();
                    }
                }

                if (sessionId == 101)
                {
                    throw new InvalidOperationException("模擬單筆任務未捕獲例外");
                }
            }));

        await using var provider = services.BuildServiceProvider();

        // 預先建立一筆重啟前中斷的 Running 紀錄
        using (var seedScope = provider.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ResearchSessions.Add(new ResearchSession
            {
                ClientId = ClientId,
                Topic = "系統重啟中斷測試",
                Status = ResearchStatus.Running,
                CurrentStage = ResearchStage.CollectingData,
                ProgressPercentage = 35
            });
            await db.SaveChangesAsync();
        }

        var queue = new ResearchTaskQueue();
        var worker = new ResearchWorkerService(
            queue,
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ResearchWorkerService>.Instance);

        await worker.StartAsync(CancellationToken.None);

        try
        {
            // 連續推入兩筆：第一筆拋出例外，驗證第二筆仍可被正常處理
            await queue.EnqueueAsync(101);
            await queue.EnqueueAsync(202);

            await secondTaskCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        // 驗證啟動復原已將中斷任務標記為 Failed
        using (var verifyScope = provider.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var interrupted = await db.ResearchSessions.SingleAsync();
            Assert.Equal(ResearchStatus.Failed, interrupted.Status);
            Assert.NotNull(interrupted.CompletedAt);
            Assert.Contains("系統重新啟動", interrupted.ErrorMessage);
        }

        // 驗證佇列中兩筆任務皆被執行且 Worker 未因首筆例外而崩潰
        Assert.Equal([101, 202], executedSessionIds);
    }

    private sealed class RecordingOrchestrator : IResearchOrchestrator
    {
        private readonly Action<int> _onExecute;

        public RecordingOrchestrator(Action<int> onExecute) => _onExecute = onExecute;

        public Task ExecuteAsync(int sessionId, CancellationToken cancellationToken = default)
        {
            _onExecute(sessionId);
            return Task.CompletedTask;
        }
    }
}
