using Gleanvolt.Feeds;
using Gleanvolt.Plugin.SolarForecastSample;

// A sample solar-forecast plugin for Gleanvolt, and the template a real one starts from: the same fake curve every
// time, with a page of its own for its one setting. Do not run it against a live installation with External
// selected: Forecasted and Targeted would plan the car's charging by a fake forecast. See README.md.

var plugin = new PluginInfo("solar-forecast-sample", "Solar forecast sample", "SolarForecastSample", Port: 8104);
var builder = FeedPluginHost.CreateSolarForecastBuilder<SampleForecast>(args, plugin);

builder.Services.AddHostedService<HourlyPublisher>();

FeedPluginHost.Build(builder).Run();
