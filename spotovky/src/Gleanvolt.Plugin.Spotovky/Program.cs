using Gleanvolt.Feeds;
using Gleanvolt.Plugin.Spotovky;

// Czech day-ahead spot prices from spotovky.cz as a Gleanvolt grid-price plugin: for every slot it publishes the import
// price (spot plus the supplier's fee, before distribution) and the export price (spot minus the buyer's fee), with the
// fees set on its own page. See README.md.

var plugin = new PluginInfo("spotovky", "Spotovky", SpotovkyOptions.SectionName, Port: 8106);
var builder = FeedPluginHost.CreateGridPriceBuilder<SpotovkyFeed>(args, plugin);

var options = builder.Configuration.GetSection(SpotovkyOptions.SectionName).Get<SpotovkyOptions>() ?? new SpotovkyOptions();
builder.Services.AddSingleton(options);
builder.Services.AddHttpClient<SpotovkyClient>(client =>
{
    client.BaseAddress = new Uri(options.BaseUrl, UriKind.Absolute);
    client.Timeout = options.RequestTimeout;
});
builder.Services.AddSingleton<ImportFee>();
builder.Services.AddSingleton<ExportFee>();
builder.Services.AddHostedService<AfternoonPoller>();

FeedPluginHost.Build(builder).Run();
