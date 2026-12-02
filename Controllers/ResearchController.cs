using Microsoft.AspNetCore.Mvc;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Orchestrator.Interfaces;
using myFirstDotnetProject.Services.Identity.Interfaces;
using myFirstDotnetProject.Services.Interfaces;
using myFirstDotnetProject.Services.Reporting.Interfaces;
using myFirstDotnetProject.ViewModels;

namespace myFirstDotnetProject.Controllers;

public class ResearchController : Controller
{
    private readonly IResearchHistoryService _historyService;
    private readonly IClientIdentityService _clientIdentityService;
    private readonly IResearchTaskQueue _taskQueue;
    private readonly IMarkdownReportRenderer _markdownRenderer;
    private readonly IReportPdfExporter _pdfExporter;
    private readonly ILogger<ResearchController> _logger;

    public ResearchController(
        IResearchHistoryService historyService,
        IClientIdentityService clientIdentityService,
        IResearchTaskQueue taskQueue,
        IMarkdownReportRenderer markdownRenderer,
        IReportPdfExporter pdfExporter,
        ILogger<ResearchController> logger)
    {
        _historyService = historyService;
        _clientIdentityService = clientIdentityService;
        _taskQueue = taskQueue;
        _markdownRenderer = markdownRenderer;
        _pdfExporter = pdfExporter;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> History(
        string? q = null,
        ResearchStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedKeyword = string.IsNullOrWhiteSpace(q) ? null : q.Trim();

        try
        {
            var clientId = _clientIdentityService.GetCurrentClientId();
            if (string.IsNullOrWhiteSpace(clientId))
            {
                return View(new ResearchHistoryPageViewModel
                {
                    SearchKeyword = normalizedKeyword,
                    StatusFilter = status,
                    TotalCount = 0
                });
            }

            var totalCount = await _historyService.GetHistoryCountAsync(clientId, cancellationToken);
            var sessions = totalCount > 0
                ? await _historyService.GetHistoryAsync(
                    clientId,
                    searchKeyword: normalizedKeyword,
                    statusFilter: status,
                    cancellationToken: cancellationToken)
                : [];

            return View(new ResearchHistoryPageViewModel
            {
                Sessions = sessions,
                SearchKeyword = normalizedKeyword,
                StatusFilter = status,
                TotalCount = totalCount
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "讀取歷史研究紀錄失敗。");
            return View(new ResearchHistoryPageViewModel
            {
                SearchKeyword = normalizedKeyword,
                StatusFilter = status,
                ErrorMessage = "無法讀取資料庫中的歷史研究紀錄，請確認 PostgreSQL 服務是否正常運作。"
            });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Detail(int id, CancellationToken cancellationToken)
    {
        var clientId = _clientIdentityService.GetCurrentClientId();
        if (string.IsNullOrWhiteSpace(clientId))
        {
            TempData["ErrorMessage"] = $"找不到編號 #{id} 的研究紀錄，可能已被刪除或屬於其他瀏覽器。";
            return RedirectToAction(nameof(History));
        }

        try
        {
            var detail = await _historyService.GetSessionDetailAsync(id, clientId, cancellationToken);
            if (detail is null)
            {
                TempData["ErrorMessage"] = $"找不到編號 #{id} 的研究紀錄，可能已被刪除或屬於其他瀏覽器。";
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
        var clientId = _clientIdentityService.GetCurrentClientId();
        if (string.IsNullOrWhiteSpace(clientId))
        {
            TempData["ErrorMessage"] = $"找不到編號 #{id} 的研究紀錄，無法匯出 PDF。";
            return RedirectToAction(nameof(History));
        }

        ResearchDetailViewModel? detail;
        try
        {
            detail = await _historyService.GetSessionDetailAsync(id, clientId, cancellationToken);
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
        var clientId = _clientIdentityService.GetCurrentClientId();
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return NotFound(new { message = $"找不到編號 #{id} 的研究紀錄。" });
        }

        try
        {
            var statuses = await _historyService.GetSessionStatusesAsync([id], clientId, cancellationToken);
            var status = statuses.FirstOrDefault();
            if (status is null)
            {
                return NotFound(new { message = $"找不到編號 #{id} 的研究紀錄。" });
            }

            return Json(status);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "查詢研究紀錄 #{SessionId} 進度狀態失敗。", id);
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "查詢研究進度時發生錯誤。" });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Statuses(string? ids, CancellationToken cancellationToken)
    {
        var clientId = _clientIdentityService.GetCurrentClientId();
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(ids))
        {
            return Json(Array.Empty<ResearchStatusViewModel>());
        }

        var parsedIds = ids
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(token => int.TryParse(token, out var value) ? value : 0)
            .Where(value => value > 0)
            .Distinct()
            .Take(50)
            .ToArray();

        if (parsedIds.Length == 0)
        {
            return Json(Array.Empty<ResearchStatusViewModel>());
        }

        try
        {
            var statuses = await _historyService.GetSessionStatusesAsync(parsedIds, clientId, cancellationToken);
            return Json(statuses);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "批次查詢研究進度狀態失敗。IDs：{Ids}", ids);
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "批次查詢研究進度時發生錯誤。" });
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
            var clientId = _clientIdentityService.GetOrCreateClientId();
            var session = await _historyService.CreateSessionAsync(input.Topic, clientId, cancellationToken);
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
    public async Task<IActionResult> Retry(int id, CancellationToken cancellationToken)
    {
        var clientId = _clientIdentityService.GetCurrentClientId();
        if (string.IsNullOrWhiteSpace(clientId))
        {
            TempData["ErrorMessage"] = $"找不到編號 #{id} 的研究紀錄，無法重新執行。";
            return RedirectToAction(nameof(History));
        }

        try
        {
            var existing = await _historyService.GetSessionDetailAsync(id, clientId, cancellationToken);
            if (existing is null)
            {
                TempData["ErrorMessage"] = $"找不到編號 #{id} 的研究紀錄，無法重新執行。";
                return RedirectToAction(nameof(History));
            }

            var newSession = await _historyService.CreateSessionAsync(existing.Topic, clientId, cancellationToken);
            await _taskQueue.EnqueueAsync(newSession.Id, cancellationToken);

            TempData["SuccessMessage"] = $"已重新建立並啟動研究任務 #{newSession.Id}（原主題：「{existing.Topic}」）。";
            return RedirectToAction(nameof(Detail), new { id = newSession.Id });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "重新啟動研究紀錄 #{SessionId} 時發生錯誤。", id);
            TempData["ErrorMessage"] = "重新啟動研究任務失敗（資料庫連線異常），請稍後再試。";
            return RedirectToAction(nameof(Detail), new { id });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var clientId = _clientIdentityService.GetCurrentClientId();
        if (string.IsNullOrWhiteSpace(clientId))
        {
            TempData["ErrorMessage"] = $"找不到編號 #{id} 的研究紀錄，無需刪除。";
            return RedirectToAction(nameof(History));
        }

        try
        {
            var deleted = await _historyService.DeleteSessionAsync(id, clientId, cancellationToken);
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
        var clientId = _clientIdentityService.GetCurrentClientId();
        if (string.IsNullOrWhiteSpace(clientId))
        {
            TempData["SuccessMessage"] = "目前沒有可清除的歷史研究紀錄。";
            return RedirectToAction(nameof(History));
        }

        try
        {
            var deletedCount = await _historyService.ClearAllHistoryAsync(clientId, cancellationToken);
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
