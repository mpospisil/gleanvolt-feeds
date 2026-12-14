# Fixtures

Answers from Red Eléctrica (REE) that the tests read instead of the real services. Data © REE, recorded as published
(see `THIRD-PARTY-NOTICES.md`). None carries a token: REData needs none, and ESIOS's token goes in a header that is not
recorded.

| File | Real or synthetic | What it is | What it proves |
|---|---|---|---|
| `ree-2026-12-14.json` | **real**, recorded 2026-12-14 | REData's answer for 14 December 2026, Península: PVPC (1001, 24 hours) and spot (600, 96 quarters) | an ordinary day: times to UTC, €/MWh to €/kWh, REE's `last-update` |
| `ree-2026-12-15.json` | **real**, recorded 2026-12-14 at 21:57 | the same for 15 December, published the evening before | tomorrow as the plugin reads it after about 20:46 |
| `ree-2026-03-29.json` | **real**, recorded 2026-12-14 | the spring clock change: 23 PVPC hours, 92 spot quarters, spot down to −10 €/MWh | no 02:00 hour, slots continuous in UTC; a negative spot keeps its sign while the PVPC (tolls and charges in it) stays positive |
| `ree-2026-10-25.json` | **real**, recorded 2026-12-14 | the autumn clock change: 25 PVPC hours, 100 spot quarters, 02:00+02:00 and 02:00+01:00 with prices of their own | the repeated hour twice, in order, without overlap |
| `ree-not-published-2026-12-17.json` | **real**, recorded 2026-12-14 | REData's 502 for a day it has nothing for yet ("No hay datos para los filtros seleccionados.") | not published is no price and no error, unlike a real 502 |
| `esios-1739-latest-2026-12-14.json` | **real**, recorded 2026-12-14 | ESIOS's answer for indicator 1739 without a date, which serves the latest day, 14 December, without a token | the parser on ESIOS's real shape: `datetime_utc`, `geo_id` 3, the hourly `tiempo`, `values_updated_at` |
| `esios-1739-synthetic-2026-03-29.json` | **synthetic** | 1739 for the spring clock change in the real answer's shape; each hour's value is REE's real spot for that hour (the average of its quarters) minus 0.80 €/MWh, a deviation cost in the range seen on 14 December | 23 hours, and negative export prices kept negative (down to −10.62) |
| `esios-1739-synthetic-2026-10-25.json` | **synthetic** | the same for the autumn clock change | 25 hours, the repeated hour twice |
| `esios-1739-synthetic-2026-12-15.json` | **synthetic** | the same for 15 December | a dated day beside the real PVPC of that day |

**Why synthetic ESIOS days.** ESIOS answers a query for a given day only with a personal token, which wasn't there when
these were recorded. The synthetic files have the real answer's shape, field for field. They are to be replaced by real
answers recorded with a token, and the dated query (`start_date` and `end_date` in UTC) checked against ESIOS then.

Error answers (429, 5xx, 401/403, a changed format) are built in the tests themselves, in the shape the services use.
