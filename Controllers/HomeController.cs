using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using myFirstDotnetProject.Data;
using myFirstDotnetProject.Models;
using myFirstDotnetProject.ViewModels;

namespace myFirstDotnetProject.Controllers;

public class HomeController : Controller
{
    private readonly AppDbContext _dbContext;
    private readonly ILogger<HomeController> _logger;

    public HomeController(AppDbContext dbContext, ILogger<HomeController> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        bool isConnected = false;
        string statusMessage;

        try
        {
            isConnected = await _dbContext.Database.CanConnectAsync(cancellationToken);
            statusMessage = isConnected
                ? "PostgreSQL 資料庫連線正常"
                : "無法連線至 PostgreSQL 資料庫，請確認 Docker 容器是否已啟動。";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "檢查 PostgreSQL 資料庫連線時發生例外錯誤。");
            statusMessage = "資料庫連線失敗，請確認 Docker PostgreSQL 服務與連線設定。";
        }

        var viewModel = new HomeIndexViewModel
        {
            IsDatabaseConnected = isConnected,
            DatabaseStatusMessage = statusMessage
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
