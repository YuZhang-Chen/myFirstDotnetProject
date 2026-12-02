using myFirstDotnetProject.Services.DataSources.Models;

namespace myFirstDotnetProject.Services.DataSources.Interfaces;

public interface IWebSearchClient
{
    string ProviderName { get; }

    bool IsConfigured { get; }

    Task<IReadOnlyList<WebSearchResultItem>> SearchAsync(
        string query,
        int maxResults,
        DateTimeOffset? publishedAfter = null,
        CancellationToken cancellationToken = default);
}
