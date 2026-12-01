using Microsoft.Extensions.Diagnostics.HealthChecks;
using myFirstDotnetProject.Services.Interfaces;

namespace myFirstDotnetProject.Services.HealthChecks;

public class LlmConfigurationHealthCheck : IHealthCheck
{
    private readonly ILlmClientService _llmClientService;

    public LlmConfigurationHealthCheck(ILlmClientService llmClientService)
    {
        _llmClientService = llmClientService;
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (_llmClientService.IsConfigured)
        {
            return Task.FromResult(HealthCheckResult.Healthy(
                $"LLM 已就緒（Provider: {_llmClientService.ProviderName}, Model: {_llmClientService.ModelName}）"));
        }

        return Task.FromResult(HealthCheckResult.Degraded(
            $"尚未設定 LLM API Key（Provider: {_llmClientService.ProviderName}, Model: {_llmClientService.ModelName}）"));
    }
}
