using Microsoft.Extensions.AI;

namespace myFirstDotnetProject.Services.Interfaces;

public record LlmRequestOptions(
    float? Temperature = null,
    int? MaxOutputTokens = null,
    bool RequireJsonObject = false,
    IReadOnlyList<AITool>? Tools = null);

public interface ILlmClientService
{
    bool IsConfigured { get; }

    string ProviderName { get; }

    string ModelName { get; }

    Task<string> CompleteAsync(
        string systemPrompt,
        string userPrompt,
        LlmRequestOptions? requestOptions = null,
        CancellationToken cancellationToken = default);

    Task<T> CompleteJsonAsync<T>(
        string systemPrompt,
        string userPrompt,
        LlmRequestOptions? requestOptions = null,
        CancellationToken cancellationToken = default);
}
