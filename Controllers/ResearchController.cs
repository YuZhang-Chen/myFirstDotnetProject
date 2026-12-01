using Microsoft.AspNetCore.Mvc;
using myFirstDotnetProject.Services.Interfaces;
using myFirstDotnetProject.ViewModels;

namespace myFirstDotnetProject.Controllers;

public class ResearchController : Controller
{
    private readonly IResearchHistoryService _historyService;
    private readonly ILogger<ResearchController> _logger;

    public ResearchController(
        IResearchHistoryService historyService,
        ILogger<ResearchController> logger)
    {
        _historyService = historyService;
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

            return View(detail);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "讀取研究紀錄 #{SessionId} 詳情失敗。", id);
            TempData["ErrorMessage"] = "讀取研究詳情時發生資料庫連線錯誤，請稍後再試。";
            return RedirectToAction(nameof(History));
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
            TempData["SuccessMessage"] = $"已建立研究紀錄 #{session.Id}（目前狀態：等待中，Multi-Agent 執行將於 Phase 3 接上）。";
            return RedirectToAction(nameof(Detail), new { id = session.Id });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "建立研究紀錄時發生資料庫錯誤。主題：{Topic}", input.Topic);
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
