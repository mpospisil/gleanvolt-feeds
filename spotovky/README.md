# Spotovky: the export price from the Czech spot market

A plugin for [Gleanvolt](https://github.com/mpospisil/gleanvolt) that tells it what you are paid for each kWh you
export. It reads the Czech day-ahead spot prices from [spotovky.cz](https://spotovky.cz/), takes off the fee your buyer
keeps, and sends the result to Gleanvolt's **export price** kind (gleanvolt#520). Gleanvolt stores the price and shows
it, and what each interval's export earned, on its **Energy** page. Nothing in charge control reads it yet.

Built on [`Gleanvolt.Feeds.Hosting`](https://github.com/mpospisil/gleanvolt/blob/main/src/Gleanvolt.Feeds.Hosting/README.md).
**Not released yet**: it builds against the Gleanvolt 1.5.0 preview packages and needs Gleanvolt 1.5.0 or later. Once
released, it ships from this repository with a tag `spotovky-v<version>`: an image,
`ghcr.io/mpospisil/gleanvolt-plugin-spotovky`, a `.deb` and a zip per platform, as [OpenWeather](../openweather/README.md) does.

## The export terms

One setting, on the plugin's own page: the **fixed fee** per kWh, in Gleanvolt's currency (0 when not set, never
negative).

    export price = spot price − fee

A negative spot price stays negative, the fee taken off it too: a spot price of −0.50 CZK/kWh with a fee of 0.30 is
an export price of −0.80. There is no percentage and no floor. Saving a new fee sends the prices again at once; Gleanvolt
keeps every price that has already ended as it was, so a new fee changes the future only.

The fee can also be given as `Spotovky:ExportFee` (`Spotovky__ExportFee` in the environment); one saved on the page
overrides it.

## What it does

- **Sends three days.** Each time, yesterday, today and tomorrow as Prague days, whatever Gleanvolt's time zone: every
  slot spotovky.cz has, usually 15 minutes each (92 or 100 a day when the clocks change).
- **Currency.** CZK uses spotovky.cz's CZK/kWh price (without VAT); EUR its EUR/MWh price over 1000. Gleanvolt set to any
  other currency is told that the owner is needed (`not-set-up`): spotovky.cz prices only CZK and EUR. Until a
  fix in the Gleanvolt SDK, Gleanvolt shows that message as a plain failure rather than "needs the owner". The fee is a
  bare number in that currency: after switching Gleanvolt between CZK and EUR, set it again.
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

The page shows the status, whether Gleanvolt is connected, today's and tomorrow's export prices, the terms and the
fee. It is in English and Czech. Prices: OTE-ČR via spotovky.cz, a free service with no guarantee of availability.

## Run it (development)

```sh
dotnet run --project spotovky/src/Gleanvolt.Plugin.Spotovky
```

The page is on port 8106. The plugin finds Gleanvolt on the network and asks to be accepted: accept it under
Gleanvolt's **Settings → Plugins**, after checking that the code there matches the one on the plugin's page. The
section **Export price** on **Settings → Forecast & prices** then shows it.

| Setting | Default | |
|---|---|---|
| `Spotovky:BaseUrl` | `https://api.spotovky.cz/` | the API's address |
| `Spotovky:RequestTimeout` | `00:00:10` | how long one call may take |
| `Spotovky:MinimumTimeBetweenReads` | `00:05:00` | how often today and tomorrow are read again |
| `Spotovky:ExportFee` | none | the fee, when not saved on the page |

## Tests

```sh
dotnet test spotovky/Gleanvolt.Plugin.Spotovky.slnx
```

Nothing in them reaches spotovky.cz.
