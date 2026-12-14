using System.Globalization;
using System.Net;
using System.Text.Json;

namespace Gleanvolt.Plugin.Pvpc;

/// <summary>
/// ESIOS indicator 1739, "Precio de la energía excedentaria del autoconsumo para el mecanismo de compensación
/// simplificada (PVPC)": the hourly price a PVPC customer's surplus is valued at, one for all of Spain, in EUR/MWh,
/// published the day before with the PVPC. One Madrid day per call:
/// <c>GET indicators/1739?start_date={day start, UTC}&amp;end_date={day end, UTC}</c>, with the owner's token in the
/// <c>x-api-key</c> header (never in the address, never logged). ESIOS answers 403 to a dated query without a valid
/// token. A day with no values yet is null, not a failure.
/// </summary>
public sealed class EsiosClient(HttpClient http)
{
    /// <summary>The surplus energy price's indicator.</summary>
    public const int SurplusIndicator = 1739;

    // ESIOS's "Hora" time unit, and the one geography 1739 has ("España").
    private const int HourTimeId = 4;
    private const int SpainGeoId = 3;

    public static string PathOf(DateOnly day)
    {
        var start = Madrid.StartOf(day);
        var end = Madrid.StartOf(day.AddDays(1)).AddSeconds(-1);
        return string.Create(CultureInfo.InvariantCulture,
            $"indicators/{SurplusIndicator}?start_date={start:yyyy-MM-ddTHH:mm:ss}Z&end_date={end:yyyy-MM-ddTHH:mm:ss}Z");
    }

    public async Task<SurplusDay?> GetDayAsync(DateOnly day, string token, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        string body;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, PathOf(day));
            request.Headers.TryAddWithoutValidation("Accept", "application/json; application/vnd.esios-api-v1+json");
            request.Headers.TryAddWithoutValidation("x-api-key", token.Trim());

            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new ReadFailedException(ReadFailure.TokenRefused, $"ESIOS refused the token ({(int)response.StatusCode}).");
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                throw new ReadFailedException(ReadFailure.RateLimited, "ESIOS is limiting requests (429).");
            }

            if ((int)response.StatusCode >= 500)
            {
                throw new ReadFailedException(ReadFailure.Unreachable, $"ESIOS answered {(int)response.StatusCode}.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new ReadFailedException(ReadFailure.ServiceChanged, $"ESIOS answered {(int)response.StatusCode} for {day:yyyy-MM-dd}.");
            }

            body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new ReadFailedException(ReadFailure.Unreachable, ex.Message, ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ReadFailedException(ReadFailure.Unreachable, "ESIOS did not answer in time.", ex);
        }

        return Parse(day, body);
    }

    internal static SurplusDay? Parse(DateOnly day, string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var indicator = document.RootElement.GetProperty("indicator");

            if (indicator.GetProperty("id").GetInt32() != SurplusIndicator)
            {
                throw Changed("another indicator");
            }

            // Hourly prices, or the plugin would give a 15-minute price an hour's length.
            var tiempo = indicator.GetProperty("tiempo");
            if (tiempo.GetArrayLength() != 1 || tiempo[0].GetProperty("id").GetInt32() != HourTimeId)
            {
                throw Changed("prices that are not hourly");
            }

            DateTimeOffset? updatedAt = null;
            if (indicator.TryGetProperty("values_updated_at", out var updated)
                && updated.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(updated.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                updatedAt = parsed.ToUniversalTime();
            }

            var dayStart = Madrid.StartOf(day);
            var dayEnd = Madrid.StartOf(day.AddDays(1));
            var hours = new List<PricePoint>();

            foreach (var value in indicator.GetProperty("values").EnumerateArray())
            {
                if (value.TryGetProperty("geo_id", out var geo) && geo.ValueKind == JsonValueKind.Number && geo.GetInt32() != SpainGeoId)
                {
                    continue;
                }

                if (!value.TryGetProperty("datetime_utc", out var at) || at.ValueKind != JsonValueKind.String
                    || !DateTimeOffset.TryParse(at.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var start)
                    || !value.TryGetProperty("value", out var price) || price.ValueKind != JsonValueKind.Number)
                {
                    throw Changed("a value without its time or price");
                }

                var utc = start.ToUniversalTime();
                if (utc.Minute != 0 || utc.Second != 0)
                {
                    throw Changed($"an hour starting at {utc:u}");
                }

                // The query is the Madrid day in UTC; anything around it is ignored rather than trusted.
                if (utc >= dayStart && utc < dayEnd)
                {
                    hours.Add(new PricePoint(utc, utc.AddHours(1), price.GetDecimal()));
                }
            }

            hours.Sort((a, b) => a.Start.CompareTo(b.Start));
            for (var i = 1; i < hours.Count; i++)
            {
                if (hours[i].Start == hours[i - 1].Start)
                {
                    throw Changed($"two values at {hours[i].Start:u}");
                }
            }

            return hours.Count == 0 ? null : new SurplusDay(day, hours, updatedAt);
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

    private static ReadFailedException Changed(string what, Exception? inner = null) =>
        new(ReadFailure.ServiceChanged, $"ESIOS sent {what}.", inner);
}
