namespace myFirstDotnetProject.Options;

public class LlmOptions
{
    public const string SectionName = "Llm";

    public string Provider { get; set; } = "OpenAI";

    public string? Endpoint { get; set; }

    public string ApiKey { get; set; } = string.Empty;

    public string Model { get; set; } = "gpt-4o-mini";

    public float Temperature { get; set; } = 0.3f;

    public int MaxOutputTokens { get; set; } = 4096;

    public int TimeoutSeconds { get; set; } = 120;

    public int MaxRetries { get; set; } = 2;

    public bool IsGemini => string.Equals(Provider.Trim(), "Gemini", StringComparison.OrdinalIgnoreCase);

    public bool IsAzureOpenAi =>
        string.Equals(Provider.Trim(), "AzureOpenAI", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Provider.Trim(), "Azure", StringComparison.OrdinalIgnoreCase);

    public bool IsVllm => string.Equals(Provider.Trim(), "vLLM", StringComparison.OrdinalIgnoreCase);

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Model) &&
        (IsAzureOpenAi
            ? ResolveEndpoint() is not null && !string.IsNullOrWhiteSpace(ApiKey)
            : IsVllm
                ? ResolveEndpoint() is not null
                : !string.IsNullOrWhiteSpace(ApiKey));

    public string ResolveApiKey() =>
        !string.IsNullOrWhiteSpace(ApiKey)
            ? ApiKey.Trim()
            : IsVllm
                ? "EMPTY"
                : string.Empty;

    public Uri? ResolveEndpoint()
    {
        if (IsGemini)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(Endpoint) &&
            Uri.TryCreate(Endpoint.Trim(), UriKind.Absolute, out var customUri))
        {
            return customUri;
        }

        return Provider.Trim().ToLowerInvariant() switch
        {
            "openrouter" => new Uri("https://openrouter.ai/api/v1"),
            _ => null
        };
    }
}
