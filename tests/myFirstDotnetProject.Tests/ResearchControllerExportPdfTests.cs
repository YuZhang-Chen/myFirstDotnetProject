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

public class ResearchControllerExportPdfTests
{
    private const string TestClientId = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    private static ResearchController CreateController(
        ResearchDetailViewModel? detail,
        IReportPdfExporter pdfExporter,
        string? clientId = TestClientId)
    {
        var controller = new ResearchController(
            new StubHistoryService(detail),
            new StubClientIdentityService(clientId),
            new StubTaskQueue(),
            new MarkdownReportRenderer(),
            pdfExporter,
            NullLogger<ResearchController>.Instance);

        var httpContext = new DefaultHttpContext();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new InMemoryTempDataProvider());
        return controller;
    }

    [Fact]
    public async Task ExportPdf_WhenReportExists_ShouldReturnPdfFileResult()
    {
        var detail = new ResearchDetailViewModel
        {
            Id = 10,
            Topic = "SAP BTP",
            Status = ResearchStatus.Completed,
            ReportMarkdown = "# SAP BTP 研究報告\n\n## 執行摘要\n內容"
        };

        var fakePdf = "%PDF-1.7 fake content"u8.ToArray();
        var controller = CreateController(detail, new StubPdfExporter(new PdfExportResult(fakePdf, "SAP_Report_10_SAP_BTP_20261202.pdf")));

        var actionResult = await controller.ExportPdf(10, CancellationToken.None);

        var fileResult = Assert.IsType<FileContentResult>(actionResult);
        Assert.Equal("application/pdf", fileResult.ContentType);
        Assert.Equal("SAP_Report_10_SAP_BTP_20261202.pdf", fileResult.FileDownloadName);
        Assert.Equal(fakePdf, fileResult.FileContents);
    }

    [Fact]
    public async Task ExportPdf_WhenSessionNotFound_ShouldRedirectToHistoryWithErrorMessage()
    {
        var controller = CreateController(null, new StubPdfExporter(new PdfExportResult([], "a.pdf")));

        var actionResult = await controller.ExportPdf(999, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(actionResult);
        Assert.Equal(nameof(ResearchController.History), redirect.ActionName);
        Assert.Contains("找不到編號 #999", controller.TempData["ErrorMessage"]?.ToString());
    }

    [Fact]
    public async Task ExportPdf_WhenReportNotGenerated_ShouldRedirectToDetailWithErrorMessage()
    {
        var detail = new ResearchDetailViewModel
        {
            Id = 5,
            Topic = "SAP Joule",
            Status = ResearchStatus.Running,
            ReportMarkdown = null
        };

        var controller = CreateController(detail, new StubPdfExporter(new PdfExportResult([], "a.pdf")));

        var actionResult = await controller.ExportPdf(5, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(actionResult);
        Assert.Equal(nameof(ResearchController.Detail), redirect.ActionName);
        Assert.Contains("尚未產生完整報告", controller.TempData["ErrorMessage"]?.ToString());
    }

    [Fact]
    public async Task ExportPdf_WhenExporterThrows_ShouldRedirectToDetailAndPreserveOriginalReport()
    {
        var detail = new ResearchDetailViewModel
        {
            Id = 8,
            Topic = "SAP Datasphere",
            Status = ResearchStatus.Completed,
            ReportMarkdown = "# SAP Datasphere 研究報告"
        };

        var controller = CreateController(detail, new ThrowingPdfExporter());

        var actionResult = await controller.ExportPdf(8, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(actionResult);
        Assert.Equal(nameof(ResearchController.Detail), redirect.ActionName);
        Assert.Contains("原始研究報告已完整保留", controller.TempData["ErrorMessage"]?.ToString());
        Assert.Equal("# SAP Datasphere 研究報告", detail.ReportMarkdown);
    }

    [Fact]
    public async Task Detail_WhenReportMarkdownExists_ShouldPopulateSafeReportHtml()
    {
        var detail = new ResearchDetailViewModel
        {
            Id = 12,
            Topic = "SAP CAP",
            Status = ResearchStatus.Completed,
            ReportMarkdown = "# SAP CAP\n\n## 執行摘要\n詳見 [官方網站](https://cap.cloud.sap)"
        };

        var controller = CreateController(detail, new StubPdfExporter(new PdfExportResult([], "a.pdf")));

        var actionResult = await controller.Detail(12, CancellationToken.None);

        var viewResult = Assert.IsType<ViewResult>(actionResult);
        var model = Assert.IsType<ResearchDetailViewModel>(viewResult.Model);
        Assert.NotNull(model.ReportHtml);
        Assert.Contains("target=\"_blank\"", model.ReportHtml);
        Assert.Contains("<h2", model.ReportHtml);
    }

    private sealed class StubHistoryService(ResearchDetailViewModel? detail) : IResearchHistoryService
    {
        public Task<bool> CanConnectAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<ResearchSession> CreateSessionAsync(string topic, string clientId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<ResearchHistoryItemViewModel>> GetHistoryAsync(string clientId, int? take = null, string? searchKeyword = null, ResearchStatus? statusFilter = null, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ResearchHistoryItemViewModel>>([]);
        public Task<int> GetHistoryCountAsync(string clientId, CancellationToken cancellationToken = default) => Task.FromResult(0);
        public Task<ResearchDetailViewModel?> GetSessionDetailAsync(int id, string clientId, CancellationToken cancellationToken = default) => Task.FromResult(detail);
        public Task<IReadOnlyList<ResearchStatusViewModel>> GetSessionStatusesAsync(IReadOnlyCollection<int> ids, string clientId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ResearchStatusViewModel>>([]);
        public Task<bool> DeleteSessionAsync(int id, string clientId, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<int> ClearAllHistoryAsync(string clientId, CancellationToken cancellationToken = default) => Task.FromResult(0);
        public Task<int> RecoverInterruptedSessionsAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
    }

    private sealed class StubClientIdentityService(string? clientId) : IClientIdentityService
    {
        public string? GetCurrentClientId() => clientId;
        public string GetOrCreateClientId() => clientId ?? TestClientId;
        public bool IsValidClientId(string? value) => !string.IsNullOrWhiteSpace(value);
    }

    private sealed class StubTaskQueue : IResearchTaskQueue
    {
        public ValueTask EnqueueAsync(int sessionId, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
        public ValueTask<int> DequeueAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class StubPdfExporter(PdfExportResult result) : IReportPdfExporter
    {
        public PdfExportResult Export(ResearchDetailViewModel detail) => result;
    }

    private sealed class ThrowingPdfExporter : IReportPdfExporter
    {
        public PdfExportResult Export(ResearchDetailViewModel detail) => throw new InvalidOperationException("Simulated PDF rendering failure");
    }

    private sealed class InMemoryTempDataProvider : ITempDataProvider
    {
        private Dictionary<string, object?> _store = [];
        public IDictionary<string, object?> LoadTempData(HttpContext context) => _store;
        public void SaveTempData(HttpContext context, IDictionary<string, object?> values) => _store = new Dictionary<string, object?>(values);
    }
}
