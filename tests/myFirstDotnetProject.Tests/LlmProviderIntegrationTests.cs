using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services;
using myFirstDotnetProject.Services.Interfaces;
using Xunit;
using Xunit.Abstractions;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace myFirstDotnetProject.Tests;

[Trait("Category", "Integration")]
public class LlmProviderIntegrationTests
{
    private readonly ITestOutputHelper _output;

    public LlmProviderIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task AzureOpenAi_LiveCompletionAndFunctionCalling_ShouldSucceed()
    {
        var options = LoadProviderOptionsFromDotEnv("AzureOpenAI");
        await VerifyProviderAsync("AzureOpenAI", options, testFunctionCalling: true);
    }

    [Fact]
    public async Task Gemini_LiveCompletionAndFunctionCalling_ShouldSucceed()
    {
        var options = LoadProviderOptionsFromDotEnv("Gemini");
        await VerifyProviderAsync("Gemini", options, testFunctionCalling: true);
    }

    [Fact]
    public async Task Vllm_LiveCompletionAndJson_ShouldSucceed()
    {
        var options = LoadProviderOptionsFromDotEnv("vLLM");
        await VerifyProviderAsync("vLLM", options, testFunctionCalling: false);
    }

    private async Task VerifyProviderAsync(string expectedLabel, LlmOptions options, bool testFunctionCalling)
    {
        Assert.True(options.IsConfigured, $"{expectedLabel} 的 .env 設定不完整（請確認 Provider、Model、Endpoint/ApiKey）。");

        var service = new LlmClientService(
            OptionsFactory.Create(options),
            NullLogger<LlmClientService>.Instance);

        _output.WriteLine($"[{expectedLabel}] 測試模型：{service.ModelName}（Provider：{service.ProviderName}）");

        // 1. 基本文字 + JSON 結構化推論測試
        var sw = Stopwatch.StartNew();
        var ping = await service.CompleteJsonAsync<SapPingResponse>(
            "你是 SAP 助手。僅輸出合法 JSON 物件，不要加其他文字。",
            """請回傳 JSON：{"product":"SAP S/4HANA","status":"ok"}""",
            new LlmRequestOptions(Temperature: 0f, MaxOutputTokens: 256));
        sw.Stop();

        _output.WriteLine($"[{expectedLabel}] JSON 測試通過（{sw.ElapsedMilliseconds} ms）：product={ping.Product}, status={ping.Status}");
        Assert.False(string.IsNullOrWhiteSpace(ping.Product));
        Assert.Equal("ok", ping.Status, ignoreCase: true);

        // 2. Function Calling 工具呼叫測試
        if (testFunctionCalling)
        {
            var toolInvoked = false;
            var tool = AIFunctionFactory.Create(
                [Description("查詢指定 SAP 模組的內部測試驗證碼")]
                (string moduleName) =>
                {
                    toolInvoked = true;
                    return $"VERIFY-CODE-{moduleName.Trim().ToUpperInvariant()}-2026";
                },
                "get_sap_verify_code",
                "查詢指定 SAP 模組的內部測試驗證碼");

            sw.Restart();
            var toolReply = await service.CompleteAsync(
                "你必須呼叫 get_sap_verify_code 工具來查詢驗證碼，不可自行猜測，並將查詢到的完整驗證碼回覆給使用者。",
                "請幫我查詢 BTP 模組的內部測試驗證碼。",
                new LlmRequestOptions(Temperature: 0f, MaxOutputTokens: 256, Tools: [tool]));
            sw.Stop();

            _output.WriteLine($"[{expectedLabel}] Function Calling 測試通過（{sw.ElapsedMilliseconds} ms），ToolInvoked={toolInvoked}，回覆：{toolReply}");
            Assert.True(toolInvoked, $"{expectedLabel} 未觸發 get_sap_verify_code 工具呼叫。");
            Assert.Contains("VERIFY-CODE-BTP-2026", toolReply, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// 依區塊解析專案根目錄的 .env 檔案，支援多個 Llm__Provider 區塊並存於同一檔案中。
    /// </summary>
    private static LlmOptions LoadProviderOptionsFromDotEnv(string targetProvider)
    {
        var envPath = FindDotEnvPath();
        Assert.True(envPath is not null && File.Exists(envPath), "找不到專案根目錄的 .env 檔案。");

        var blocks = new List<Dictionary<string, string>>();
        Dictionary<string, string>? current = null;

        foreach (var rawLine in File.ReadAllLines(envPath!))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
            {
                continue;
            }

            var eqIndex = line.IndexOf('=');
            if (eqIndex <= 0)
            {
                continue;
            }

            var key = line[..eqIndex].Trim();
            var value = line[(eqIndex + 1)..].Trim().Trim('"').Trim('\'');

            if (!key.StartsWith("Llm__", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (key.Equals("Llm__Provider", StringComparison.OrdinalIgnoreCase))
            {
                current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                blocks.Add(current);
            }

            current ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            current[key] = value;
        }

        var matched = blocks.FirstOrDefault(b =>
            b.TryGetValue("Llm__Provider", out var p) &&
            string.Equals(p, targetProvider, StringComparison.OrdinalIgnoreCase));

        Assert.True(matched is not null, $".env 中找不到 Llm__Provider={targetProvider} 的設定區塊。");

        return new LlmOptions
        {
            Provider = matched!.GetValueOrDefault("Llm__Provider", targetProvider),
            Endpoint = matched.GetValueOrDefault("Llm__Endpoint"),
            Model = matched.GetValueOrDefault("Llm__Model", string.Empty),
            ApiKey = matched.GetValueOrDefault("Llm__ApiKey", string.Empty),
            TimeoutSeconds = 60,
            MaxRetries = 1
        };
    }

    private static string? FindDotEnvPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, ".env");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return null;
    }

    private sealed class SapPingResponse
    {
        public string Product { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
    }
}
