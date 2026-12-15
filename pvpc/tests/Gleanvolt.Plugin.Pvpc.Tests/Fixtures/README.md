# Fixtures

Answers from Red Eléctrica (REE) that the tests read instead of the real services. Data © REE, recorded as published
(see `THIRD-PARTY-NOTICES.md`). None carries a token: REData needs none, and ESIOS's token goes in a header that is not
recorded.

| File | Recorded | What it is | What it proves |
|---|---|---|---|
| `ree-2026-12-14.json` | **real**, recorded 2026-12-14 | REData's answer for 14 December 2026, Península: PVPC (1001, 24 hours) and spot (600, 96 quarters) | an ordinary day: times to UTC, €/MWh to €/kWh, REE's `last-update` |
| `ree-2026-12-15.json` | **real**, recorded 2026-12-14 at 21:57 | the same for 15 December, published the evening before | tomorrow as the plugin reads it after about 20:46 |
| `ree-2026-03-29.json` | **real**, recorded 2026-12-14 | the spring clock change: 23 PVPC hours, 92 spot quarters, spot down to −10 €/MWh | no 02:00 hour, slots continuous in UTC; a negative spot keeps its sign while the PVPC (tolls and charges in it) stays positive |
| `ree-2026-10-25.json` | **real**, recorded 2026-12-14 | the autumn clock change: 25 PVPC hours, 100 spot quarters, 02:00+02:00 and 02:00+01:00 with prices of their own | the repeated hour twice, in order, without overlap |
| `ree-not-published-2026-12-17.json` | **real**, recorded 2026-12-14 | REData's 502 for a day it has nothing for yet ("No hay datos para los filtros seleccionados.") | not published is no price and no error, unlike a real 502 |
| `esios-1739-latest-2026-12-14.json` | **real**, recorded 2026-12-14 | ESIOS's answer for indicator 1739 without a date, which serves the latest day, 14 December, without a token | the parser on ESIOS's real shape: `datetime_utc`, `geo_id` 3, the hourly `tiempo`, `values_updated_at` |
| `esios-1739-2026-03-29.json` | **real**, recorded 2026-12-15 with a token | ESIOS's answer to the plugin's dated query for the spring clock change | 23 hours; negative export prices kept negative (down to −12.84 €/MWh) |
| `esios-1739-2026-10-25.json` | **real**, recorded 2026-12-15 with a token | the same for the autumn clock change | 25 hours, the repeated hour twice |
| `esios-1739-2026-12-15.json` | **real**, recorded 2026-12-15 with a token | the same for 15 December, published the evening before at 20:46 | a dated day beside the real PVPC of that day |

**The dated query.** The three dated ESIOS files are its answers to exactly the plugin's query (`start_date` and
`end_date` the Madrid day in UTC), sent with the owner's personal token in `x-api-key` and answered 200; the token is
not in them. On the same day the query with no token, or with a made-up one, was answered 403 (`{"Status":403,
"message":"Forbidden"}`, from the API gateway in front of ESIOS): the token is needed. They replaced synthetic days
built from REE's spot minus 0.80 €/MWh, which were within 4 €/MWh of the real prices.

Error answers (429, 5xx, 401/403, a changed format) are built in the tests themselves, in the shape the services use.
