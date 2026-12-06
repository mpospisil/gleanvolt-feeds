using Gleanvolt.Feeds;
using Gleanvolt.Providers.Client.ExportPrice;
using Gleanvolt.Providers.Contracts.ExportPrice;

namespace Gleanvolt.Plugin.Spotovky;

/// <summary>The export prices for Gleanvolt, from spotovky.cz.</summary>
public sealed class SpotovkyFeed : PluginFeed, IExportPriceSource
{
    public Task<ExportPriceData> GetPricesAsync(ExportPriceWelcome site, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
