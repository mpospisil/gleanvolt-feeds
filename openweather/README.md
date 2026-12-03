# OpenWeather: the weather as a plugin

OpenWeatherMap as a weather plugin for [Gleanvolt](https://github.com/mpospisil/gleanvolt): since gleanvolt#425 the
only way Gleanvolt gets OpenWeatherMap's weather, which it no longer calls itself. It reads the current conditions at
the site from OpenWeatherMap's free current-weather endpoint when Gleanvolt asks, and serves its own page for the API
key, which Gleanvolt shows under **Settings → Weather**.

Gleanvolt records the weather on each charging session, when it opens and when it closes. Nothing in charge control
reads it.

It began in Gleanvolt's repository as a copy of the built-in integration (gleanvolt#424) and now runs on
[`Gleanvolt.Feeds.Hosting`](https://github.com/mpospisil/gleanvolt/blob/main/src/Gleanvolt.Feeds.Hosting/README.md),
the layer every feed plugin shares. Released from this repository with a tag `openweather-v<version>`: an image,
`ghcr.io/mpospisil/gleanvolt-plugin-openweather`, and a zip per platform. Gleanvolt 1.4.0 or later.

> **Run it with A plugin chosen** under **Weather** on Gleanvolt's Settings. Enter the key on this plugin's page, or
> pass it as `OPENWEATHER_API_KEY` (Gleanvolt's compose file falls back to the old `WEATHER_API_KEY`).

## What it does

- **Answers Gleanvolt** when it asks for the weather: when a session opens or closes, and when
  `GET /api/v1/forecast?weather=true` is called. It also answers once after every hello.
- **Spends few calls.** It reads OpenWeatherMap at most once every 10 minutes for a site, and answers a sooner request
  with the reading it has. A day of charging costs a handful of calls; the free plan allows a thousand.
- **Says what's wrong.** No key, or no location in Gleanvolt: Gleanvolt shows that the owner is needed (`not-set-up`). A
  refused key: the same (`refused`). OpenWeatherMap down, limiting calls or answering something it can't read:
  Gleanvolt shows the weather isn't being read (`unreachable`, `rate-limited`, `service-changed`). Nothing is retried on
  a clock: Gleanvolt's next request is the next try.

Its page shows the plugin's status, whether Gleanvolt is connected and when the plugin last sent to it, the site
Gleanvolt gave it, the last reading, and the key: enter it, **Save and check** (an accepted key also publishes a reading at once, a second call), or **Remove** it. The key is
never shown back. The page is in English and Czech, in the language Gleanvolt opens it with.

## Run it

The plugin needs no token and no address: started, it looks for Gleanvolt on the network and asks to be accepted.
Accept it in Gleanvolt under **Settings → Plugins**, after checking that the code there matches the one on the plugin's
page. The token it is given is kept in its data directory.

**From the image** (`linux/amd64`, `linux/arm64`), beside Gleanvolt on the same machine:

```sh
docker run -d --name gleanvolt-plugin-openweather --restart unless-stopped --init \
  --network host \
  -v gleanvolt-plugin-openweather:/data \
  ghcr.io/mpospisil/gleanvolt-plugin-openweather:latest
```

The image runs as the non-root `app` user (UID 1654), and `/data` is that user's alone. A named volume takes those
permissions over; a bind-mounted host directory must be `chown 1654:1654` and `chmod 700`. On a bridge network instead
of the host's, publish the port (`-p 8096:8096`) and set `Gleanvolt:Endpoint` and `Gleanvolt:PageUrl`, since the plugin
no longer shares Gleanvolt's `localhost`.

**On the Pi, with Gleanvolt's deploy scripts:** `GLEANVOLT_PLUGINS=openweather` in `/opt/gleanvolt/.env`, then deploy.
The compose service is `gleanvolt-plugin-openweather` under the `openweather` profile, its data in
`plugins/openweather`.

**Debian, Ubuntu, Raspberry Pi OS (.deb):**

```sh
curl -fsSL https://github.com/mpospisil/gleanvolt-plugin-release/releases/latest/download/install.sh | sudo sh -s openweather
```

This installs the newest `gleanvolt-plugin-openweather` package and starts its systemd service at once (amd64 and arm64). Run
it again to upgrade. Without the one-liner, download `gleanvolt-plugin-openweather_<version>_arm64.deb` (or `amd64`) from the
[releases](https://github.com/mpospisil/gleanvolt-feeds/releases) and run `sudo apt install ./gleanvolt-plugin-openweather_<version>_arm64.deb`.

The page is on port 8096. The service then waits to be accepted under Gleanvolt's **Settings → Plugins**.
Settings are in `/etc/gleanvolt-plugin-openweather/plugin.env`; the detected page address is in `page-url.env` beside it, and
`plugin.env` overrides it. The API key is entered on the plugin's own page, not in `plugin.env`. Data is in `/var/lib/gleanvolt-plugin-openweather`. Check it with
`systemctl status gleanvolt-plugin-openweather` and `journalctl -u gleanvolt-plugin-openweather`. The page's own requests aren't logged; to log them too, add
`Logging__LogLevel__Microsoft=Information` to `plugin.env` and restart the service.

`install.sh` refuses while a Docker copy of `openweather` itself is running; other feed plugins run side by side with it.

**Windows (winget):**

```sh
winget install MartinPospisil.Gleanvolt.Plugin.OpenWeather
```

Then run `gleanvolt-plugin-openweather` in a terminal. It stops when the window closes. It keeps its settings in a `data`
folder beside the program, wherever it is started from, or wherever `--DataDirectory=<path>` points. winget has it once the plugin's first submission is accepted; until then use the zip.

**From a zip** (`win-x64`, `linux-x64`, `linux-arm64`): unpack
`gleanvolt-plugin-openweather-<version>-<platform>.zip` (one folder named for the platform, such as `linux-arm64/`) and
run `Gleanvolt.Plugin.OpenWeather` (`.exe` on Windows) from inside it, which then holds `data/`. It listens on `localhost` only; for another device add
`--Urls=http://0.0.0.0:8096` and allow it through the firewall.

**Open the page** from Gleanvolt's **Settings → Weather**, where it is in a frame, or from **Settings → Plugins**. Opened
straight at its own address (`http://localhost:8096/`), it sends the browser to Gleanvolt's login first. Enter the key
and press **Save and check**.

## Configuration

| Key | Default | |
| --- | --- | --- |
| `Gleanvolt:Endpoint` | found on the network | Gleanvolt's address, when it can't be found (another network, a bridge network) |
| `Gleanvolt:Token` | from pairing | A token from Gleanvolt's **Settings → Plugins**, instead of pairing |
| `Urls` | `http://localhost:8096` | Where the page listens. In the image, `http://0.0.0.0:8096` |
| `Gleanvolt:PageUrl` | `Urls`, with `0.0.0.0` read as `localhost` | The page's address **as the owner's browser reaches it**, when the plugin is on another machine than Gleanvolt |
| `Gleanvolt:FrameAncestors` | Gleanvolt's origin, any name on its port once paired | Who may show the page in a frame (CSP `frame-ancestors`) |
| `OpenWeather:ApiKey` | | A key from the configuration, then `OPENWEATHER_API_KEY`. A key saved on the page wins over both |
| `OpenWeather:DataDirectory`, or `DataDirectory` | `data` (the image: `/data`) | Where the key and the token are kept |
| `OpenWeather:BaseUrl` | `https://api.openweathermap.org/` | OpenWeatherMap's address |
| `OpenWeather:RequestTimeout` | `00:00:10` | How long one call may take. Gleanvolt waits 15 seconds for an answer |
| `OpenWeather:MinimumTimeBetweenReads` | `00:10:00` | A request sooner than this answers with the last reading |

Any key can be an environment variable (`Gleanvolt__Token`), a command-line argument (`--Gleanvolt:Token=…`) or a user
secret. The site's location is not configuration: Gleanvolt sends it when the plugin connects.

## The data directory holds the key

The data directory holds `api-key`, the OpenWeatherMap key, and `gleanvolt-token`, the token pairing gave it, through
the SDK's secret store. On Linux they are plain files readable and writable by the plugin's user alone (`0600`), in a
directory only that user can open (`0700`): not encrypted. On Windows they are encrypted with DPAPI for the user the
plugin runs as. Keep the directory out of backups and shares you wouldn't give the key to, and out of any repository.
The key is never logged.

`keys/` beside them holds the page's own ASP.NET Core keys (its Blazor circuits), not the API key.

## Moving from the plugin built in Gleanvolt's repository

Before this repository the plugin lived in Gleanvolt's (`plugins/Gleanvolt.Plugin.OpenWeather`) and was released with
Gleanvolt. Its data directory reads unchanged: the same `api-key` and token files, the same section, the same port and
the same keys for the page. Run the new image with the old volume (Gleanvolt's compose mounts `plugins/openweather` at
`/data`) and it keeps its key and stays paired.

## Building

```sh
dotnet test openweather/Gleanvolt.Plugin.OpenWeather.slnx
docker build -f docker/Dockerfile --build-arg PLUGIN=OpenWeather --build-arg PORT=8096 -t gleanvolt-plugin-openweather .
```

From the repository root. For the Pi's arm64, add `--platform linux/arm64`; the image is cross-compiled, so an amd64
machine builds it at native speed. The tests fake OpenWeatherMap and never call it.

While developing, run it against a Gleanvolt elsewhere on the network:

```sh
dotnet run --project openweather/src/Gleanvolt.Plugin.OpenWeather -- \
  --Urls=http://0.0.0.0:8096 \
  --Gleanvolt:PageUrl=http://<this machine's address>:8096/
```

## What changed from the built-in, and why

The code is a copy of what was `src/Gleanvolt.Infrastructure/OpenWeather/` (`OpenWeatherMapService`,
`WeatherKeyStore`, `WeatherOptions`) and of the key's place on Settings (`WeatherKeyForm`), all removed
from Gleanvolt in gleanvolt#425.

| What | Built-in | Plugin | Why |
| --- | --- | --- | --- |
| Dependencies | `Gleanvolt.Core`, `Gleanvolt.Infrastructure` | `Gleanvolt.Feeds.Hosting` only | A plugin sees only the SDK |
| The reading | `WeatherReading` (`WeatherObservation` + sunrise, sunset) | The contract's `WeatherData`, flat | Gleanvolt maps it back; the contract is one record |
| Missing figures | Cloud cover defaulted to 0 when the answer had none | Left out (`null`) | Absent means unknown in the contract; Gleanvolt's stored figures became nullable for it |
| Units | `Weather:Units`, `metric` by default | Always `metric` | The contract is in SI; there is nothing to choose |
| Location | `PvSystemInfo`, read at start | The welcome's `site`, from Gleanvolt | One place for the location |
| The key | `Weather:ApiKey` / `WEATHER_API_KEY`, or Settings, in Gleanvolt's secret store | `OpenWeather:ApiKey` / `OPENWEATHER_API_KEY`, or the plugin's page, in the SDK's secret store (gleanvolt#416) | A plugin has no Gleanvolt settings or secret store. The same protection: `0600` on Linux, DPAPI on Windows |
| Failures | Logged once, the session recorded without weather | A status Gleanvolt shows (`not-set-up`, `refused`, `rate-limited`, `unreachable`, `service-changed`), in English and Czech | The owner sees a refused key on Settings, not only in a log |
| A call per request | Every session end asks OpenWeatherMap | At most one call per 10 minutes | The SDK asks after every hello too; a reconnecting Gleanvolt must not mean a burst of calls |
| Time limit | 5 s per call (`Weather:RequestTimeout`) | 10 s per call; Gleanvolt waits 15 s for the answer | The answer travels one more hop |
| The key check | On Settings, `Save and check` | On the plugin's page, `Save and check`; a good key also publishes a reading at once | The status in Gleanvolt clears without waiting for the next session |

Not changed: the endpoint (`data/2.5/weather`, the free plan), the field mapping, hPa to Pa, Unix
seconds to UTC, and sunrise or sunset of 0 read as "not reported".
