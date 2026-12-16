# PVPC: grid prices for Spain's regulated tariff

A plugin for [Gleanvolt](https://github.com/mpospisil/gleanvolt) that tells it what each kWh you import costs and what
each kWh you export pays, for a home on Spain's regulated **PVPC** (*precio voluntario para el pequeño consumidor*,
access tariff **2.0TD**) in the **Península** zone, with self-consumption under **compensación simplificada**. It reads
the prices Red Eléctrica (REE) publishes the day before and sends them to Gleanvolt's **grid price** kind. Gleanvolt
stores them and uses them for its [price limit](https://mpospisil.github.io/gleanvolt/latest/en/setting-up/price-limit/)
and [grid export control](https://mpospisil.github.io/gleanvolt/latest/en/using/grid-export/).

Built on [`Gleanvolt.Feeds.Hosting`](https://github.com/mpospisil/gleanvolt/blob/main/src/Gleanvolt.Feeds.Hosting/README.md).
Released from this repository with a tag `pvpc-v<version>`: an image, `ghcr.io/mpospisil/gleanvolt-plugin-pvpc`,
a `.deb` and a zip per platform. It needs Gleanvolt 1.5.0 or later.

## The prices

    import = the hour's PVPC 2.0TD energy term (REE, series 1001) / 1000           EUR/kWh
    export = the hour's surplus energy price   (ESIOS, indicator 1739) / 1000       EUR/kWh
    spot   = the slot's day-ahead price        (REE, series 600) / 1000             EUR/kWh

REE publishes per MWh; Gleanvolt works per kWh. Slots are the day-ahead market's **15 minutes**; each carries the price
of the hour it falls in, since the PVPC and the surplus price are hourly. Nothing is estimated: an hour REE hasn't
published has no price in that direction, and Gleanvolt treats it as unknown (grid charging waits, export is off).

**Import: the whole energy price, so set distribution to 0.** The PVPC energy term already contains the network
tolls and charges (*peajes y cargos*) of each period, P1 punta, P2 llano and P3 valle; only VAT and the electricity tax
are left out, as on every grid price plugin. So on Gleanvolt's **Settings → Forecast & prices**, under **Tariff**:

- **Provider: Table**, with no periods (the PVPC prices every hour itself);
- **Import price: From the grid price plugin (spot)**, and **type 0** in **Distribution, low tariff** and
  **Distribution, high tariff**. An empty box is not 0: Gleanvolt then has no import price at all;
- **Export price: From the grid price plugin (spot)**.

Distribution entered on top would be counted twice. How that was checked: at 13:00→14:00 on a weekday the period
changes from punta to llano while the market barely moves; the published PVPC fell by 69.50 €/MWh on 14 December 2026
and by 66.01 on the 15th, against 68.29 €/MWh between the two periods' 2026 tolls (CNMC, BOE-A-2025-26348) and charges
(Orden TED/1524/2025, BOE-A-2025-26705).

**Export: the surplus energy price, its sign kept.** Under compensación simplificada a PVPC customer's surplus is
valued at REE's hourly *precio de la energía excedentaria* (Real Decreto 244/2019, art. 14): the day-ahead price minus
the cost of deviations, published the day before with the PVPC. When the market goes negative it can be negative, and
it is sent negative: Gleanvolt's export control then turns export off, since 0 is the default minimum.

## Known limitations

- **The monthly cap.** The surplus is netted on the monthly bill against the energy term, and the compensation can't
  exceed it: surplus beyond that point earns nothing. A price per hour can't show this, so late in a sunny month the
  export price Gleanvolt sees can be higher than what the surplus really earns.
- **Península only.** Canarias, Baleares, Ceuta and Melilla have PVPC prices of their own, which this plugin doesn't
  read.
- **2.0TD PVPC only.** A market (free) contract, the *bono social* discount, or another tariff isn't priced here.
- **Export needs an ESIOS token** (below). Without one, only import prices are sent.

## The setting: the ESIOS token

The import price comes from REE's public REData API and needs nothing. The export price comes from ESIOS, which answers
only to a **personal token**: REE gives one free, on request by email to **consultasios@ree.es**. Enter it on the
plugin's page. It is kept owner-only in the plugin's data directory, never logged and never shown back. It can also be
given as `Pvpc:EsiosToken` (`Pvpc__EsiosToken` in the environment); one saved on the page overrides it. Saving or
removing it sends the prices again at once.

## What it does

- **Sends three days.** Each time, yesterday, today and tomorrow as Madrid days, whatever Gleanvolt's time zone: 96
  slots a day, 92 on the spring clock change and 100 on the autumn one, when the 02:00 hour comes twice with its own
  prices.
- **Currency.** EUR only. Gleanvolt set to another currency is told that the owner is needed (`not-set-up`).
- **When.** When Gleanvolt asks (after every hello and hourly), and every quarter of an hour from 20:00 to 23:30 Madrid
  time until tomorrow is complete. REE publishes tomorrow at about 20:15–20:50; before that, tomorrow is simply missing.
- **Spends few calls.** A day is read at most once every 5 minutes, and a complete past day once: two calls a day each
  to REData and ESIOS, a few more in the evening.
- **Says what's wrong.**
  - No ESIOS token: `not-set-up`, import prices still sent.
  - ESIOS refuses the token: `refused`, import prices still sent.
  - REE or ESIOS unreachable or a server error: `unreachable`.
  - Limiting requests: `rate-limited`.
  - An answer the plugin can't read: `service-changed`.

  With prices in hand the plugin keeps sending them; with none at all it sends nothing, and Gleanvolt keeps what it
  stored.

The page shows the status, whether Gleanvolt is connected, today's and tomorrow's import and export prices, what each
price is and that distribution is 0, the source with its last update and a link to REE's PVPC page, and the token.
It is in English and Czech.

**Source.** Data: Red Eléctrica de España (REE), from the [REData API](https://www.ree.es/es/datos/apidatos) and
[ESIOS](https://www.esios.ree.es/). REE's [legal notice](https://www.ree.es/es/aviso-legal) allows personal, private
and non-commercial informational use, naming REE as the source, without altering the data, and giving the date of its
last update; the plugin's page does both. REE's own page for people, with charts, is [esios.ree.es/en/pvpc](https://www.esios.ree.es/en/pvpc); the plugin's page links to it.

## Run it

The plugin needs no token from Gleanvolt and no address: started, it looks for Gleanvolt on the network and asks to be
accepted. Accept it in Gleanvolt under **Settings → Plugins**, after checking that the code there matches the one on
the plugin's page. It is listed there under **Grid prices**. Then set Gleanvolt's prices as
[The prices](#the-prices) says (distribution 0), and enter the ESIOS token on the plugin's page, which opens from
Gleanvolt's **Grid export** page.

**From the image** (`linux/amd64`, `linux/arm64`), beside Gleanvolt on the same machine:

```sh
docker run -d --name gleanvolt-plugin-pvpc --restart unless-stopped --init \
  --network host \
  -v gleanvolt-plugin-pvpc:/data \
  ghcr.io/mpospisil/gleanvolt-plugin-pvpc:latest
```

The image runs as the non-root `app` user (UID 1654), and `/data` is that user's alone. A named volume takes those
permissions over; a bind-mounted host directory must be `chown 1654:1654` and `chmod 700`. On a bridge network instead
of the host's, publish the port (`-p 8110:8110`) and set `Gleanvolt:Endpoint` and `Gleanvolt:PageUrl`, since the plugin
no longer shares Gleanvolt's `localhost`.

**Debian, Ubuntu, Raspberry Pi OS (.deb):**

```sh
curl -fsSL https://github.com/mpospisil/gleanvolt-plugin-release/releases/latest/download/install.sh \
  | sudo sh -s -- --repo mpospisil/gleanvolt-feeds --port 8110 pvpc
```

This installs the newest `gleanvolt-plugin-pvpc` package and starts its systemd service at once (amd64 and arm64).
Run it again to upgrade. Without the one-liner, download `gleanvolt-plugin-pvpc_<version>_arm64.deb` (or `amd64`)
from the [releases](https://github.com/mpospisil/gleanvolt-feeds/releases) and run
`sudo apt install ./gleanvolt-plugin-pvpc_<version>_arm64.deb`. Settings are in
`/etc/gleanvolt-plugin-pvpc/plugin.env`, data in `/var/lib/gleanvolt-plugin-pvpc`. Check it with
`systemctl status gleanvolt-plugin-pvpc` and `journalctl -u gleanvolt-plugin-pvpc`.

**From a zip** (`win-x64`, `linux-x64`, `linux-arm64`): unpack `gleanvolt-plugin-pvpc-<version>-<platform>.zip`
(one folder named for the platform, such as `linux-arm64/`) and run `Gleanvolt.Plugin.Pvpc` (`.exe` on Windows)
from inside it, which then holds `data/`. It listens on `localhost` only; for another device add
`--Urls=http://0.0.0.0:8110` and allow it through the firewall. It stops when its window closes. winget doesn't have
it yet.

## Run it (development)

```sh
dotnet run --project pvpc/src/Gleanvolt.Plugin.Pvpc
```

The page is on port 8110. The plugin finds Gleanvolt on the network and asks to be accepted: accept it under
Gleanvolt's **Settings → Plugins**, after checking that the code there matches the one on the plugin's page. It is
listed there under **Grid prices**. `--Gleanvolt:Endpoint=http://<address>:8090` makes it ask that Gleanvolt first.
Until it is accepted, a plugin that can't reach that address goes on to look at `localhost:8090` and on the LAN, so
don't run it unpaired beside a Gleanvolt it shouldn't join.

| Setting | Default | |
|---|---|---|
| `Pvpc:ReeBaseUrl` | `https://apidatos.ree.es/` | REData's address |
| `Pvpc:EsiosBaseUrl` | `https://api.esios.ree.es/` | ESIOS's address |
| `Pvpc:RequestTimeout` | `00:00:10` | how long one call may take |
| `Pvpc:MinimumTimeBetweenReads` | `00:05:00` | how often a day not yet complete is read again |
| `Pvpc:EsiosToken` | none | the ESIOS token, when not saved on the page |

## Tests

```sh
dotnet test pvpc/Gleanvolt.Plugin.Pvpc.slnx
```

Nothing in them reaches REE. They run against recorded answers: see
[the fixtures' README](tests/Gleanvolt.Plugin.Pvpc.Tests/Fixtures/README.md) for which are real.
