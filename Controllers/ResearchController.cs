using Microsoft.AspNetCore.Mvc;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Orchestrator.Interfaces;
using myFirstDotnetProject.Services.Interfaces;
using myFirstDotnetProject.Services.Reporting.Interfaces;
using myFirstDotnetProject.ViewModels;

namespace myFirstDotnetProject.Controllers;

public class ResearchController : Controller
{
    private readonly IResearchHistoryService _historyService;
    private readonly IResearchTaskQueue _taskQueue;
    private readonly IMarkdownReportRenderer _markdownRenderer;
    private readonly IReportPdfExporter _pdfExporter;
    private readonly ILogger<ResearchController> _logger;

    public ResearchController(
        IResearchHistoryService historyService,
        IResearchTaskQueue taskQueue,
        IMarkdownReportRenderer markdownRenderer,
        IReportPdfExporter pdfExporter,
        ILogger<ResearchController> logger)
    {
        _historyService = historyService;
        _taskQueue = taskQueue;
        _markdownRenderer = markdownRenderer;
        _pdfExporter = pdfExporter;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> History(CancellationToken cancellationToken)
    {
        try
        {
            var sessions = await _historyService.GetHistoryAsync(cancellationToken: cancellationToken);
            return View(new ResearchHistoryPageViewModel
            {
                Sessions = sessions
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "讀取歷史研究紀錄失敗。");
            return View(new ResearchHistoryPageViewModel
            {
                ErrorMessage = "無法讀取資料庫中的歷史研究紀錄，請確認 PostgreSQL 服務是否正常運作。"
            });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Detail(int id, CancellationToken cancellationToken)
    {
        try
        {
            var detail = await _historyService.GetSessionDetailAsync(id, cancellationToken);
            if (detail is null)
            {
                TempData["ErrorMessage"] = $"找不到編號 #{id} 的研究紀錄，可能已被刪除。";
                return RedirectToAction(nameof(History));
            }

            if (!string.IsNullOrWhiteSpace(detail.ReportMarkdown))
            {
                detail.ReportHtml = _markdownRenderer.RenderToHtml(detail.ReportMarkdown);
            }

            return View(detail);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "讀取研究紀錄 #{SessionId} 詳情失敗。", id);
            TempData["ErrorMessage"] = "讀取研究詳情時發生資料庫連線錯誤，請稍後再試。";
            return RedirectToAction(nameof(History));
        }
    }

    [HttpGet]
    public async Task<IActionResult> ExportPdf(int id, CancellationToken cancellationToken)
    {
        ResearchDetailViewModel? detail;
        try
        {
            detail = await _historyService.GetSessionDetailAsync(id, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "匯出 PDF 前讀取研究紀錄 #{SessionId} 失敗。", id);
            TempData["ErrorMessage"] = "匯出 PDF 前讀取資料庫失敗，請稍後再試。";
            return RedirectToAction(nameof(History));
        }

        if (detail is null)
        {
            TempData["ErrorMessage"] = $"找不到編號 #{id} 的研究紀錄，無法匯出 PDF。";
            return RedirectToAction(nameof(History));
        }

        if (string.IsNullOrWhiteSpace(detail.ReportMarkdown))
        {
            TempData["ErrorMessage"] = $"研究紀錄 #{id} 尚未產生完整報告，無法匯出 PDF。";
            return RedirectToAction(nameof(Detail), new { id });
        }

        try
        {
            var pdfResult = _pdfExporter.Export(detail);
            return File(pdfResult.Content, pdfResult.ContentType, pdfResult.FileName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "匯出研究紀錄 #{SessionId} 的 PDF 報告時發生錯誤。", id);
            TempData["ErrorMessage"] = "PDF 報告匯出失敗，原始研究報告已完整保留，請稍後再試。";
            return RedirectToAction(nameof(Detail), new { id });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Status(int id, CancellationToken cancellationToken)
    {
        try
        {
            var detail = await _historyService.GetSessionDetailAsync(id, cancellationToken);
            if (detail is null)
            {
                return NotFound(new { message = $"找不到編號 #{id} 的研究紀錄。" });
            }

            var isTerminal = detail.Status is ResearchStatus.Completed
                or ResearchStatus.PartiallyCompleted
                or ResearchStatus.Failed;

            return Json(new ResearchStatusViewModel
            {
                Id = detail.Id,
                Status = detail.Status.ToString(),
                StatusDisplay = detail.Status.ToDisplayName(),
                StatusBadgeClass = detail.Status.ToBadgeClass(),
                CurrentStage = detail.CurrentStage.ToString(),
                StageDisplay = detail.CurrentStage.ToDisplayName(),
                ProgressPercentage = detail.ProgressPercentage,
                SourceCount = detail.Sources.Count,
                HasReport = !string.IsNullOrWhiteSpace(detail.ReportMarkdown),
                ErrorMessage = detail.ErrorMessage,
                IsTerminal = isTerminal
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "查詢研究紀錄 #{SessionId} 進度狀態失敗。", id);
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "查詢研究進度時發生錯誤。" });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateResearchInputModel input, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            var firstError = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault() ?? "請輸入有效的 SAP 研究主題。";

            TempData["ErrorMessage"] = firstError;
            return RedirectToAction("Index", "Home");
        }

        try
        {
            var session = await _historyService.CreateSessionAsync(input.Topic, cancellationToken);
            await _taskQueue.EnqueueAsync(session.Id, cancellationToken);

            TempData["SuccessMessage"] = $"已建立並啟動研究任務 #{session.Id}，Multi-Agent 正在背景執行中。";
            return RedirectToAction(nameof(Detail), new { id = session.Id });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "建立或啟動研究紀錄時發生錯誤。主題：{Topic}", input.Topic);
            TempData["ErrorMessage"] = "建立研究紀錄失敗（資料庫連線異常），紀錄尚未保存，請確認 PostgreSQL 服務後再試。";
            return RedirectToAction("Index", "Home");
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        try
        {
            var deleted = await _historyService.DeleteSessionAsync(id, cancellationToken);
            if (deleted)
            {
                TempData["SuccessMessage"] = $"已成功刪除研究紀錄 #{id}。";
            }
            else
            {
                TempData["ErrorMessage"] = $"找不到編號 #{id} 的研究紀錄，無需刪除。";
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "刪除研究紀錄 #{SessionId} 失敗。", id);
            TempData["ErrorMessage"] = $"刪除研究紀錄 #{id} 時發生資料庫錯誤，請稍後再試。";
        }

        return RedirectToAction(nameof(History));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ClearAll(CancellationToken cancellationToken)
    {
        try
        {
            var deletedCount = await _historyService.ClearAllHistoryAsync(cancellationToken);
            TempData["SuccessMessage"] = deletedCount > 0
                ? $"已清除全部 {deletedCount} 筆歷史研究紀錄。"
                : "目前沒有可清除的歷史研究紀錄。";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "清除全部歷史研究紀錄失敗。");
            TempData["ErrorMessage"] = "清除歷史研究紀錄時發生資料庫錯誤，請稍後再試。";
        }

        return RedirectToAction(nameof(History));
    }
}
