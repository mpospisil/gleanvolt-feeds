using Gleanvolt.Providers.Client;
using Microsoft.Extensions.Configuration;

namespace Gleanvolt.Plugin.OpenWeather.Tests;

/// <summary>
/// The key's sources, in order: saved on the page, <c>OpenWeather:ApiKey</c>, then <c>OPENWEATHER_API_KEY</c>. And an
/// installation upgraded from the plugin that lived in Gleanvolt's repository keeps the key it saved.
/// </summary>
public sealed class ApiKeyTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gleanvolt-openweather-key-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void ADataDirectoryFromTheOldPluginKeepsItsKey()
    {
        // What the old plugin's ApiKeyStore wrote: "api-key", through the SDK's secret store.
        Assert.True(new ProviderSecretStore(_directory).Write("api-key", "owm-saved-before"));

        var key = new ApiKey(new ProviderSecretStore(_directory), Configuration(("OpenWeather:ApiKey", "from-config")));

        Assert.Equal("owm-saved-before", key.Current);
        Assert.Equal(ApiKeySource.Page, key.Source);
    }

    [Fact]
    public void TheConfigurationsKeyIsOpenWeatherApiKeyThenTheEnvironmentsName()
    {
        var files = new ProviderSecretStore(_directory);

        var both = new ApiKey(files, Configuration(("OpenWeather:ApiKey", "from-section"), ("OPENWEATHER_API_KEY", "from-env")));
        Assert.Equal("from-section", both.Current);
        Assert.Equal(ApiKeySource.Environment, both.Source);

        var envOnly = new ApiKey(files, Configuration(("OpenWeather:ApiKey", " "), ("OPENWEATHER_API_KEY", "from-env")));
        Assert.Equal("from-env", envOnly.Current);
        Assert.Equal(ApiKeySource.Environment, envOnly.Source);

        var none = new ApiKey(files, Configuration());
        Assert.Null(none.Current);
        Assert.Equal(ApiKeySource.None, none.Source);
    }

    [Fact]
    public void SavingAndClearingSayTheKeyChanged()
    {
        var key = new ApiKey(new ProviderSecretStore(_directory), Configuration(("OPENWEATHER_API_KEY", "from-env")));
        var changes = 0;
        key.Changed += () => changes++;

        Assert.True(key.Save("from-page"));
        Assert.Equal("from-page", new ProviderSecretStore(_directory).Read("api-key"));
        key.Clear();

        Assert.Equal(2, changes);
        Assert.Equal("from-env", key.Current);
        Assert.Null(new ProviderSecretStore(_directory).Read("api-key"));
        Assert.Throws<ArgumentException>(() => key.Save("  "));
    }

    private static IConfiguration Configuration(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value)))
            .Build();
}
