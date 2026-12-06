using Gleanvolt.Feeds;
using Gleanvolt.Plugin.Spotovky;

// Czech day-ahead spot prices from spotovky.cz as a Gleanvolt export-price plugin: it publishes what the owner is paid
// per exported kWh, the spot price minus the fee set on its own page, which Gleanvolt shows on its Settings. See README.md.

var plugin = new PluginInfo("spotovky", "Spotovky", SpotovkyOptions.SectionName, Port: 8106);
var builder = FeedPluginHost.CreateExportPriceBuilder<SpotovkyFeed>(args, plugin);

var options = builder.Configuration.GetSection(SpotovkyOptions.SectionName).Get<SpotovkyOptions>() ?? new SpotovkyOptions();
builder.Services.AddSingleton(options);
builder.Services.AddHttpClient<SpotovkyClient>(client =>
{
    client.BaseAddress = new Uri(options.BaseUrl, UriKind.Absolute);
    client.Timeout = options.RequestTimeout;
});
builder.Services.AddSingleton<ExportFee>();
builder.Services.AddHostedService<AfternoonPoller>();

FeedPluginHost.Build(builder).Run();
