using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using myFirstDotnetProject.Controllers;
using myFirstDotnetProject.Models.Entities;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Orchestrator.Interfaces;
using myFirstDotnetProject.Services.Identity.Interfaces;
using myFirstDotnetProject.Services.Interfaces;
using myFirstDotnetProject.Services.Reporting;
using myFirstDotnetProject.Services.Reporting.Interfaces;
using myFirstDotnetProject.Services.Reporting.Models;
using myFirstDotnetProject.ViewModels;
using Xunit;

namespace myFirstDotnetProject.Tests;

public class DatabaseFailureHandlingTests
{
    private const string ClientId = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";

    [Fact]
    public async Task HomeIndex_WhenDatabaseUnavailable_ShouldDisplayDisconnectedStatusWithoutThrowing()
    {
        var controller = new HomeController(
            new ThrowingHistoryService(),
            new FixedClientIdentityService(ClientId),
            new StubLlmClientService(),
            NullLogger<HomeController>.Instance);

        var result = await controller.Index(CancellationToken.None);

        var viewResult = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<HomeIndexViewModel>(viewResult.Model);
        Assert.False(model.IsDatabaseConnected);
        Assert.Contains("資料庫連線失敗", model.DatabaseStatusMessage);
        Assert.Empty(model.RecentSessions);
    }

    [Fact]
    public async Task ResearchCreate_WhenDatabaseFails_ShouldNotEnqueueAndShouldNotClaimSaved()
    {
        var queue = new RecordingTaskQueue();
        var controller = CreateResearchController(new ThrowingHistoryService(), queue);

        var result = await controller.Create(
            new CreateResearchInputModel { Topic = "SAP S/4HANA Cloud" },
            CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("Home", redirect.ControllerName);
        Assert.Empty(queue.EnqueuedIds);
        Assert.False(controller.TempData.ContainsKey("SuccessMessage"));
        Assert.Contains("紀錄尚未保存", controller.TempData["ErrorMessage"]?.ToString());
    }

    [Fact]
    public async Task ResearchHistory_WhenDatabaseFails_ShouldRenderErrorMessage()
    {
        var controller = CreateResearchController(new ThrowingHistoryService(), new RecordingTaskQueue());

        var result = await controller.History(cancellationToken: CancellationToken.None);

        var viewResult = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<ResearchHistoryPageViewModel>(viewResult.Model);
        Assert.Empty(model.Sessions);
        Assert.Contains("無法讀取資料庫", model.ErrorMessage);
    }

    [Fact]
    public async Task ResearchDetail_And_ExportPdf_WhenDatabaseFails_ShouldRedirectWithFriendlyError()
    {
        var controller = CreateResearchController(new ThrowingHistoryService(), new RecordingTaskQueue());

        var detailResult = await controller.Detail(42, CancellationToken.None);
        var detailRedirect = Assert.IsType<RedirectToActionResult>(detailResult);
        Assert.Equal(nameof(ResearchController.History), detailRedirect.ActionName);
        Assert.Contains("資料庫連線錯誤", controller.TempData["ErrorMessage"]?.ToString());

        controller.TempData.Clear();

        var pdfResult = await controller.ExportPdf(42, CancellationToken.None);
        var pdfRedirect = Assert.IsType<RedirectToActionResult>(pdfResult);
        Assert.Equal(nameof(ResearchController.History), pdfRedirect.ActionName);
        Assert.Contains("讀取資料庫失敗", controller.TempData["ErrorMessage"]?.ToString());
    }

    [Fact]
    public async Task ResearchStatus_And_Statuses_WhenDatabaseFails_ShouldReturn500JsonError()
    {
        var controller = CreateResearchController(new ThrowingHistoryService(), new RecordingTaskQueue());

        var statusResult = await controller.Status(10, CancellationToken.None);
        var statusObj = Assert.IsType<ObjectResult>(statusResult);
        Assert.Equal(StatusCodes.Status500InternalServerError, statusObj.StatusCode);

        var statusesResult = await controller.Statuses("10,11", CancellationToken.None);
        var statusesObj = Assert.IsType<ObjectResult>(statusesResult);
        Assert.Equal(StatusCodes.Status500InternalServerError, statusesObj.StatusCode);
    }

    private static ResearchController CreateResearchController(
        IResearchHistoryService historyService,
        RecordingTaskQueue queue)
    {
        var controller = new ResearchController(
            historyService,
            new FixedClientIdentityService(ClientId),
            queue,
            new MarkdownReportRenderer(),
            new DummyPdfExporter(),
            NullLogger<ResearchController>.Instance);

        var httpContext = new DefaultHttpContext();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new InMemoryTempDataProvider());
        return controller;
    }

