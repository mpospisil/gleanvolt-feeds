using Gleanvolt.Feeds;
using Gleanvolt.Plugin.TariffSample;

// A sample tariff plugin for Gleanvolt, and the template a real one starts from: the same fake pattern every time,
// with a page of its own for its import and export prices. Do not run it against a live installation with a plugin
// tariff selected: the price limits and grid export would follow its windows. See README.md.

var plugin = new PluginInfo("tariff-sample", "Tariff sample", "TariffSample", Port: 8105);
var builder = FeedPluginHost.CreateTariffBuilder<SampleTariff>(args, plugin);

builder.Services.AddHostedService<MidnightPublisher>();

FeedPluginHost.Build(builder).Run();
