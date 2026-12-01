using System.ClientModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using Azure;
using Azure.AI.OpenAI;
using Google.GenAI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.Exceptions;
using myFirstDotnetProject.Services.Interfaces;
using OpenAI;

namespace myFirstDotnetProject.Services;

public class LlmClientService : ILlmClientService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: true) }
    };

    private readonly LlmOptions _options;
    private readonly ILogger<LlmClientService> _logger;
    private readonly IChatClient? _chatClientOverride;
    private readonly Lazy<IChatClient>? _lazyChatClient;

    public LlmClientService(
        IOptions<LlmOptions> options,
        ILogger<LlmClientService> logger)
        : this(options, logger, chatClientOverride: null)
    {
    }

    public LlmClientService(
        IOptions<LlmOptions> options,
        ILogger<LlmClientService> logger,
        IChatClient? chatClientOverride)
    {
        _options = options.Value;
        _logger = logger;
        _chatClientOverride = chatClientOverride;

        if (_chatClientOverride is null && _options.IsConfigured)
        {
            _lazyChatClient = new Lazy<IChatClient>(CreateChatClient);
        }
    }

    public bool IsConfigured => _chatClientOverride is not null || _options.IsConfigured;

    public string ProviderName => string.IsNullOrWhiteSpace(_options.Provider) ? "OpenAI" : _options.Provider.Trim();

    public string ModelName => string.IsNullOrWhiteSpace(_options.Model) ? "(未指定)" : _options.Model.Trim();

    public async Task<string> CompleteAsync(
        string systemPrompt,
        string userPrompt,
        LlmRequestOptions? requestOptions = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(systemPrompt);
        ArgumentException.ThrowIfNullOrWhiteSpace(userPrompt);

        var client = GetConfiguredClient();
        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, systemPrompt),
            new(ChatRole.User, userPrompt)
        };

        var chatOptions = new ChatOptions
        {
            Temperature = requestOptions?.Temperature ?? _options.Temperature,
            MaxOutputTokens = requestOptions?.MaxOutputTokens ?? _options.MaxOutputTokens
        };

        if (requestOptions?.RequireJsonObject == true)
        {
            chatOptions.ResponseFormat = ChatResponseFormat.Json;
        }

        if (requestOptions?.Tools is { Count: > 0 })
        {
            chatOptions.Tools = [.. requestOptions.Tools];
        }

        var maxAttempts = Math.Max(1, _options.MaxRetries + 1);
        Exception? lastException = null;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (_options.TimeoutSeconds > 0)
            {
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));
            }

            try
            {
                var response = await client.GetResponseAsync(messages, chatOptions, timeoutCts.Token);
                var text = response.Text?.Trim();

                if (string.IsNullOrWhiteSpace(text))
                {
                    throw new LlmUnavailableException("AI 模型回傳了空白內容，無法完成本次推論。");
                }

                return text;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (ClientResultException ex) when (ex.Status is 401 or 403)
            {
                _logger.LogError(ex, "LLM API 驗證失敗（HTTP {Status}），Provider: {Provider}", ex.Status, ProviderName);
                throw new LlmUnavailableException(
                    $"LLM API 驗證失敗（HTTP {ex.Status}），請檢查 {ProviderName} 的 API Key 或存取權限設定。",
                    ex);
            }
            catch (ClientResultException ex) when (ex.Status is 400 or 404)
            {
                _logger.LogError(ex, "LLM API 請求參數或模型名稱無效（HTTP {Status}），Model: {Model}", ex.Status, ModelName);
                throw new LlmUnavailableException(
                    $"LLM API 請求失敗（HTTP {ex.Status}），請檢查模型名稱「{ModelName}」與端點設定是否正確。",
                    ex);
            }
            catch (Exception ex) when (IsTransientException(ex, cancellationToken) && attempt < maxAttempts)
            {
                lastException = ex;
                var delay = TimeSpan.FromMilliseconds(500 * Math.Pow(2, attempt - 1));
                _logger.LogWarning(
                    ex,
                    "LLM API 第 {Attempt}/{MaxAttempts} 次呼叫發生暫時性錯誤，將於 {DelayMs}ms 後重試。",
                    attempt,
                    maxAttempts,
                    delay.TotalMilliseconds);
                await Task.Delay(delay, cancellationToken);
            }
            catch (LlmUnavailableException)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastException = ex;
                break;
            }
        }

        _logger.LogError(lastException, "LLM API 呼叫失敗（Provider: {Provider}, Model: {Model}）。", ProviderName, ModelName);
        throw new LlmUnavailableException(
            $"目前無法連線至 AI 服務（{ProviderName} / {ModelName}），請確認網路連線、端點網址與 API Key 後再試。",
            lastException!);
    }

    public async Task<T> CompleteJsonAsync<T>(
        string systemPrompt,
        string userPrompt,
        LlmRequestOptions? requestOptions = null,
        CancellationToken cancellationToken = default)
    {
        var jsonOptions = (requestOptions ?? new LlmRequestOptions()) with { RequireJsonObject = true };
        var rawResponse = await CompleteAsync(systemPrompt, userPrompt, jsonOptions, cancellationToken);
        var cleanedJson = ExtractJsonPayload(rawResponse);

        try
        {
            var deserialized = JsonSerializer.Deserialize<T>(cleanedJson, JsonOptions);
            if (deserialized is null)
            {
                throw new LlmUnavailableException("AI 回傳的 JSON 結構為空，無法解析研究結果。");
            }

            return deserialized;
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "解析 LLM JSON 回應失敗。原始回應片段：{Snippet}", TruncateForLog(rawResponse, 400));
            throw new LlmUnavailableException("AI 模型回傳的結構化資料格式異常，無法解析，請稍後再試。", ex);
        }
    }

    private IChatClient GetConfiguredClient()
    {
        if (_chatClientOverride is not null)
        {
            return _chatClientOverride;
        }

        if (!_options.IsConfigured || _lazyChatClient is null)
        {
            var requirementHint = _options.IsAzureOpenAi
                ? "請先透過 .env（Llm__Endpoint、Llm__ApiKey、Llm__Model）或 dotnet user-secrets 設定 Azure OpenAI 端點、金鑰與部署名稱"
                : _options.IsVllm
                    ? "請先透過 .env（Llm__Endpoint）或 dotnet user-secrets 設定有效的 vLLM 端點網址"
                    : "請先透過 .env（Llm__ApiKey）或 dotnet user-secrets 設定 Llm:ApiKey";

            throw new LlmUnavailableException(
                $"尚未完成 LLM API 設定（目前 Provider：{ProviderName}、Model：{ModelName}）。{requirementHint}後再執行研究。");
        }

        return _lazyChatClient.Value;
    }

    private IChatClient CreateChatClient()
    {
        var baseClient = _options.IsGemini
            ? CreateGeminiNativeClient()
            : _options.IsAzureOpenAi
                ? CreateAzureOpenAiClient()
                : CreateOpenAiCompatibleClient();

        return baseClient
            .AsBuilder()
            .UseFunctionInvocation()
            .Build();
    }

    private IChatClient CreateGeminiNativeClient()
    {
        var apiKey = _options.ResolveApiKey();
        var googleClient = new Client(
            apiKey: apiKey,
            httpOptions: new Google.GenAI.Types.HttpOptions
            {
                ApiVersion = "v1beta"
            });

        return googleClient.AsIChatClient(_options.Model.Trim());
    }

    private IChatClient CreateAzureOpenAiClient()
    {
        var endpoint = _options.ResolveEndpoint()
            ?? throw new LlmUnavailableException("使用 Azure OpenAI 時必須設定有效的 Llm:Endpoint（例如 https://<resource>.openai.azure.com/）。");

        var apiKey = _options.ResolveApiKey();
        var azureClient = new AzureOpenAIClient(endpoint, new AzureKeyCredential(apiKey));

        return azureClient
            .GetChatClient(_options.Model.Trim())
            .AsIChatClient();
    }

    private IChatClient CreateOpenAiCompatibleClient()
    {
        var clientOptions = new OpenAIClientOptions();
        var resolvedEndpoint = _options.ResolveEndpoint();
        if (resolvedEndpoint is not null)
        {
            clientOptions.Endpoint = resolvedEndpoint;
        }

        var apiKey = _options.ResolveApiKey();
        var openAiClient = new OpenAIClient(new ApiKeyCredential(apiKey), clientOptions);

        return openAiClient
            .GetChatClient(_options.Model.Trim())
            .AsIChatClient();
    }

    internal static string ExtractJsonPayload(string raw)
    {
        var trimmed = raw.Trim();

        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewLine = trimmed.IndexOf('\n');
            if (firstNewLine >= 0)
            {
                trimmed = trimmed[(firstNewLine + 1)..];
            }

            var lastFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
            if (lastFence >= 0)
            {
                trimmed = trimmed[..lastFence];
            }

            trimmed = trimmed.Trim();
        }

        var firstBrace = trimmed.IndexOf('{');
        var lastBrace = trimmed.LastIndexOf('}');
        if (firstBrace >= 0 && lastBrace > firstBrace)
        {
            return trimmed[firstBrace..(lastBrace + 1)];
        }

        var firstBracket = trimmed.IndexOf('[');
        var lastBracket = trimmed.LastIndexOf(']');
        if (firstBracket >= 0 && lastBracket > firstBracket)
        {
            return trimmed[firstBracket..(lastBracket + 1)];
        }

        return trimmed;
    }

    private static bool IsTransientException(Exception ex, CancellationToken callerToken)
    {
        if (ex is OperationCanceledException && !callerToken.IsCancellationRequested)
        {
            return true;
        }

        if (ex is HttpRequestException or TimeoutException)
        {
            return true;
        }

        if (ex is ClientResultException clientEx)
        {
            return clientEx.Status is 408 or 429 or >= 500;
        }

        return false;
    }

    private static string TruncateForLog(string text, int maxLength) =>
        text.Length <= maxLength ? text : text[..maxLength] + "...";
}