    private sealed class ThrowingHistoryService : IResearchHistoryService
    {
        private static Exception DbDown() => new InvalidOperationException("Simulated PostgreSQL connection failure.");

        public Task<bool> CanConnectAsync(CancellationToken cancellationToken = default) => throw DbDown();
        public Task<ResearchSession> CreateSessionAsync(string topic, string clientId, CancellationToken cancellationToken = default) => throw DbDown();
        public Task<IReadOnlyList<ResearchHistoryItemViewModel>> GetHistoryAsync(string clientId, int? take = null, string? searchKeyword = null, ResearchStatus? statusFilter = null, CancellationToken cancellationToken = default) => throw DbDown();
        public Task<int> GetHistoryCountAsync(string clientId, CancellationToken cancellationToken = default) => throw DbDown();
        public Task<ResearchDetailViewModel?> GetSessionDetailAsync(int id, string clientId, CancellationToken cancellationToken = default) => throw DbDown();
        public Task<IReadOnlyList<ResearchStatusViewModel>> GetSessionStatusesAsync(IReadOnlyCollection<int> ids, string clientId, CancellationToken cancellationToken = default) => throw DbDown();
        public Task<bool> DeleteSessionAsync(int id, string clientId, CancellationToken cancellationToken = default) => throw DbDown();
        public Task<int> ClearAllHistoryAsync(string clientId, CancellationToken cancellationToken = default) => throw DbDown();
        public Task<int> RecoverInterruptedSessionsAsync(CancellationToken cancellationToken = default) => throw DbDown();
    }

    private sealed class FixedClientIdentityService : IClientIdentityService
    {
        private readonly string? _clientId;
        public FixedClientIdentityService(string? clientId) => _clientId = clientId;
        public string? GetCurrentClientId() => _clientId;
        public string GetOrCreateClientId() => _clientId ?? ClientId;
        public bool IsValidClientId(string? clientId) => !string.IsNullOrWhiteSpace(clientId);
    }

    private sealed class StubLlmClientService : ILlmClientService
    {
        public bool IsConfigured => true;
        public string ProviderName => "Test";
        public string ModelName => "test-model";
        public Task<string> CompleteAsync(string systemPrompt, string userPrompt, LlmRequestOptions? requestOptions = null, CancellationToken cancellationToken = default) => Task.FromResult("ok");
        public Task<T> CompleteJsonAsync<T>(string systemPrompt, string userPrompt, LlmRequestOptions? requestOptions = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }

    private sealed class RecordingTaskQueue : IResearchTaskQueue
    {
        public List<int> EnqueuedIds { get; } = [];
        public ValueTask EnqueueAsync(int sessionId, CancellationToken cancellationToken = default)
        {
            EnqueuedIds.Add(sessionId);
            return ValueTask.CompletedTask;
        }

        public ValueTask<int> DequeueAsync(CancellationToken cancellationToken) =>
            throw new NotImplementedException();
    }

    private sealed class DummyPdfExporter : IReportPdfExporter
    {
        public PdfExportResult Export(ResearchDetailViewModel detail) =>
            new([0x25, 0x50, 0x44, 0x46], "report.pdf");
    }

    private sealed class InMemoryTempDataProvider : ITempDataProvider
    {
        private Dictionary<string, object?> _store = [];
        public IDictionary<string, object?> LoadTempData(HttpContext context) => _store;
        public void SaveTempData(HttpContext context, IDictionary<string, object?> values) => _store = new Dictionary<string, object?>(values);
    }
}
