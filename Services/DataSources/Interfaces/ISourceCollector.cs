using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Services.DataSources.Models;

namespace myFirstDotnetProject.Services.DataSources.Interfaces;

public interface ISourceCollector
{
    string Name { get; }

    DataSourceType PrimarySourceType { get; }

    bool IsEnabled { get; }

    Task<SourceCollectionBatch> CollectAsync(
        SourceSearchRequest request,
        CancellationToken cancellationToken = default);
}
