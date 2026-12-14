using System.Globalization;
using System.Net;
using System.Text.Json;

namespace Gleanvolt.Plugin.Pvpc;

/// <summary>
/// REE's REData API (apidatos), one Madrid day per call:
/// <c>GET es/datos/mercados/precios-mercados-tiempo-real?start_date={day}T00:00&amp;end_date={day}T23:59&amp;time_trunc=hour&amp;geo_limit=peninsular</c>.
/// The answer carries two series: <c>1001</c>, the PVPC 2.0TD energy term for Península (hourly), and <c>600</c>, the
/// day-ahead spot price (15 minutes since October 2025, hourly before). Times are Madrid local with their offset, so the
/// repeated hour of the autumn clock change is two distinct instants. No token.
///
/// <para>A day REE has nothing for yet is a 502 whose error says "No hay datos": null here, not a failure. Tomorrow
/// between the spot's publication (about 13:00) and the PVPC's (about 20:15) has spot and no PVPC: a day with an empty
/// <see cref="ReeDay.Pvpc"/>.</para>
/// </summary>
public sealed class ReeClient(HttpClient http)
{
    /// <summary>REE's series id for the PVPC 2.0TD energy term.</summary>
    public const string PvpcSeries = "1001";

    /// <summary>REE's series id for the day-ahead spot price.</summary>
    public const string SpotSeries = "600";

    public static string PathOf(DateOnly day)
    {
        var date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return $"es/datos/mercados/precios-mercados-tiempo-real?start_date={date}T00:00&end_date={date}T23:59&time_trunc=hour&geo_limit=peninsular";
    }

    public async Task<ReeDay?> GetDayAsync(DateOnly day, CancellationToken cancellationToken)
    {
        string body;

        try
        {
            using var response = await http.GetAsync(PathOf(day), cancellationToken).ConfigureAwait(false);
            body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.BadGateway && SaysNoData(body))
            {
                return null;
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                throw new ReadFailedException(ReadFailure.RateLimited, "REE is limiting requests (429).");
            }

            if ((int)response.StatusCode >= 500)
            {
                throw new ReadFailedException(ReadFailure.Unreachable, $"REE answered {(int)response.StatusCode}.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new ReadFailedException(ReadFailure.ServiceChanged, $"REE answered {(int)response.StatusCode} for {day:yyyy-MM-dd}.");
            }
        }
        catch (HttpRequestException ex)
        {
            throw new ReadFailedException(ReadFailure.Unreachable, ex.Message, ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ReadFailedException(ReadFailure.Unreachable, "REE did not answer in time.", ex);
        }

        return Parse(day, body);
    }

    // {"errors":[{"status":"502","title":"Error Interno","detail":"Los datos solicitados no están disponibles…",
    //  "description":"No hay datos para los filtros seleccionados."}]}
    private static bool SaysNoData(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array)
            {
                foreach (var error in errors.EnumerateArray())
                {
                    if (error.TryGetProperty("description", out var description)
                        && description.ValueKind == JsonValueKind.String
                        && description.GetString()!.StartsWith("No hay datos", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
        }
        catch (JsonException)
        {
        }

        return false;
    }

    internal static ReeDay Parse(DateOnly day, string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            DateTimeOffset? updatedAt = null;
            if (root.TryGetProperty("data", out var data)
                && data.TryGetProperty("attributes", out var attributes)
                && attributes.TryGetProperty("last-update", out var lastUpdate)
                && lastUpdate.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(lastUpdate.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                updatedAt = parsed.ToUniversalTime();
            }

            if (!root.TryGetProperty("included", out var included) || included.ValueKind != JsonValueKind.Array)
            {
                throw Changed("an answer without its series");
            }

            JsonElement? pvpc = null, spot = null;
            foreach (var series in included.EnumerateArray())
            {
                var id = series.TryGetProperty("id", out var idElement) ? idElement.GetString() : null;
                if (id == PvpcSeries)
                {
                    pvpc = series;
                }
                else if (id == SpotSeries)
                {
                    spot = series;
                }
            }

            // The spot is published hours before the PVPC: a day without it is not a day REE is still filling in.
            if (spot is null)
            {
                throw Changed("an answer without the spot price (series 600)");
            }

            var dayStart = Madrid.StartOf(day);
            var dayEnd = Madrid.StartOf(day.AddDays(1));

            var spotStarts = Values(spot.Value, dayStart, dayEnd);
            var spotPoints = new List<PricePoint>(spotStarts.Count);
            for (var i = 0; i < spotStarts.Count; i++)
            {
                var (start, price) = spotStarts[i];
                var end = i + 1 < spotStarts.Count ? spotStarts[i + 1].Start : dayEnd;
                var length = end - start;
                if (length != TimeSpan.FromMinutes(15) && length != TimeSpan.FromHours(1))
                {
                    throw Changed($"a spot price lasting {length.TotalMinutes} minutes at {start:u}");
                }

                spotPoints.Add(new PricePoint(start, end, price));
            }

            var pvpcPoints = new List<PricePoint>();
            if (pvpc is not null)
            {
                foreach (var (start, price) in Values(pvpc.Value, dayStart, dayEnd))
                {
                    if (start.Minute != 0 || start.Second != 0)
                    {
                        throw Changed($"a PVPC hour starting at {start:u}");
                    }

                    pvpcPoints.Add(new PricePoint(start, start.AddHours(1), price));
                }
            }

            return new ReeDay(day, spotPoints, pvpcPoints, updatedAt);
        }
        catch (JsonException ex)
        {
            throw Changed("an answer that is not the JSON expected", ex);
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw Changed("an answer of an unexpected shape", ex);
        }
    }

    // A series' values as UTC instants, in order, each once and inside the day.
    private static List<(DateTimeOffset Start, decimal Price)> Values(JsonElement series, DateTimeOffset dayStart, DateTimeOffset dayEnd)
    {
        var values = series.GetProperty("attributes").GetProperty("values");
        var list = new List<(DateTimeOffset Start, decimal Price)>();

        foreach (var value in values.EnumerateArray())
        {
            if (!value.TryGetProperty("datetime", out var at) || at.ValueKind != JsonValueKind.String
                || !DateTimeOffset.TryParse(at.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
                || !value.TryGetProperty("value", out var price) || price.ValueKind != JsonValueKind.Number)
            {
                throw Changed("a value without its time or price");
            }

            var utc = start.ToUniversalTime();
            if (utc < dayStart || utc >= dayEnd)
            {
                throw Changed($"a value at {utc:u}, outside the day asked for");
            }

            list.Add((utc, price.GetDecimal()));
        }

        list.Sort((a, b) => a.Start.CompareTo(b.Start));
        for (var i = 1; i < list.Count; i++)
        {
            if (list[i].Start == list[i - 1].Start)
            {
                throw Changed($"two values at {list[i].Start:u}");
            }
        }

        return list;
    }

    private static ReadFailedException Changed(string what, Exception? inner = null) =>
        new(ReadFailure.ServiceChanged, $"REE sent {what}.", inner);
}
