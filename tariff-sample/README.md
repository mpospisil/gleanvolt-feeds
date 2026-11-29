# Tariff sample: a template for a tariff plugin

A small plugin for [Gleanvolt](https://github.com/mpospisil/gleanvolt) on
[`Gleanvolt.Feeds.Hosting`](https://github.com/mpospisil/gleanvolt/blob/main/src/Gleanvolt.Feeds.Hosting/README.md),
the layer every feed plugin shares. It sends Gleanvolt the same fake pattern every time: **low tariff 22:00–06:00 and
13:00–15:00**, high otherwise, for today and tomorrow in the installation's time zone. It answers every request,
publishes after every accepted hello, and publishes again a minute after local midnight, so tomorrow is always in
what Gleanvolt holds.

It is a template: a real tariff plugin (a spot-price feed, say) starts from `SampleTariff.cs`, implements
`ITariffSource.GetTariffAsync` and creates its host with `FeedPluginHost.CreateTariffBuilder`. It is not released:
no image, no package.

> **Not for a live installation.** With *A plugin* chosen under *Tariff*, Gleanvolt acts on these windows: *low
> tariff only* in Fast and SolarGrid, and Targeted's low-tariff option, follow a fake tariff. Use a test
> installation, or switch back to your real tariff afterwards.

## Run it

1. In Gleanvolt, open **Settings → Forecast & prices**, and under **Tariff** choose **A plugin**.
2. Run the sample from this folder:

   ```sh
   dotnet run --project src/Gleanvolt.Plugin.TariffSample
   ```

3. Under **Settings → Plugins**, accept it when it asks to be paired.

The plugin's page, at <http://localhost:8105>, is also shown on Gleanvolt's Settings. It holds the plugin's settings:
two prices per kWh, one for the low windows and one for the high ones, in the currency Gleanvolt uses. A price may be
negative; with a point or a comma. A price left empty is no price on those windows, and Gleanvolt uses the owner's
shared price. Saved prices are used by the next tariff sent, and a connected Gleanvolt gets one right away. They can
also be given as `TariffSample:LowPrice` and `TariffSample:HighPrice` in the configuration; the page's values win.

The order doesn't matter: started before Gleanvolt, the sample keeps trying until Gleanvolt answers, and it connects
again by itself after Gleanvolt restarts.

## Tests

```sh
dotnet test Gleanvolt.Plugin.TariffSample.slnx
```

The pattern, the midnight join, the prices and the page (through bUnit) are tested without Gleanvolt.
