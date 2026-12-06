using Gleanvolt.Plugins;
using Gleanvolt.Providers.Client;
using Microsoft.Extensions.Configuration;

namespace Gleanvolt.Plugin.Spotovky.Tests;

/// <summary>The plugin's page settings over a temporary data directory, deleted with it.</summary>
internal sealed class TestSettings : IDisposable
{
    public string Directory { get; } = Path.Combine(Path.GetTempPath(), "gleanvolt-spotovky-" + Guid.NewGuid().ToString("N"));

    public PluginSettings Create(params (string Key, string Value)[] configured)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configured.Select(pair => new KeyValuePair<string, string?>(pair.Key, pair.Value)))
            .Build();
        var plugin = new PluginInfo("spotovky", "Spotovky", SpotovkyOptions.SectionName, 8106) { PageAssembly = typeof(SpotovkyFeed).Assembly };
        return new PluginSettings(new ProviderSecretStore(Directory), configuration, plugin);
    }

    public void Dispose()
    {
        if (System.IO.Directory.Exists(Directory))
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
    }
}
