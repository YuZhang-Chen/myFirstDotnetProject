using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using myFirstDotnetProject.Controllers;
using myFirstDotnetProject.Data;
using myFirstDotnetProject.Models.Entities;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Orchestrator.Interfaces;
using myFirstDotnetProject.Services;
using myFirstDotnetProject.Services.Identity.Interfaces;
using myFirstDotnetProject.Services.Reporting;
using myFirstDotnetProject.Services.Reporting.Interfaces;
using myFirstDotnetProject.Services.Reporting.Models;
using myFirstDotnetProject.ViewModels;
using Xunit;

namespace myFirstDotnetProject.Tests;

public class ResearchControllerPhase7Tests
{
    private const string ClientA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string ClientB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    private static AppDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new AppDbContext(options);
    }

    private static ResearchController CreateController(
        AppDbContext dbContext,
        string? activeClientId,
        RecordingTaskQueue taskQueue)
    {
        var historyService = new ResearchHistoryService(dbContext, NullLogger<ResearchHistoryService>.Instance);
        var controller = new ResearchController(
            historyService,
            new FixedClientIdentityService(activeClientId),
            taskQueue,
            new MarkdownReportRenderer(),
            new DummyPdfExporter(),
            NullLogger<ResearchController>.Instance);

        var httpContext = new DefaultHttpContext();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new InMemoryTempDataProvider());
        return controller;
    }

    [Fact]
    public async Task Status_WhenAccessedByAnotherClient_ShouldReturnNotFound()
    {
        await using var db = CreateInMemoryContext();
        var session = new ResearchSession
        {
            ClientId = ClientA,
            Topic = "SAP BTP",
            Status = ResearchStatus.Running,
            CurrentStage = ResearchStage.CollectingData,
            ProgressPercentage = 35
        };
        db.ResearchSessions.Add(session);
        await db.SaveChangesAsync();

        var controller = CreateController(db, ClientB, new RecordingTaskQueue());
        var result = await controller.Status(session.Id, CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task Statuses_ShouldReturnBatchStatusesForOwnedSessionsOnly()
    {
        await using var db = CreateInMemoryContext();
        var sA = new ResearchSession
        {
            ClientId = ClientA,
            Topic = "SAP Joule",
            Status = ResearchStatus.Running,
            CurrentStage = ResearchStage.GeneratingReport,
            ProgressPercentage = 85
        };
        var sB = new ResearchSession
        {
            ClientId = ClientB,
            Topic = "Other Secret",
            Status = ResearchStatus.Completed,
            CurrentStage = ResearchStage.Completed,
            ProgressPercentage = 100
        };
        db.ResearchSessions.AddRange(sA, sB);
        await db.SaveChangesAsync();

        var controller = CreateController(db, ClientA, new RecordingTaskQueue());
        var result = await controller.Statuses($"{sA.Id},{sB.Id},invalid", CancellationToken.None);

        var json = Assert.IsType<JsonResult>(result);
        var list = Assert.IsAssignableFrom<IReadOnlyList<ResearchStatusViewModel>>(json.Value);
        var item = Assert.Single(list);
        Assert.Equal(sA.Id, item.Id);
        Assert.Equal(85, item.ProgressPercentage);
        Assert.Equal((int)ResearchStage.GeneratingReport, item.StageNumber);
    }

    [Fact]
    public async Task Retry_ShouldCreateNewSessionWithSameTopicAndEnqueueIt()
    {
        await using var db = CreateInMemoryContext();
        var failedSession = new ResearchSession
        {
            ClientId = ClientA,
            Topic = "SAP S/4HANA Migration",
            Status = ResearchStatus.Failed,
            CurrentStage = ResearchStage.CollectingData,
            ProgressPercentage = 35,
            ErrorMessage = "研究任務中斷"
        };
        db.ResearchSessions.Add(failedSession);
        await db.SaveChangesAsync();

        var queue = new RecordingTaskQueue();
        var controller = CreateController(db, ClientA, queue);

        var result = await controller.Retry(failedSession.Id, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(ResearchController.Detail), redirect.ActionName);
        var enqueuedId = Assert.Single(queue.EnqueuedIds);
        Assert.NotEqual(failedSession.Id, enqueuedId);

        var newSession = await db.ResearchSessions.FirstAsync(s => s.Id == enqueuedId);
        Assert.Equal("SAP S/4HANA Migration", newSession.Topic);
        Assert.Equal(ClientA, newSession.ClientId);
        Assert.Equal(ResearchStatus.Pending, newSession.Status);
    }

    [Fact]
    public async Task History_ShouldPassFiltersAndPreserveTotalCount()
    {
        await using var db = CreateInMemoryContext();
        db.ResearchSessions.AddRange(
            new ResearchSession { ClientId = ClientA, Topic = "SAP CAP", Status = ResearchStatus.Completed },
            new ResearchSession { ClientId = ClientA, Topic = "SAP RAP", Status = ResearchStatus.Failed }
        );
        await db.SaveChangesAsync();

        var controller = CreateController(db, ClientA, new RecordingTaskQueue());
        var result = await controller.History("CAP", ResearchStatus.Completed, CancellationToken.None);

        var viewResult = Assert.IsType<ViewResult>(result);
        var vm = Assert.IsType<ResearchHistoryPageViewModel>(viewResult.Model);
        Assert.Equal(2, vm.TotalCount);
        Assert.True(vm.HasActiveFilters);
        var item = Assert.Single(vm.Sessions);
        Assert.Equal("SAP CAP", item.Topic);
    }

    private sealed class FixedClientIdentityService(string? clientId) : IClientIdentityService
    {
        public string? GetCurrentClientId() => clientId;
        public string GetOrCreateClientId() => clientId ?? ClientA;
        public bool IsValidClientId(string? value) => !string.IsNullOrWhiteSpace(value);
    }

    private sealed class RecordingTaskQueue : IResearchTaskQueue
    {
        public List<int> EnqueuedIds { get; } = [];
        public ValueTask EnqueueAsync(int sessionId, CancellationToken cancellationToken = default)
        {
            EnqueuedIds.Add(sessionId);
            return ValueTask.CompletedTask;
        }
        public ValueTask<int> DequeueAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class DummyPdfExporter : IReportPdfExporter
    {
        public PdfExportResult Export(ResearchDetailViewModel detail) => new([], "dummy.pdf");
    }

    private sealed class InMemoryTempDataProvider : ITempDataProvider
    {
        private Dictionary<string, object?> _store = [];
        public IDictionary<string, object?> LoadTempData(HttpContext context) => _store;
        public void SaveTempData(HttpContext context, IDictionary<string, object?> values) => _store = new Dictionary<string, object?>(values);
    }
}
