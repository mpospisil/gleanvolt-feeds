# Solar forecast sample: a template for a solar-forecast plugin

A small plugin for [Gleanvolt](https://github.com/mpospisil/gleanvolt) on
[`Gleanvolt.Feeds.Hosting`](https://github.com/mpospisil/gleanvolt/blob/main/src/Gleanvolt.Feeds.Hosting/README.md),
the layer every feed plugin shares. It sends Gleanvolt the same fake curve every time: **a bell from sunrise to sunset,
peaking at solar noon at 70 % of the installed kWp**, in 30-minute periods for seven days from local midnight. The
kWp, the coordinates and the time zone come from Gleanvolt's welcome, so the curve fits whatever installation it
connects to. It answers every request, publishes after every accepted hello, and publishes again at the top of every
hour.

It is a template: a real forecast plugin (Solcast, say) starts from `SampleForecast.cs`, implements
`ISolarForecastSource.GetForecastAsync` and creates its host with `FeedPluginHost.CreateSolarForecastBuilder`. It is
not released: no image, no package.

> **Not for a live installation.** With *A plugin* chosen under *Solar forecast*, Gleanvolt plans on this forecast:
> Forecasted and Targeted charge the car by a fake sunny week. Use a test installation, or switch back to Solcast
> afterwards.

## Run it

1. In Gleanvolt, open **Settings → Forecast & prices**, and under **Solar forecast** choose **A plugin**.
2. Run the sample from this folder:

   ```sh
   dotnet run --project src/Gleanvolt.Plugin.SolarForecastSample
   ```

3. Under **Settings → Plugins**, accept it when it asks to be paired.

The plugin's page, at <http://localhost:8104>, is also shown on Gleanvolt's Settings. It holds the plugin's settings:
there is one, the **peak** in watts. Empty, the peak is the installed kWp × 1000 × 70 %; a positive number replaces it.
A saved peak is used by the next forecast, and a connected Gleanvolt gets one right away. The setting can also be given
as `SolarForecastSample:PeakWatts` in the configuration; the page's value wins.

The order doesn't matter: started before Gleanvolt, the sample keeps trying until Gleanvolt answers, and it connects
again by itself after Gleanvolt restarts.

## Tests

```sh
dotnet test Gleanvolt.Plugin.SolarForecastSample.slnx
```

The curve, the saved peak and the page (through bUnit) are tested without Gleanvolt.
