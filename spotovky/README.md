# Spotovky: grid prices from the Czech spot market

A plugin for [Gleanvolt](https://github.com/mpospisil/gleanvolt) that tells it what each kWh you import costs and what
each kWh you export pays. It reads the Czech day-ahead spot prices from [spotovky.cz](https://spotovky.cz/), adds the
fee your supplier charges on import, takes off the fee your buyer keeps on export, and sends both, with the spot price,
to Gleanvolt's **grid price** kind (gleanvolt#536). The import price is before distribution: Gleanvolt adds that from
its tariff. Gleanvolt stores the prices and shows them, and what each interval's export earned, on its **Grid export**
and **Energy** pages.

Built on [`Gleanvolt.Feeds.Hosting`](https://github.com/mpospisil/gleanvolt/blob/main/src/Gleanvolt.Feeds.Hosting/README.md).
Released from this repository with a tag `spotovky-v<version>`: an image, `ghcr.io/mpospisil/gleanvolt-plugin-spotovky`,
a `.deb` and a zip per platform. It needs Gleanvolt 1.5.0 or later.

## The supplier terms

Two settings, on the plugin's own page: the **import fee** and the **export fee** per kWh, in Gleanvolt's currency (0
when not set, never negative).

    import price = spot price + import fee      (before distribution, which Gleanvolt adds)
    export price = spot price − export fee

A negative spot price stays negative, the fee applied to it too: a spot price of −0.50 CZK/kWh with an export fee of
0.30 is an export price of −0.80, and with an import fee of 0.45 an import price of −0.05. There is no percentage and
no floor. Saving the fees sends the prices again at once; Gleanvolt keeps every price that has already ended as it was,
so new fees change the future only.

The fees can also be given as `Spotovky:ImportFee` and `Spotovky:ExportFee` (`Spotovky__ImportFee`,
`Spotovky__ExportFee` in the environment); one saved on the page overrides its setting.

## What it does

- **Sends three days.** Each time, yesterday, today and tomorrow as Prague days, whatever Gleanvolt's time zone: every
  slot spotovky.cz has, usually 15 minutes each (92 or 100 a day when the clocks change).
- **Currency.** CZK uses spotovky.cz's CZK/kWh price (without VAT); EUR its EUR/MWh price over 1000. Gleanvolt set to any
  other currency is told that the owner is needed (`not-set-up`): spotovky.cz prices only CZK and EUR. The fees are
  bare numbers in that currency: after switching Gleanvolt between CZK and EUR, set them again.
- **When.** When Gleanvolt asks (after every hello and hourly), every quarter of an hour from 13:00 to 15:30 Prague
  time until tomorrow's prices are complete (spotovky.cz has them from about 13:05; before that tomorrow is simply
  missing), and once each day from 15:15, after spotovky.cz republishes today and tomorrow with ČNB's final exchange
  rate at 15:00.
- **Spends few calls.** Today and tomorrow are read at most once every 5 minutes (spotovky.cz's own cache time); a
  complete past day once.
- **Says what's wrong.** spotovky.cz down, limiting requests or answering something the plugin can't read: Gleanvolt
  shows it (`unreachable`, `rate-limited`, `service-changed`), and the plugin keeps sending the prices it already has.
  With none at all it sends nothing, and Gleanvolt keeps what it stored.

**Known limitation.** spotovky.cz converts today's CZK prices again at 15:00 with the final rate. Slots that ended
before then keep the earlier rate in Gleanvolt: a small difference.

The page shows the status, whether Gleanvolt is connected, today's and tomorrow's import and export prices, the terms
and the fees. It is in English and Czech. Prices: OTE-ČR via spotovky.cz, a free service with no guarantee of availability.

## Run it

The plugin needs no token and no address: started, it looks for Gleanvolt on the network and asks to be accepted.
Accept it in Gleanvolt under **Settings → Plugins**, after checking that the code there matches the one on the plugin's
page. It is listed there under **Grid prices**. The token it is given is kept in its data directory.

**From the image** (`linux/amd64`, `linux/arm64`), beside Gleanvolt on the same machine:

```sh
docker run -d --name gleanvolt-plugin-spotovky --restart unless-stopped --init \
  --network host \
  -v gleanvolt-plugin-spotovky:/data \
  ghcr.io/mpospisil/gleanvolt-plugin-spotovky:latest
```

The image runs as the non-root `app` user (UID 1654), and `/data` is that user's alone. A named volume takes those
permissions over; a bind-mounted host directory must be `chown 1654:1654` and `chmod 700`. On a bridge network instead
of the host's, publish the port (`-p 8106:8106`) and set `Gleanvolt:Endpoint` and `Gleanvolt:PageUrl`, since the plugin
no longer shares Gleanvolt's `localhost`.

**On the Pi, with Gleanvolt's deploy scripts:** add `spotovky` to `GLEANVOLT_PLUGINS` in `/opt/gleanvolt/.env`, then
deploy. The compose service is `gleanvolt-plugin-spotovky` under the `spotovky` profile, its data in `plugins/spotovky`.

**Debian, Ubuntu, Raspberry Pi OS (.deb):**

```sh
curl -fsSL https://github.com/mpospisil/gleanvolt-plugin-release/releases/latest/download/install.sh | sudo sh -s spotovky
```

This installs the newest `gleanvolt-plugin-spotovky` package and starts its systemd service at once (amd64 and arm64).
Run it again to upgrade. Without the one-liner, download `gleanvolt-plugin-spotovky_<version>_arm64.deb` (or `amd64`)
from the [releases](https://github.com/mpospisil/gleanvolt-feeds/releases) and run
`sudo apt install ./gleanvolt-plugin-spotovky_<version>_arm64.deb`. Settings are in
`/etc/gleanvolt-plugin-spotovky/plugin.env`, data in `/var/lib/gleanvolt-plugin-spotovky`. Check it with
`systemctl status gleanvolt-plugin-spotovky` and `journalctl -u gleanvolt-plugin-spotovky`. `install.sh` refuses while
a Docker copy of `spotovky` itself is running.

**Windows (winget):**

```sh
winget install MartinPospisil.Gleanvolt.Plugin.Spotovky
```

Then run `gleanvolt-plugin-spotovky` in a terminal. It stops when the window closes. It keeps its settings in a `data`
folder beside the program, wherever it is started from, or wherever `--DataDirectory=<path>` points. winget has it once
the plugin's first submission is accepted; until then use the zip.

**From a zip** (`win-x64`, `linux-x64`, `linux-arm64`): unpack `gleanvolt-plugin-spotovky-<version>-<platform>.zip`
(one folder named for the platform, such as `linux-arm64/`) and run `Gleanvolt.Plugin.Spotovky` (`.exe` on Windows)
from inside it, which then holds `data/`. It listens on `localhost` only; for another device add
`--Urls=http://0.0.0.0:8106` and allow it through the firewall.

**Open the page** from Gleanvolt's **Settings → Plugins**, or at `http://localhost:8106/`, and enter the fees.

## Run it (development)

```sh
dotnet run --project spotovky/src/Gleanvolt.Plugin.Spotovky
```

The page is on port 8106. The plugin finds Gleanvolt on the network and asks to be accepted: accept it under
Gleanvolt's **Settings → Plugins**, after checking that the code there matches the one on the plugin's page. It is
listed there under **Grid prices**, and the **Grid export** page shows its prices.

**Upgrading from a build that sent the export price.** Gleanvolt replaced the export-price kind with the grid-price
kind (gleanvolt#536), and this plugin with it: update both together. The plugin keeps the token it was given and
connects to the new kind by itself; the export fee saved on the page is kept, and the import fee starts at 0.

| Setting | Default | |
|---|---|---|
| `Spotovky:BaseUrl` | `https://api.spotovky.cz/` | the API's address |
| `Spotovky:RequestTimeout` | `00:00:10` | how long one call may take |
| `Spotovky:MinimumTimeBetweenReads` | `00:05:00` | how often today and tomorrow are read again |
| `Spotovky:ImportFee` | none | the import fee, when not saved on the page |
| `Spotovky:ExportFee` | none | the export fee, when not saved on the page |

## Tests

```sh
dotnet test spotovky/Gleanvolt.Plugin.Spotovky.slnx
```

Nothing in them reaches spotovky.cz.
