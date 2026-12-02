using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using myFirstDotnetProject.Models;
using myFirstDotnetProject.Services.Identity.Interfaces;
using myFirstDotnetProject.Services.Interfaces;
using myFirstDotnetProject.ViewModels;

namespace myFirstDotnetProject.Controllers;

public class HomeController : Controller
{
    private readonly IResearchHistoryService _historyService;
    private readonly IClientIdentityService _clientIdentityService;
    private readonly ILlmClientService _llmClientService;
    private readonly ILogger<HomeController> _logger;

    public HomeController(
        IResearchHistoryService historyService,
        IClientIdentityService clientIdentityService,
        ILlmClientService llmClientService,
        ILogger<HomeController> logger)
    {
        _historyService = historyService;
        _clientIdentityService = clientIdentityService;
        _llmClientService = llmClientService;
        _logger = logger;
    }

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        bool isConnected = false;
        string statusMessage;
        IReadOnlyList<ResearchHistoryItemViewModel> recentSessions = [];

        try
        {
            isConnected = await _historyService.CanConnectAsync(cancellationToken);
            if (isConnected)
            {
                statusMessage = "PostgreSQL 資料庫連線正常";
                var clientId = _clientIdentityService.GetCurrentClientId();
                if (!string.IsNullOrWhiteSpace(clientId))
                {
                    recentSessions = await _historyService.GetHistoryAsync(
                        clientId,
                        take: 3,
                        cancellationToken: cancellationToken);
                }
            }
            else
            {
                statusMessage = "無法連線至 PostgreSQL 資料庫，請確認 Docker 容器是否已啟動。";
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "檢查 PostgreSQL 資料庫連線或載入最近紀錄時發生例外錯誤。");
            statusMessage = "資料庫連線失敗，請確認 Docker PostgreSQL 服務與連線設定。";
        }

        var llmStatusMessage = _llmClientService.IsConfigured
            ? $"LLM API 已設定（{_llmClientService.ProviderName} / {_llmClientService.ModelName}）"
            : $"尚未設定 LLM API Key（目前 Provider：{_llmClientService.ProviderName}、Model：{_llmClientService.ModelName}），請透過 dotnet user-secrets 或環境變數設定 Llm:ApiKey。";

        var viewModel = new HomeIndexViewModel
        {
            IsDatabaseConnected = isConnected,
            DatabaseStatusMessage = statusMessage,
            IsLlmConfigured = _llmClientService.IsConfigured,
            LlmStatusMessage = llmStatusMessage,
            RecentSessions = recentSessions
        };

        return View(viewModel);
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
