# Gleanvolt feed plugins

[Gleanvolt](https://github.com/mpospisil/gleanvolt) charges an electric car from your own solar power. A **feed
plugin** gives it one kind of data from outside: the weather, grid prices, an electricity tariff or a solar forecast.
It only supplies data; Gleanvolt does the planning. Each has its own page for its settings, such as an API key, which
you open from Gleanvolt's **Settings → Plugins**. A feed fix ships here without a Gleanvolt release.

## The plugins

Each plugin's README is its setup page.

| Plugin | Gives | From |
|---|---|---|
| [OpenWeather](openweather/README.md) | the weather | OpenWeatherMap |
| [PVPC](pvpc/README.md) | grid prices (Spain, regulated PVPC 2.0TD, Península) | Red Eléctrica (REE) |
| [Spotovky](spotovky/README.md) | grid prices (Czech spot market) | spotovky.cz |

## Plugins by other authors

| Plugin | Gives | Repository |
|---|---|---|

None yet. Wrote one in your own repository? [Open an issue](https://github.com/mpospisil/gleanvolt-feeds/issues) to
have it listed here.

## Your data source isn't here?

You can add it: a weather service, your country's grid prices, your tariff or a solar forecast. Start from a sample
made to be copied: [solar forecast](solar-sample/README.md) or [tariff](tariff-sample/README.md), or from the plugin
here closest to yours. An AI agent such as Claude Code can do that work with you.
[Add your own device](https://mpospisil.github.io/gleanvolt/latest/en/devices/add-your-own/) in Gleanvolt's manual has
the steps. Then hand it in as a pull request here: it is reviewed and released with the others.

## Images and pages

| Plugin | Image | Page |
|---|---|---|
| openweather | `ghcr.io/mpospisil/gleanvolt-plugin-openweather` | 8096 |
| spotovky | `ghcr.io/mpospisil/gleanvolt-plugin-spotovky` (Gleanvolt 1.5.0 or later) | 8106 |
| pvpc | `ghcr.io/mpospisil/gleanvolt-plugin-pvpc` (Gleanvolt 1.5.0 or later) | 8110 |
| solar-sample | not released | 8104 |
| tariff-sample | not released | 8105 |

Each released plugin is released on its own, by a tag `<name>-v<version>` such as `openweather-v1.4.0`, through
[gleanvolt-plugin-release](https://github.com/mpospisil/gleanvolt-plugin-release), as an image (`linux/amd64`,
`linux/arm64`), a `.deb` (amd64, arm64), a winget package and a self-contained zip (`win-x64`, `linux-x64`,
`linux-arm64`). Each folder's README says how to run it. Gleanvolt 1.4.0 or later.

## Layout: a solution per plugin

Each plugin is a folder of its own, laid out as a plugin in its own repository is:

```
openweather/
  Gleanvolt.Plugin.OpenWeather.slnx
  README.md
  src/Gleanvolt.Plugin.OpenWeather/      the plugin: Program.cs, Pages/Home.razor
  tests/Gleanvolt.Plugin.OpenWeather.Tests/
```

A plugin references only packages from nuget.org: `Gleanvolt.Feeds.Hosting` (the host, the page, the settings) and,
for its tests, xUnit, bUnit and `Microsoft.Extensions.TimeProvider.Testing` (the tests build the host in process, so they need no other Gleanvolt package). Nothing is shared between the folders but `Directory.Build.props`,
`Directory.Build.targets` and `NuGet.config`, so any one of them can be lifted into a repository of its own unchanged,
with those files beside it.

A plugin's page texts live in `Resources/PageText.resx` (English, the neutral file) and `Resources/PageText.cs.resx`
(Czech) under its `src` folder. The root `Directory.Build.targets` generates an internal `PageText` class from the
neutral file, so a missing key is a compile error. A language the plugin lacks falls back to English.

## Your own feed, in your own repository

You don't need this repository to add another feed. Start a repository with a folder like the samples here
([solar forecast](solar-sample/README.md), [tariff](tariff-sample/README.md)), and follow the
[Gleanvolt.Feeds.Hosting README](https://github.com/mpospisil/gleanvolt/blob/main/src/Gleanvolt.Feeds.Hosting/README.md).
Gleanvolt takes any feed plugin the owner accepts; the owner runs it. The contract is in Gleanvolt's
[Writing a plugin](https://github.com/mpospisil/gleanvolt/blob/main/docs/WRITING_A_PLUGIN.md).

## Building

```sh
dotnet test openweather/Gleanvolt.Plugin.OpenWeather.slnx    # one plugin
dotnet test Gleanvolt.Feeds.slnx                             # every plugin
```

The packages come from nuget.org (`GleanvoltSdkVersion` in `Directory.Build.props`). To build against ones not
released yet, pack them from Gleanvolt's source into `artifacts/feed/`, which `NuGet.config` also reads:

```sh
cd ../gleanvolt
for p in Gleanvolt.Providers.Contracts Gleanvolt.Providers.Client Gleanvolt.Providers.Testing Gleanvolt.Plugins.Hosting Gleanvolt.Chargers.Hosting Gleanvolt.Cars.Hosting Gleanvolt.Feeds.Hosting Gleanvolt.Modbus Gleanvolt.Devices.Hosting Gleanvolt.Inverters.Hosting; do
  dotnet pack src/$p -c Release -p:BuildNumber=0 -p:VersionSuffix=preview.N -p:ContinuousIntegrationBuild=true -o ../gleanvolt-feeds/artifacts/feed
done
```

An image, from the repository root: `docker build -f docker/Dockerfile --build-arg PLUGIN=OpenWeather --build-arg PORT=8096 .`

## Releasing

Push a tag `<name>-v<version>`, such as `openweather-v1.4.1`. To try everything without publishing:

```sh
gh workflow run release.yml -f tag=<name>-v<version> -f dry-run=true
```

A dry run builds the branch it is dispatched on; the tag only names the plugin and version, so it need not exist yet.
A dispatch without `dry-run` rebuilds the tag only when its run failed before the Release existed; otherwise delete
the Release (not the tag) first, then re-run.

The secrets are `RELEASE_TAG_TOKEN` and `WINGET_TOKEN`. A plugin goes on winget once its first manual submission is
merged and `"winget": true` is set in its row of `plugins.json`.

## Licence

MIT (`LICENSE`). Third-party components: `THIRD-PARTY-NOTICES.md`.
