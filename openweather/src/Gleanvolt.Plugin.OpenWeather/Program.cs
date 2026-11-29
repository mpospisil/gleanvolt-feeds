using Gleanvolt.Feeds;
using Gleanvolt.Plugin.OpenWeather;

// OpenWeatherMap as a Gleanvolt weather plugin: it reads the current conditions at the site when Gleanvolt asks, with
// its own page for the API key, which Gleanvolt shows on its Settings. See README.md.

var plugin = new PluginInfo("openweather", "OpenWeather", OpenWeatherOptions.SectionName, Port: 8096);
var builder = FeedPluginHost.CreateWeatherBuilder<OpenWeatherFeed>(args, plugin);

var options = builder.Configuration.GetSection(OpenWeatherOptions.SectionName).Get<OpenWeatherOptions>() ?? new OpenWeatherOptions();
builder.Services.AddSingleton(options);
builder.Services.AddHttpClient<OpenWeatherClient>(client => client.BaseAddress = new Uri(options.BaseUrl, UriKind.Absolute));
builder.Services.AddSingleton<ApiKey>();

FeedPluginHost.Build(builder).Run();
