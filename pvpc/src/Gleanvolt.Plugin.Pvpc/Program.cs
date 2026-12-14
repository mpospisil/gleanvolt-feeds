using Gleanvolt.Feeds;
using Gleanvolt.Plugin.Pvpc;

// Spain's regulated PVPC 2.0TD (Península) as a Gleanvolt grid-price plugin: for every 15-minute slot it publishes the
// import price (the hour's PVPC energy term from REE, tolls and charges included, so distribution is 0 in Gleanvolt)
// and the export price (the hour's surplus energy price from ESIOS, for compensación simplificada). See README.md.

var plugin = new PluginInfo("pvpc", "PVPC", PvpcOptions.SectionName, Port: 8110);
var builder = FeedPluginHost.CreateGridPriceBuilder<PvpcFeed>(args, plugin);

var options = builder.Configuration.GetSection(PvpcOptions.SectionName).Get<PvpcOptions>() ?? new PvpcOptions();
builder.Services.AddSingleton(options);
builder.Services.AddHttpClient<ReeClient>(client =>
{
    client.BaseAddress = new Uri(options.ReeBaseUrl, UriKind.Absolute);
    client.Timeout = options.RequestTimeout;
});
builder.Services.AddHttpClient<EsiosClient>(client =>
{
    client.BaseAddress = new Uri(options.EsiosBaseUrl, UriKind.Absolute);
    client.Timeout = options.RequestTimeout;
});
builder.Services.AddSingleton<EsiosToken>();
builder.Services.AddHostedService<EveningPoller>();

FeedPluginHost.Build(builder).Run();
