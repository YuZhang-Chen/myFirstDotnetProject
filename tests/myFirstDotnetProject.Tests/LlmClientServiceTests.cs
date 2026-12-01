using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services;
using myFirstDotnetProject.Services.Exceptions;
using Xunit;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace myFirstDotnetProject.Tests;

public class LlmClientServiceTests
{
    [Fact]
    public async Task CompleteAsync_WhenNotConfigured_ShouldThrowLlmUnavailableException()
    {
        var options = OptionsFactory.Create(new LlmOptions
        {
            Provider = "OpenAI",
            ApiKey = string.Empty,
            Model = "gpt-4o-mini"
        });

        var service = new LlmClientService(options, NullLogger<LlmClientService>.Instance);

        Assert.False(service.IsConfigured);
        await Assert.ThrowsAsync<LlmUnavailableException>(() =>
            service.CompleteAsync("system", "user"));
    }

    [Fact]
    public void LlmOptions_WhenAzureOpenAiMissingEndpoint_ShouldNotBeConfigured()
    {
        var options = new LlmOptions
        {
            Provider = "AzureOpenAI",
            Endpoint = string.Empty,
            ApiKey = "azure-test-key",
            Model = "gpt-4o-mini-deployment"
        };

        Assert.True(options.IsAzureOpenAi);
        Assert.False(options.IsConfigured);
    }

    [Fact]
    public void LlmOptions_WhenAzureOpenAiConfigured_ShouldResolveEndpointAndApiKey()
    {
        var options = new LlmOptions
        {
            Provider = "AzureOpenAI",
            Endpoint = "https://my-sap-ai.openai.azure.com/",
            ApiKey = "azure-test-key",
            Model = "gpt-4o-mini-deployment"
        };

        Assert.True(options.IsAzureOpenAi);
        Assert.True(options.IsConfigured);
        Assert.Equal("azure-test-key", options.ResolveApiKey());
        Assert.Equal(new Uri("https://my-sap-ai.openai.azure.com/"), options.ResolveEndpoint());
    }

    [Fact]
    public void LlmOptions_WhenGeminiWithApiKey_ShouldUseNativeSdkWithoutEndpoint()
    {
        var options = new LlmOptions
        {
            Provider = "Gemini",
            Endpoint = "https://generativelanguage.googleapis.com/v1beta/openai/",
            ApiKey = "gemini-test-key",
            Model = "gemini-2.5-flash"
        };

        Assert.True(options.IsGemini);
        Assert.True(options.IsConfigured);
        Assert.Null(options.ResolveEndpoint());
    }

    [Fact]
    public async Task CompleteAsync_WhenToolsProvided_ShouldForwardToolsToChatOptions()
    {
        IList<AITool>? capturedTools = null;
        var fakeClient = new FakeChatClient((_, chatOptions) =>
        {
            capturedTools = chatOptions?.Tools;
            return "tool-ready";
        });

        var options = OptionsFactory.Create(new LlmOptions
        {
            Provider = "Gemini",
            ApiKey = "test-key",
            Model = "gemini-2.5-flash",
            MaxRetries = 0
        });

        var sampleTool = AIFunctionFactory.Create(
            (string query) => $"search:{query}",
            "search_sap_docs",
            "搜尋 SAP 官方文件");

        var service = new LlmClientService(options, NullLogger<LlmClientService>.Instance, fakeClient);
        var text = await service.CompleteAsync(
            "sys",
            "usr",
            new myFirstDotnetProject.Services.Interfaces.LlmRequestOptions(Tools: [sampleTool]));

        Assert.Equal("tool-ready", text);
        Assert.NotNull(capturedTools);
        Assert.Single(capturedTools);
        Assert.Equal("search_sap_docs", capturedTools[0].Name);
    }

