# Third-party notices

The Gleanvolt feed plugins are MIT (see `LICENSE`) and are distributed with, and build on, the components below.
**They are not covered by this repository's licence**: each keeps its own. This file gives the attribution those
licences ask for, in the source tree, in the images and in the release zips alike. Every licence here is permissive.

## Components

| Component | Licence | Copyright |
|---|---|---|
| [Gleanvolt.Feeds.Hosting, Gleanvolt.Plugins.Hosting, Gleanvolt.Providers.Contracts, Gleanvolt.Providers.Client](https://github.com/mpospisil/gleanvolt) | MIT | 2026 Martin Pospisil |
| ASP.NET Core SignalR client, Microsoft.Extensions.* | MIT | .NET Foundation and Contributors |
| System.Security.Cryptography.ProtectedData | MIT | .NET Foundation and Contributors |
| The .NET and ASP.NET Core runtimes, bundled in the self-contained release zips | MIT | .NET Foundation and Contributors |

## Data sources

A plugin reads its data from the service named here, at its owner's machine; none of the data is in this repository
except recorded answers used as test fixtures.

| Plugin | Source | Terms |
|---|---|---|
| pvpc | Red Eléctrica de España (REE): the [REData API](https://www.ree.es/es/datos/apidatos) (PVPC 2.0TD, series 1001; day-ahead spot, series 600) and [ESIOS](https://www.esios.ree.es/) (surplus energy price, indicator 1739, with the owner's personal token) | REE's [legal notice](https://www.ree.es/es/aviso-legal): personal, private and non-commercial informational use is allowed, naming REE as the source, without altering the data, and giving the date of its last update; REE's logos and marks may not be used. The plugin's page names REE and shows the last update. The test fixtures in `pvpc/tests/…/Fixtures` are REE's answers, recorded and credited the same way. |
