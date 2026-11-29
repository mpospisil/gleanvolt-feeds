using Gleanvolt.Feeds;
using Gleanvolt.Plugin.TariffSample;

// A sample tariff plugin for Gleanvolt, and the template a real one starts from: the same fake pattern every time,
// with a page of its own for the two prices. Do not run it against a live installation with External selected: the
// low-tariff-only options and Targeted would follow its windows. See README.md.

var plugin = new PluginInfo("tariff-sample", "Tariff sample", "TariffSample", Port: 8105);
var builder = FeedPluginHost.CreateTariffBuilder<SampleTariff>(args, plugin);

builder.Services.AddHostedService<MidnightPublisher>();

FeedPluginHost.Build(builder).Run();