    [Fact]
    public void LlmOptions_WhenVllmWithoutEndpoint_ShouldNotBeConfigured()
    {
        var options = new LlmOptions
        {
            Provider = "vLLM",
            Endpoint = string.Empty,
            ApiKey = string.Empty,
            Model = "Qwen/Qwen2.5-7B-Instruct"
        };

        Assert.True(options.IsVllm);
        Assert.False(options.IsConfigured);
        Assert.Null(options.ResolveEndpoint());
    }

    [Fact]
    public void LlmOptions_WhenVllmWithCustomEndpointAndNoApiKey_ShouldUseEmptyKey()
    {
        var options = new LlmOptions
        {
            Provider = "vLLM",
            Endpoint = "https://vllm.example.com/v1",
            ApiKey = string.Empty,
            Model = "Qwen/Qwen2.5-7B-Instruct"
        };

        Assert.True(options.IsVllm);
        Assert.True(options.IsConfigured);
        Assert.Equal("EMPTY", options.ResolveApiKey());
        Assert.Equal(new Uri("https://vllm.example.com/v1"), options.ResolveEndpoint());
    }

    [Fact]
    public void LlmOptions_WhenVllmWithCustomEndpointAndApiKey_ShouldPreferCustomValues()
    {
        var options = new LlmOptions
        {
            Provider = "vllm",
            Endpoint = "http://192.168.1.50:8001/v1",
            ApiKey = "vllm-secret-token",
            Model = "meta-llama/Llama-3.1-8B-Instruct"
        };

        Assert.True(options.IsVllm);
        Assert.True(options.IsConfigured);
        Assert.Equal("vllm-secret-token", options.ResolveApiKey());
        Assert.Equal(new Uri("http://192.168.1.50:8001/v1"), options.ResolveEndpoint());
    }

    [Fact]
    public async Task CompleteJsonAsync_WhenWrappedInMarkdownFence_ShouldDeserializeSuccessfully()
    {
        var fakeClient = new FakeChatClient(_ =>
            """
            ```json
            {
              "name": "SAP S/4HANA",
              "score": 95
            }
            ```
            """);

        var options = OptionsFactory.Create(new LlmOptions
        {
            Provider = "OpenAI",
            ApiKey = "test-key",
            Model = "gpt-4o-mini",
            MaxRetries = 0
        });

        var service = new LlmClientService(options, NullLogger<LlmClientService>.Instance, fakeClient);
        var result = await service.CompleteJsonAsync<SamplePayload>("sys", "usr");

        Assert.Equal("SAP S/4HANA", result.Name);
        Assert.Equal(95, result.Score);
    }

    [Fact]
    public async Task CompleteAsync_WhenTransientErrorOccurs_ShouldRetryAndSucceed()
    {
        var attempts = 0;
        var fakeClient = new FakeChatClient(_ =>
        {
            attempts++;
            if (attempts == 1)
            {
                throw new HttpRequestException("Temporary network glitch");
            }

            return "成功回應";
        });

        var options = OptionsFactory.Create(new LlmOptions
        {
            Provider = "OpenAI",
            ApiKey = "test-key",
            Model = "gpt-4o-mini",
            MaxRetries = 2
        });

        var service = new LlmClientService(options, NullLogger<LlmClientService>.Instance, fakeClient);
        var text = await service.CompleteAsync("sys", "usr");

        Assert.Equal(2, attempts);
        Assert.Equal("成功回應", text);
    }

    private sealed class SamplePayload
    {
        public string Name { get; set; } = string.Empty;
        public int Score { get; set; }
    }

    private sealed class FakeChatClient : IChatClient
    {
        private readonly Func<IEnumerable<ChatMessage>, ChatOptions?, string> _handler;

        public FakeChatClient(Func<IEnumerable<ChatMessage>, string> handler)
            : this((messages, _) => handler(messages))
        {
        }

        public FakeChatClient(Func<IEnumerable<ChatMessage>, ChatOptions?, string> handler)
        {
            _handler = handler;
        }

        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var text = _handler(messages, options);
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, text)));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
